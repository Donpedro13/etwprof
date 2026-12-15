using System.Runtime.InteropServices;
using EtwprofGui.Interop;

namespace EtwprofGui.Model;

public sealed record ProviderInfo(string Name, Guid Guid)
{
    public string GuidText => Guid.ToString("D");

    // Used as the accessible name of the suggestion
    public override string ToString() => Name;
}

// Providers registered on this computer, as resolved by etwprof (same API). Enumeration can take a while, so it runs
// once on the thread pool and the result is shared.
public static class ProviderCatalog
{
    private static readonly Lazy<Task<ProviderInfo[]>> s_providers =
        new(() => Task.Run(Enumerate));

    public static Task<ProviderInfo[]> GetAsync() => s_providers.Value;

    // Prefix matches first, then matches at the start of a name segment (e.g. "rpc" in "Microsoft-Windows-RPC"), then
    // other substring matches; each group in alphabetical order (the catalog is sorted)
    public static List<ProviderInfo> Filter(IReadOnlyList<ProviderInfo> providers, string text)
    {
        text = text.Trim();
        if (text.Length == 0)
            return [.. providers];

        var prefix = new List<ProviderInfo>();
        var segment = new List<ProviderInfo>();
        var other = new List<ProviderInfo>();
        foreach (var p in providers)
        {
            if (p.Name.StartsWith(text, StringComparison.OrdinalIgnoreCase) ||
                p.GuidText.StartsWith(text, StringComparison.OrdinalIgnoreCase))
                prefix.Add(p);
            else if (IsSegmentStartMatch(p.Name, text))
                segment.Add(p);
            else if (p.Name.Contains(text, StringComparison.OrdinalIgnoreCase))
                other.Add(p);
        }
        prefix.AddRange(segment);
        prefix.AddRange(other);
        return prefix;
    }

    private static bool IsSegmentStartMatch(string name, string text)
    {
        const StringComparison Cmp = StringComparison.OrdinalIgnoreCase;
        for (int i = name.IndexOf(text, Cmp); i > 0; i = name.IndexOf(text, i + 1, Cmp))
        {
            if (!char.IsLetterOrDigit(name[i - 1]))
                return true;
        }
        return false;
    }

    private static ProviderInfo[] Enumerate()
    {
        const int ERROR_INSUFFICIENT_BUFFER = 122;
        const int HeaderSize = 8;       // NumberOfProviders, Reserved
        const int EntrySize = 24;       // GUID ProviderGuid, ULONG SchemaSource, ULONG ProviderNameOffset

        uint size = 0;
        IntPtr buffer = IntPtr.Zero;
        try
        {
            // The set of providers may change between calls, hence the loop
            int status = NativeMethods.TdhEnumerateProviders(IntPtr.Zero, ref size);
            while (status == ERROR_INSUFFICIENT_BUFFER)
            {
                Marshal.FreeHGlobal(buffer);
                buffer = Marshal.AllocHGlobal((int)size);
                status = NativeMethods.TdhEnumerateProviders(buffer, ref size);
            }
            if (status != 0)
                return [];

            int count = Marshal.ReadInt32(buffer);
            var byName = new Dictionary<string, ProviderInfo>(count, StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < count; i++)
            {
                IntPtr entry = buffer + HeaderSize + i * EntrySize;
                var guidBytes = new byte[16];
                Marshal.Copy(entry, guidBytes, 0, 16);
                int nameOffset = Marshal.ReadInt32(entry, 20);
                string? name = Marshal.PtrToStringUni(buffer + nameOffset);
                if (!string.IsNullOrWhiteSpace(name))
                    byName.TryAdd(name, new ProviderInfo(name, new Guid(guidBytes)));
            }
            return [.. byName.Values.OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase)];
        }
        catch (Exception)
        {
            return [];
        }
        finally
        {
            Marshal.FreeHGlobal(buffer);
        }
    }
}
