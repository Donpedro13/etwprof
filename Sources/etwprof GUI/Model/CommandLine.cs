using System.Text;
using System.Text.RegularExpressions;

namespace EtwprofGui.Model;

public enum TokenKind { Exe, Plain, Key, Value, Placeholder, Separator }

public readonly record struct CommandToken(TokenKind Kind, string Text);

// Builds etwprof's command line from the options. The same argument list is used for the (syntax highlighted) preview
// and for actually starting etwprof, so they can't diverge.
public static partial class CommandLine
{
    private enum ArgKind { Plain, Option, Separator, Exe, Raw }

    private readonly record struct Arg(ArgKind Kind, string Text, string? Value = null, bool Placeholder = false);

    // LogLevel: overrides the options' log level for a single run (without changing the persisted options)
    public sealed record Extra(string StopEventName, string LogFilePath, LogLevel? LogLevel = null);

    // Returns a user-facing error message, or null if etwprof can be started with these options
    public static string? Validate(ProfileOptions o, ProfileMode mode, AttachTarget? target)
    {
        if (mode == ProfileMode.Attach && target is null)
            return "Select a process to profile";
        if (mode == ProfileMode.Launch && string.IsNullOrWhiteSpace(o.Executable))
            return "Specify an executable to launch";
        if (mode == ProfileMode.Launch && ExecutableError(o.Executable) is { } exeError)
            return exeError;
        if (o.OutputMode == OutputMode.File)
        {
            if (string.IsNullOrWhiteSpace(o.OutputFile))
                return "Specify an output file";
            var ext = Path.GetExtension(o.OutputFile.Trim());
            var expected = EffectiveCompression(o) == "7z" ? ".7z" : ".etl";
            if (ext.Length > 0 && !ext.Equals(expected, StringComparison.OrdinalIgnoreCase))
                return $"The output file must have the {expected} extension";
        }
        if (o.OutputMode == OutputMode.Folder && string.IsNullOrWhiteSpace(o.OutputDirectory))
            return "Specify an output folder";
        if (mode == ProfileMode.Attach && o.Minidump && !HexRegex().IsMatch(o.MinidumpFlags.Trim()))
            return "Dump flags must be a hexadecimal number, such as 0x0";
        if (o.CustomRate && (double.IsNaN(o.Rate) || o.Rate < 1))
            return "Specify a valid sampling rate";
        return null;
    }

    // Returns a user-facing error message for a non-empty executable path that can't be launched, or null otherwise.
    // etwprof is started elevated, so its working directory differs from ours: only accept fully qualified paths.
    // This runs on the UI thread on every keystroke, and checking a UNC path on an unreachable host can block for tens
    // of seconds, so UNC paths are not checked (etwprof reports it if they don't exist).
    public static string? ExecutableError(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return null;
        try
        {
            var expanded = Environment.ExpandEnvironmentVariables(path.Trim());
            if (!System.IO.Path.IsPathFullyQualified(expanded))
                return "Enter a full path to the executable";
            if (expanded.StartsWith(@"\\") || expanded.StartsWith("//"))
                return null;
            return File.Exists(expanded) ? null : "The executable does not exist";
        }
        catch (Exception)
        {
            return "The executable path is invalid";
        }
    }

    public static string EffectiveCompression(ProfileOptions o) => !o.Compress ? "off" : "etw";

