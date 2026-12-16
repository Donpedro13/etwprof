using System.ComponentModel;
using System.Diagnostics;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text.RegularExpressions;
using EtwprofGui.Interop;

namespace EtwprofGui.Model;

public sealed record ProfileResult(int ExitCode, string? TracePath, string LogPath, string Log, ulong? EventsLost = null)
{
    public bool Succeeded => ExitCode == 0;
}

// Runs etwprof.exe elevated (via UAC). As a non-elevated process can't redirect the I/O of, send CTRL+C to, or
// terminate an elevated one, etwprof is driven via a named event (--stopevent) and writes its output to a temp file
// (--logfile).
// TODO: If the GUI crashes or is killed while profiling, nobody signals the stop event, so the hidden, elevated etwprof
// keeps running until the target exits (possibly never in attach mode). E.g. a new etwprof option (--parentpid) could
// make it stop when the GUI process exits.
public sealed class EtwprofRun : IDisposable
{
    private readonly Process m_process;
    private readonly EventWaitHandle m_stopEvent;
    private readonly string m_logPath;
    private readonly string? m_outputFile;     // --output mode
    private readonly string? m_outputDirectory; // --outdir mode
    private readonly DateTime m_startTime;

    public static bool IsElevated { get; } =
        new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);

    private EtwprofRun(Process process, EventWaitHandle stopEvent, string logPath, ProfileOptions options, DateTime startTime)
    {
        if (options.OutputMode == OutputMode.File)
            m_outputFile = CommandLine.ExpandedOutputFile(options);
        else
            m_outputDirectory = CommandLine.ExpandedOutputDirectory(options);
        m_process = process;
        m_stopEvent = stopEvent;
        m_logPath = logPath;
        m_startTime = startTime;
    }

    // Starts etwprof; returns null if the user cancelled the UAC prompt. Throws on other errors.
    // fromLink: the session was requested by an etwprof:// link; the command line is verified more strictly.
    // logLevel: overrides the log level of the options for this run
    public static EtwprofRun? Start(ProfileOptions options, ProfileMode mode, AttachTarget? target, bool fromLink = false,
                                    LogLevel? logLevel = null)
    {
        var id = Guid.NewGuid().ToString("N");
        var eventName = $@"Local\etwprof-gui-stop-{id}";
        // Verified to work in the MSIX package too (%TEMP% is not virtualized for the elevated etwprof).
        // TODO: Unverified with over-the-shoulder elevation: etwprof then runs as another user, who might not be able to
        // write to this user's %TEMP%.
        var logPath = Path.Combine(Path.GetTempPath(), $"etwprof-gui-{id}.log");

        // etwprof requires the output folder to exist
        Directory.CreateDirectory(options.OutputMode == OutputMode.Folder
            ? CommandLine.ExpandedOutputDirectory(options)
            : Path.GetDirectoryName(Path.GetFullPath(CommandLine.ExpandedOutputFile(options)))!);

        // Full access for the current user and SYSTEM; SYNCHRONIZE for administrators. The latter is needed if the
        // UAC prompt is answered with a different (administrator) account.
        var userSid = WindowsIdentity.GetCurrent().User!.Value;
        var security = new EventWaitHandleSecurity();
        security.SetSecurityDescriptorSddlForm($"D:(A;;GA;;;{userSid})(A;;GA;;;SY)(A;;0x100000;;;BA)");
        var stopEvent = EventWaitHandleAcl.Create(false, EventResetMode.ManualReset, eventName, out bool createdNew, security);
        if (!createdNew)
        {
            stopEvent.Dispose();
            throw new InvalidOperationException($"The event \"{eventName}\" already exists");
        }

        var startTime = DateTime.Now;
        try
        {
            var extra = new CommandLine.Extra(eventName, logPath, logLevel);
            var arguments = CommandLine.Arguments(options, mode, target, extra);
            if (fromLink)
            {
                if (mode != ProfileMode.Attach || target is null)
                    throw new InvalidOperationException("Links can only attach to a process");
                CommandLine.VerifyLinkArguments(arguments, options, target, extra);
            }
            var psi = new ProcessStartInfo(EtwprofInfo.ExePath, arguments)
            {
                UseShellExecute = true,
                Verb = "runas",
                WindowStyle = ProcessWindowStyle.Hidden,
            };
            var process = Process.Start(psi) ?? throw new InvalidOperationException("etwprof.exe could not be started");
            return new EtwprofRun(process, stopEvent, logPath, options, startTime);
        }
        catch (Win32Exception e) when (e.NativeErrorCode == NativeMethods.ERROR_CANCELLED)
        {
            stopEvent.Dispose();
            return null;
        }
        catch
        {
            stopEvent.Dispose();
            throw;
        }
    }

    public void Stop() => m_stopEvent.Set();

    // etwprof prefixes info lines with "LOG:"
    private static readonly string[] s_logPrefixes = ["ERROR:", "WARNING:", "LOG:", "DEBUG:"];

    // Keeps only the lines of etwprof's logger, dropping e.g. the logo and progress lines
    public static string FilterLog(string log)
    {
        var lines = log.Split('\n').Select(l => l.TrimEnd('\r'))
                       .Where(l => s_logPrefixes.Any(p => l.StartsWith(p, StringComparison.Ordinal)));
        return string.Join(Environment.NewLine, lines);
    }

    private static readonly Regex s_eventsLostRegex = new(@"^WARNING: Events lost during profiling: (\d+)", RegexOptions.Multiline);

    public static ulong? ParseEventsLost(string log)
    {
        var match = s_eventsLostRegex.Match(log);
        return match.Success && ulong.TryParse(match.Groups[1].ValueSpan, out var n) && n > 0 ? n : null;
    }

    public async Task<ProfileResult> WaitAsync()
    {
        await m_process.WaitForExitAsync();
        var exitCode = m_process.ExitCode;

        if (exitCode == 0)
        {
            var eventsLost = ParseEventsLost(ReadLog());
            TryDelete(m_logPath);
            return new ProfileResult(0, FindTrace(), m_logPath, "", eventsLost);
        }

        return new ProfileResult(exitCode, null, m_logPath, ReadLog());
    }

    private string? FindTrace()
    {
        if (m_outputFile is not null)
            return m_outputFile;

        // etwprof generates the file name in --outdir mode: take the newest trace written since starting
        // TODO: This is a guess; concurrent runs writing to the same folder can pick the wrong file. etwprof should
        // report the path of the trace it wrote (e.g. a new option that writes it to a file).
        try
        {
            var dir = new DirectoryInfo(m_outputDirectory!);
            return dir.EnumerateFiles("*.etl").Where(f => f.LastWriteTime >= m_startTime.AddSeconds(-2))
                      .OrderByDescending(f => f.LastWriteTime)
                      .FirstOrDefault()?.FullName;
        }
        catch (IOException)
        {
            return null;
        }
    }

    private string ReadLog()
    {
        try
        {
            using var stream = new FileStream(m_logPath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var reader = new StreamReader(stream);
            var lines = reader.ReadToEnd().Split('\n').Select(l => l.TrimEnd('\r')).Where(l => l.Trim().Length > 0);
            return string.Join(Environment.NewLine, lines);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // E.g. command line parsing errors: etwprof reports those to the (hidden) console only, as they happen
            // before the log file argument is validated. Invalid argument values are written to the log file.
            // TODO: The user then only sees the exit code.
            return "";
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
    }

    public void Dispose()
    {
        m_process.Dispose();
        m_stopEvent.Dispose();
    }
}
