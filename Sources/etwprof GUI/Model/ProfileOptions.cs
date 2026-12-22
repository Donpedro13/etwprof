using System.Collections.ObjectModel;
using System.Text.Json.Serialization;
using CommunityToolkit.Mvvm.ComponentModel;

namespace EtwprofGui.Model;

public enum ProfileMode { Attach, Launch }

public enum OutputMode { Folder, File }

public enum LogLevel { Normal, Verbose, Debug }

// A user-mode ETW provider for --enable
public sealed partial class ProviderEntry : ObservableObject
{
    [ObservableProperty] public partial string Name { get; set; } = "";
    [ObservableProperty] public partial string Keywords { get; set; } = "";
    // 0: any, 1-5: Critical, Error, Warning, Information, Verbose
    [ObservableProperty] public partial int Level { get; set; }
    [ObservableProperty] public partial bool Stacks { get; set; }
}

// All persisted profiling options (mirrors etwprof's command line options)
public sealed partial class ProfileOptions : ObservableObject
{
    public const string DefaultOutputDirectory = @"%USERPROFILE%\Documents\etwprof";
    public const int DefaultRate = 1000;

    // Output
    [ObservableProperty] public partial OutputMode OutputMode { get; set; } = OutputMode.Folder;
    [ObservableProperty] public partial string OutputDirectory { get; set; } = DefaultOutputDirectory;
    [ObservableProperty] public partial string OutputFile { get; set; } = "";
    [ObservableProperty] public partial bool Compress { get; set; } = true;

    // Collect
    [ObservableProperty] public partial bool ContextSwitches { get; set; }
    [ObservableProperty] public partial bool Minidump { get; set; }
    [ObservableProperty] public partial string MinidumpFlags { get; set; } = "0x0";

    // Child processes
    [ObservableProperty] public partial bool Children { get; set; }
    [ObservableProperty] public partial bool WaitChildren { get; set; }

    // Advanced
    [ObservableProperty] public partial bool CustomRate { get; set; }
    [ObservableProperty] public partial double Rate { get; set; } = DefaultRate;
    [ObservableProperty] public partial bool StackCaching { get; set; }
    [ObservableProperty] public partial LogLevel LogLevel { get; set; } = LogLevel.Normal;
    public ObservableCollection<ProviderEntry> Providers { get; init; } = [];

    // Launch
    [ObservableProperty] public partial string Executable { get; set; } = "";
    [ObservableProperty] public partial string Arguments { get; set; } = "";

    public void ResetBasic()
    {
        OutputMode = OutputMode.Folder;
        OutputDirectory = DefaultOutputDirectory;
        OutputFile = "";
        Compress = true;
        ContextSwitches = false;
        Minidump = false;
        MinidumpFlags = "0x0";
        Children = false;
        WaitChildren = false;
    }

    public void ResetAdvanced()
    {
        CustomRate = false;
        Rate = DefaultRate;
        StackCaching = false;
        LogLevel = LogLevel.Normal;
        Providers.Clear();
    }

    // --enable value: (GUID|Name|*Name)[:Keywords[:MaxLevel['stack']]][+...]
    // Keywords may be left empty if a level part follows (e.g. Name::'stack'): etwprof then enables all keywords.
    [JsonIgnore]
    public string ProviderString =>
        string.Join("+", Providers.Where(p => p.Name.Trim().Length > 0).Select(p =>
        {
            var s = p.Name.Trim();
            var kw = p.Keywords.Trim();
            bool hasLevelPart = p.Level > 0 || p.Stacks;
            if (kw.Length > 0 || hasLevelPart)
                s += ":" + kw;
            if (hasLevelPart)
                s += ":" + (p.Level > 0 ? p.Level.ToString() : "") + (p.Stacks ? "'stack'" : "");
            return s;
        }));
}

// What to profile in attach mode
public sealed record AttachTarget(int Pid, string Name, bool AllInstances)
{
    public string ArgumentValue => AllInstances ? Name : Pid.ToString();
    public string DisplayText => AllInstances ? $"{Name} (all instances)" : $"{Name} (PID {Pid})";
}

public sealed record RecentLaunch(string Executable, string Arguments, DateTime When)
{
    // Used as the accessible name of the list item
    public override string ToString() => (Executable + " " + Arguments).Trim();
}
