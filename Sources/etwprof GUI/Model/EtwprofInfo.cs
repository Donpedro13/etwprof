using System.Diagnostics;
using System.Text;

namespace EtwprofGui.Model;

// Information about the bundled etwprof.exe, as reported by "etwprof --version"
public sealed class EtwprofInfo
{
    // The folder of etwprof.exe (and its 3rd party binaries): the MSIX package contains them next to the GUI, while the
    // unpackaged GUI lives in the "etwprof GUI" subfolder of etwprof's folder
    public static string BinariesDirectory { get; } = ProtocolRegistration.IsPackaged
        ? AppContext.BaseDirectory
        : Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory))!;

    public static string ExePath { get; } = Path.Combine(BinariesDirectory, "etwprof.exe");

    // Raw output of --version (or an error message)
    public string Text { get; private init; } = "";
    public bool Succeeded { get; private init; }
    // E.g. "0.4 (x64)"
    public string Version { get; private init; } = "";
    // Ordered key/value pairs, e.g. ("Git revision", "3068440, master")
    public IReadOnlyList<KeyValuePair<string, string>> Details { get; private init; } = [];

    public static async Task<EtwprofInfo> QueryAsync()
    {
        try
        {
            var psi = new ProcessStartInfo(ExePath, "--version")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                StandardOutputEncoding = Encoding.UTF8,
            };
            using var process = Process.Start(psi)!;
            var output = await process.StandardOutput.ReadToEndAsync();
            await process.WaitForExitAsync();
            if (process.ExitCode != 0)
                return new() { Text = $"etwprof --version failed with exit code {process.ExitCode}" };
            return Parse(output);
        }
        catch (Exception e)
        {
            return new() { Text = $"Unable to run {ExePath}: {e.Message}" };
        }
    }

    // Format:
    //   etwprof<TAB>Version 0.4 (x64) [DEBUG BUILD] - https://github.com/Donpedro13/etwprof
    //   <empty line>
    //   git revision:<TAB>3068440, master
    //   ...
    private static EtwprofInfo Parse(string output)
    {
        var lines = output.Split('\n').Select(l => l.TrimEnd('\r'))
                          .Where(l => l.Length > 0 && !l.StartsWith("DEBUG:", StringComparison.Ordinal)).ToList();
        var details = new List<KeyValuePair<string, string>>();
        var version = "";
        foreach (var line in lines)
        {
            if (line.StartsWith("etwprof\t", StringComparison.Ordinal))
            {
                version = line["etwprof\t".Length..];
                var dash = version.IndexOf(" - ", StringComparison.Ordinal);
                if (dash >= 0)
                    version = version[..dash];
                if (version.StartsWith("Version ", StringComparison.Ordinal))
                    version = version["Version ".Length..];
                details.Add(new("Version", version));
                continue;
            }
            var colon = line.IndexOf(":\t", StringComparison.Ordinal);
            if (colon > 0)
            {
                var key = line[..colon];
                details.Add(new(char.ToUpperInvariant(key[0]) + key[1..], line[(colon + 2)..].Trim()));
            }
        }
        details.Add(new("Location", ExePath));

        return new()
        {
            Text = string.Join(Environment.NewLine, lines),
            Succeeded = true,
            Version = version,
            Details = details,
        };
    }
}
