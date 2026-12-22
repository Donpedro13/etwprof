using System.Globalization;
using System.Text.RegularExpressions;

namespace EtwprofGui.Model;

// A user-mode provider requested by a link. Keywords is the effective keyword mask (null: all keywords), Level is the
// max. level (null: any level).
public sealed record LinkProvider(string Name, ulong? Keywords, int? Level, bool Stacks)
{
    private static readonly string[] s_levelNames = ["Critical", "Error", "Warning", "Information", "Verbose"];

    // The keyword mask is always passed on in canonical hexadecimal form, never as it appeared in the link
    public ProviderEntry ToEntry() => new()
    {
        Name = Name,
        Keywords = Keywords is { } keywords ? "0x" + keywords.ToString("X", CultureInfo.InvariantCulture) : "",
        Level = Level ?? 0,
        Stacks = Stacks,
    };

    public string Details =>
        (Keywords is { } keywords ? "Keywords 0x" + keywords.ToString("X", CultureInfo.InvariantCulture) : "All keywords") +
        (Level is { } level ? $", max. level {level} ({s_levelNames[level - 1]})" : ", any level") +
        (Stacks ? ", with call stacks" : "");

    // Used as the accessible name of the list item
    public override string ToString() => $"{Name}: {Details}";
}

// What an etwprof:// link asks for. Only typed values: no string from the link is passed on, except the (validated)
// target and provider names. Null means "not specified" (the default is used).
public sealed record LinkRequest(string TargetName, bool? Compress, bool? ContextSwitches, bool? Children,
                                 bool? WaitChildren, bool? Minidump, IReadOnlyList<LinkProvider> Providers)
{
    // Applies the request to (default) options. Links can only attach, so the launch fields are left alone.
    public void Apply(ProfileOptions o)
    {
        o.OutputMode = OutputMode.Folder;
        // The default is no providers, so the link's list replaces whatever is there
        o.Providers.Clear();
        foreach (var provider in Providers)
            o.Providers.Add(provider.ToEntry());
        if (Compress is { } compress)
            o.Compress = compress;
        if (ContextSwitches is { } cswitch)
            o.ContextSwitches = cswitch;
        if (Children is { } children)
            o.Children = children;
        if (WaitChildren is { } waitChildren)
            o.WaitChildren = waitChildren;
        if (Minidump is { } minidump)
            o.Minidump = minidump;
    }
}

// Parses etwprof://profile/<name>.exe[?key=value(&key=value)*] links (one-click attach profiling).
// User-mode providers: provider=<name>[:<keywords>][:<level>][:stack] (may be repeated), see ParseProvider.
//
// This is a deliberately strict, hand-written parser: System.Uri (and HttpUtility.ParseQueryString) normalize and
// unescape their input, merge duplicate keys, etc., so we would validate something else than what was received. Here,
// anything that is not exactly in the grammar rejects the whole link.
public static partial class ProfileLink
{
    public const string Scheme = "etwprof";
    public const int MaxLength = 1024;
    public const int MaxProviders = 16;

    private const string Prefix = Scheme + "://profile/";

    // Returns null if the link is invalid. Deliberately no details: an invalid link is a broken or malicious link, and
    // there is nothing the user could fix.
    public static LinkRequest? Parse(string link)
    {
        if (link.Length > MaxLength || !link.All(IsAllowedChar) ||
            !link.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase))
            return null;

        var rest = link[Prefix.Length..];
        var queryStart = rest.IndexOf('?');
        var path = queryStart < 0 ? rest : rest[..queryStart];
        var query = queryStart < 0 ? null : rest[(queryStart + 1)..];

        if (path.EndsWith('/'))
            path = path[..^1];
        var target = DecodeSpaces(path);
        if (path.Contains('/') || target is null || !IsValidTargetName(target))
            return null;