    public static IReadOnlyList<CommandToken> Tokens(ProfileOptions o, ProfileMode mode, AttachTarget? target)
    {
        var tokens = new List<CommandToken> { new(TokenKind.Exe, "etwprof") };
        foreach (var a in Build(o, mode, target, null, expand: false))
        {
            tokens.Add(new(TokenKind.Plain, " "));
            switch (a.Kind)
            {
                case ArgKind.Plain: tokens.Add(new(TokenKind.Plain, a.Text)); break;
                case ArgKind.Separator: tokens.Add(new(TokenKind.Separator, a.Text)); break;
                case ArgKind.Raw: tokens.Add(new(TokenKind.Value, a.Text)); break;
                case ArgKind.Exe:
                    tokens.Add(new(a.Placeholder ? TokenKind.Placeholder : TokenKind.Value, a.Placeholder ? a.Text : Quote(a.Text)));
                    break;
                case ArgKind.Option:
                    if (a.Value is null)
                    {
                        tokens.Add(new(TokenKind.Key, a.Text));
                        break;
                    }
                    // Split the quoted "--key=value" form so key and value can be highlighted separately
                    var quoted = a.Placeholder ? a.Text + a.Value : Quote(a.Text + a.Value);
                    bool isQuoted = quoted.StartsWith('"');
                    if (isQuoted)
                        tokens.Add(new(TokenKind.Plain, "\""));
                    tokens.Add(new(TokenKind.Key, a.Text));
                    var value = quoted[(a.Text.Length + (isQuoted ? 1 : 0))..(quoted.Length - (isQuoted ? 1 : 0))];
                    tokens.Add(new(a.Placeholder ? TokenKind.Placeholder : TokenKind.Value, value));
                    if (isQuoted)
                        tokens.Add(new(TokenKind.Plain, "\""));
                    break;
            }
        }
        return tokens;
    }

    public static string PreviewText(ProfileOptions o, ProfileMode mode, AttachTarget? target) =>
        string.Concat(Tokens(o, mode, target).Select(t => t.Text));

    // The argument string passed to etwprof.exe. Environment variables in paths are expanded here (and not by etwprof),
    // because etwprof might run as a different (administrator) user.
    public static string Arguments(ProfileOptions o, ProfileMode mode, AttachTarget? target, Extra extra)
    {
        var sb = new StringBuilder();
        foreach (var a in Build(o, mode, target, extra, expand: true))
        {
            if (sb.Length > 0)
                sb.Append(' ');
            sb.Append(a.Kind switch
            {
                ArgKind.Option => Quote(a.Text + a.Value),
                ArgKind.Exe => Quote(a.Text),
                _ => a.Text,
            });
        }
        return sb.ToString();
    }

    public static string ExpandedOutputDirectory(ProfileOptions o) =>
        Environment.ExpandEnvironmentVariables(o.OutputDirectory.Trim());

    // The only arguments a profiling session started from an etwprof:// link may have
    private static readonly string[] s_linkArguments =
        ["profile", "--cswitch", "--mdump", "--children", "--waitchildren", "--nologo", "--compress=off"];
    private static readonly string[] s_linkArgumentPrefixes = ["--outdir=", "--stopevent=", "--logfile="];
    private const string LinkEnablePrefix = "--enable=";

    // Defence in depth for etwprof:// links: splits the argument string back like etwprof will, and checks that it
    // yields exactly the expected arguments, all of which are on the allowlist above. Throws if not.
    // NOTE: This duplicates the knowledge of which arguments a link session produces; keep it in sync with Build.
    public static void VerifyLinkArguments(string arguments, ProfileOptions o, AttachTarget target, Extra extra)
    {
        if (!target.AllInstances || !ProfileLink.IsValidTargetName(target.Name))
            throw new InvalidOperationException("Invalid profiling target for a link");

        var expected = Build(o, ProfileMode.Attach, target, extra, expand: true).Select(a => a.Text + a.Value).ToList();
        var actual = Interop.NativeMethods.SplitCommandLine("etwprof.exe " + arguments).Skip(1).ToList();
        if (!expected.SequenceEqual(actual, StringComparer.Ordinal))
            throw new InvalidOperationException("The command line of etwprof could not be built safely");

        for (int i = 0; i < actual.Count; i++)
        {
            var arg = actual[i];
            bool allowed = i == 0 ? arg == "profile" :
                           arg == "--target=" + target.Name || s_linkArguments.Contains(arg) && arg != "profile" ||
                           s_linkArgumentPrefixes.Any(p => arg.StartsWith(p, StringComparison.Ordinal) && arg.Length > p.Length) ||
                           arg.StartsWith(LinkEnablePrefix, StringComparison.Ordinal) &&
                           ProfileLink.IsValidEnableValue(arg[LinkEnablePrefix.Length..]);
            if (!allowed)
                throw new InvalidOperationException($"Unexpected etwprof argument for a link: {arg}");
        }
    }