        bool? compress = null, cswitch = null, children = null, waitChildren = null, minidump = null;
        var providers = new List<LinkProvider>();
        if (query is not null)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            var providerNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var part in query.Split('&'))
            {
                var eq = part.IndexOf('=');
                if (eq <= 0 || eq == part.Length - 1)
                    return null;
                var key = part[..eq];
                var value = part[(eq + 1)..];

                // The only parameter that may be repeated (once per provider)
                if (key == "provider")
                {
                    if (providers.Count == MaxProviders || ParseProvider(value) is not { } provider ||
                        !providerNames.Add(provider.Name))
                        return null;
                    providers.Add(provider);
                    continue;
                }

                if (!seen.Add(key))
                    return null;

                bool valid = key switch
                {
                    "compress" => TryParse(value, "etw", "off", out compress),
                    "cswitch" => TryParse(value, "true", "false", out cswitch),
                    "children" => TryParse(value, "true", "false", out children),
                    "waitchildren" => TryParse(value, "true", "false", out waitChildren),
                    "mdump" => TryParse(value, "true", "false", out minidump),
                    _ => false,
                };
                if (!valid)
                    return null;
            }
        }
        if (waitChildren == true && children != true)
            return null;

        return new LinkRequest(target, compress, cswitch, children, waitChildren, minidump, providers);
    }
    // Also used right before starting etwprof (defence in depth)
    public static bool IsValidTargetName(string name) =>
        TargetRegex().IsMatch(name) && !name.Contains("..", StringComparison.Ordinal);

    // The --enable value a link session may pass to etwprof (as built by ProfileOptions.ProviderString from the parsed
    // providers). Used right before starting etwprof (defence in depth).
    public static bool IsValidEnableValue(string value) => EnableValueRegex().IsMatch(value);

    // <name>[:<keywords>][:<level>][:stack], where
    //  - name: a registered provider name, a GUID (8-4-4-4-12 form), or *Name (TraceLogging); spaces as "%20"
    //  - keywords: keyword mask, 1-16 hexadecimal digits with a "0x" prefix, optionally negated with a leading '~'. May
    //    be left empty if a level follows (e.g. Name::4). The resulting mask must not be zero.
    //  - level: max. level, 1-5
    //  - stack: collect call stacks
    // Unlike etwprof's own syntax, this uses no quotes or '+', and numbers have exactly one form (no octal/decimal
    // ambiguity, no silent truncation or overflow).
    private static LinkProvider? ParseProvider(string value)
    {
        var fields = value.Split(':');
        bool stacks = fields.Length > 1 && fields[^1] == "stack";
        if (stacks)
            fields = fields[..^1];
        if (fields.Length > 3)
            return null;

        var name = DecodeSpaces(fields[0]);
        if (name is null || !ProviderNameRegex().IsMatch(name))
            return null;

        ulong? keywords = null;
        if (fields.Length >= 2)
        {
            if (fields[1].Length > 0)
            {
                if (!TryParseKeywords(fields[1], out var mask))
                    return null;
                keywords = mask;
            }
            else if (fields.Length == 2)
                return null;
        }

        int? level = null;
        if (fields.Length == 3)
        {
            if (fields[2] is not [>= '1' and <= '5'])
                return null;
            level = fields[2][0] - '0';
        }

        return new LinkProvider(name, keywords, level, stacks);
    }

    private static bool TryParseKeywords(string text, out ulong mask)
    {
        mask = 0;
        var match = KeywordsRegex().Match(text);
        if (!match.Success)
            return false;
        mask = ulong.Parse(match.Groups[2].ValueSpan, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture);
        if (match.Groups[1].Length > 0)
            mask = ~mask;
        return mask != 0;   // etwprof rejects an empty mask, and it would collect nothing
    }

    // Letters, digits and the few characters the grammar needs. Excludes e.g. whitespace, quotes, '\', '#', '@', '+'.
    private static bool IsAllowedChar(char c) =>
        c is (>= 'a' and <= 'z') or (>= 'A' and <= 'Z') or (>= '0' and <= '9') or
             ':' or '/' or '?' or '&' or '=' or '.' or '_' or '-' or '%' or '*' or '~';

    // Only "%20" (space) is decoded; any other escape sequence makes the name invalid
    private static string? DecodeSpaces(string text)
    {
        var decoded = text.Replace("%20", " ", StringComparison.Ordinal);
        return decoded.Contains('%') ? null : decoded;
    }

    private static bool TryParse(string value, string trueValue, string falseValue, out bool? result)
    {
        result = value == trueValue ? true : value == falseValue ? false : null;
        return result is not null;
    }
    [GeneratedRegex(@"^[A-Za-z0-9][A-Za-z0-9 ._-]{0,250}\.[Ee][Xx][Ee]$")]
    private static partial Regex TargetRegex();

    // Optional '*', then no leading '-' or space (so it can't look like an option), no trailing space (names are trimmed)
    private const string ProviderNamePattern = @"\*?[A-Za-z0-9._](?:[A-Za-z0-9 ._-]{0,254}[A-Za-z0-9._-])?";

    [GeneratedRegex("^" + ProviderNamePattern + "$")]
    private static partial Regex ProviderNameRegex();

    [GeneratedRegex("^(~?)0x([0-9A-Fa-f]{1,16})$")]
    private static partial Regex KeywordsRegex();

    // (Name[:0xKeywords[:LevelPart] | ::LevelPart])(+...), where LevelPart is Level | [Level]'stack', at most
    // MaxProviders (16) entries
    private const string EnableLevelPattern = "(?:[1-5]|[1-5]?'stack')";
    private const string EnableEntryPattern =
        ProviderNamePattern + "(?::0x[0-9A-Fa-f]{1,16}(?::" + EnableLevelPattern + ")?|::" + EnableLevelPattern + ")?";

    [GeneratedRegex("^" + EnableEntryPattern + @"(?:\+" + EnableEntryPattern + "){0,15}$")]
    private static partial Regex EnableValueRegex();
}