    // The full output file path, as etwprof will create it (it appends a missing extension)
    public static string ExpandedOutputFile(ProfileOptions o)
    {
        var path = Environment.ExpandEnvironmentVariables(o.OutputFile.Trim());
        if (Path.GetExtension(path).Length == 0)
            path += ".etl";
        return path;
    }

    private static List<Arg> Build(ProfileOptions o, ProfileMode mode, AttachTarget? target, Extra? extra, bool expand)
    {
        string Path(string p) => expand ? Environment.ExpandEnvironmentVariables(p) : p;
        var args = new List<Arg> { new(ArgKind.Plain, "profile") };
        void Add(string key, string? value = null, bool placeholder = false) =>
            args.Add(new(ArgKind.Option, key, value, placeholder));

        if (mode == ProfileMode.Attach)
        {
            if (target is null)
                Add("--target=", "<select a process>", true);
            else
                Add("--target=", target.ArgumentValue);
        }

        if (o.OutputMode == OutputMode.File)
        {
            var file = o.OutputFile.Trim();
            if (file.Length == 0)
                Add("--output=", "<file.etl>", true);
            else
                Add("--output=", Path(file));
        }
        else
        {
            var dir = o.OutputDirectory.Trim();
            if (dir.Length == 0)
                Add("--outdir=", "<folder>", true);
            else
                Add("--outdir=", Path(dir));
        }

        if (mode == ProfileMode.Attach && o.Minidump)
        {
            Add("--mdump");
            var flags = o.MinidumpFlags.Trim();
            if (flags.Length > 0 && !ZeroHexRegex().IsMatch(flags))
                Add("--mflags=", flags);
        }

        var compression = EffectiveCompression(o);
        if (compression != "etw")
            Add("--compress=", compression);
        if (o.CustomRate && !double.IsNaN(o.Rate))
            Add("--rate=", ((int)o.Rate).ToString());
        if (o.ContextSwitches)
            Add("--cswitch");
        if (o.StackCaching)
            Add("--scache");
        if (o.Children)
        {
            Add("--children");
            if (o.WaitChildren)
                Add("--waitchildren");
        }

        var providers = o.ProviderString;
        if (providers.Length > 0)
            Add("--enable=", providers);

        var logLevel = extra?.LogLevel ?? o.LogLevel;
        if (logLevel == LogLevel.Verbose)
            Add("--verbose");
        else if (logLevel == LogLevel.Debug)
            Add("--debug");
        Add("--nologo");

        if (extra is not null)
        {
            Add("--stopevent=", extra.StopEventName);
            Add("--logfile=", extra.LogFilePath);
        }

        if (mode == ProfileMode.Launch)
        {
            args.Add(new(ArgKind.Separator, "--"));
            var exe = o.Executable.Trim();
            args.Add(exe.Length == 0 ? new(ArgKind.Exe, "<executable>", Placeholder: true) : new(ArgKind.Exe, Path(exe)));
            // etwprof passes everything after "--" verbatim to the started process
            var raw = o.Arguments.Trim();
            if (raw.Length > 0)
                args.Add(new(ArgKind.Raw, raw));
        }

        return args;
    }

    // Quotes an argument according to the CommandLineToArgvW rules, if needed
    public static string Quote(string arg)
    {
        if (arg.Length > 0 && !arg.Any(c => char.IsWhiteSpace(c) || c == '"'))
            return arg;

        var sb = new StringBuilder("\"");
        int backslashes = 0;
        foreach (var c in arg)
        {
            if (c == '\\')
            {
                backslashes++;
                continue;
            }
            // Backslashes are only special when followed by a quote
            sb.Append('\\', c == '"' ? backslashes * 2 + 1 : backslashes);
            backslashes = 0;
            sb.Append(c);
        }
        sb.Append('\\', backslashes * 2);
        sb.Append('"');
        return sb.ToString();
    }

    [GeneratedRegex("^0x[0-9a-fA-F]+$")]
    private static partial Regex HexRegex();

    [GeneratedRegex("^0x0*$", RegexOptions.IgnoreCase)]
    private static partial Regex ZeroHexRegex();
}
