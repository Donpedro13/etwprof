using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EtwprofGui.Interop;
using EtwprofGui.Model;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml.Controls;

namespace EtwprofGui.ViewModels;

public enum AppTab { Attach, Launch, Advanced, About }

public enum ResultKind { None, Success, Failure }

public sealed partial class MainViewModel : ObservableObject
{
    private const int MaxRecentLaunches = 10;

    private readonly Settings m_settings;
    private readonly bool m_saveSettings;
    private readonly DispatcherQueueTimer m_elapsedTimer;
    private readonly DispatcherQueueTimer m_processRefreshTimer;
    private readonly Stopwatch m_elapsed = new();
    private EtwprofRun? m_run;

    // isLinkSession: opened by an etwprof:// link. Such a window uses the default options (plus the link's values, see
    // ApplyLink) and never saves the settings, so a link can't change how the app behaves later.
    public MainViewModel(bool isLinkSession = false)
    {
        m_settings = SettingsStore.Load();
        m_saveSettings = !isLinkSession;
        IsLinkSession = isLinkSession;
        Options = isLinkSession ? new ProfileOptions { OutputDirectory = m_settings.Options.OutputDirectory }
                                : m_settings.Options;
        RecentLaunches = new(m_settings.RecentLaunches);

        Options.PropertyChanged += (_, _) => OnOptionsChanged();
        Options.Providers.CollectionChanged += (_, e) =>
        {
            foreach (var p in e.NewItems?.OfType<ProviderEntry>() ?? [])
                p.PropertyChanged += (_, _) => OnOptionsChanged();
            OnOptionsChanged();
        };
        foreach (var p in Options.Providers)
            p.PropertyChanged += (_, _) => OnOptionsChanged();
        Processes.TargetChanged += (_, _) => OnOptionsChanged();

        var dispatcher = DispatcherQueue.GetForCurrentThread();
        m_elapsedTimer = dispatcher.CreateTimer();
        m_elapsedTimer.Interval = TimeSpan.FromMilliseconds(250);
        m_elapsedTimer.Tick += (_, _) => ElapsedText = FormatElapsed(m_elapsed.Elapsed);

        m_processRefreshTimer = dispatcher.CreateTimer();
        m_processRefreshTimer.Interval = TimeSpan.FromSeconds(2);
        m_processRefreshTimer.Tick += async (_, _) => await Processes.RefreshAsync();
        m_processRefreshTimer.Start();
        _ = Processes.RefreshAsync();

        OnOptionsChanged();
    }

    public ProfileOptions Options { get; }
    public ProcessListViewModel Processes { get; } = new();
    public ObservableCollection<RecentLaunch> RecentLaunches { get; }
    public bool IsElevated => EtwprofRun.IsElevated;
    public bool IsLinkSession { get; }

    // Tabs -----------------------------------------------------------------------------------------------------------

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsMainTab), nameof(IsAdvancedTab), nameof(IsAboutTab), nameof(IsAttachMode),
                              nameof(IsLaunchMode), nameof(ShowIdleBar), nameof(ShowBottomBar))]
    public partial AppTab SelectedTab { get; set; } = AppTab.Attach;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsAttachMode), nameof(IsLaunchMode))]
    public partial ProfileMode Mode { get; set; } = ProfileMode.Attach;

    public bool IsMainTab => SelectedTab is AppTab.Attach or AppTab.Launch;
    public bool IsAdvancedTab => SelectedTab == AppTab.Advanced;
    public bool IsAboutTab => SelectedTab == AppTab.About;
    public bool IsAttachMode => Mode == ProfileMode.Attach;
    public bool IsLaunchMode => Mode == ProfileMode.Launch;
    public bool CanSelectAttach => !IsRunning || Mode == ProfileMode.Attach;
    public bool CanSelectLaunch => !IsRunning || Mode == ProfileMode.Launch;

    partial void OnSelectedTabChanged(AppTab value)
    {
        // Attach/Launch select the mode; Advanced/About keep the current one
        if (value == AppTab.Attach)
            Mode = ProfileMode.Attach;
        else if (value == AppTab.Launch)
            Mode = ProfileMode.Launch;
    }

    partial void OnModeChanged(ProfileMode value) => OnOptionsChanged();

    // Options-derived state ------------------------------------------------------------------------------------------

    [ObservableProperty] public partial string? ValidationError { get; private set; }
    // Shown under the executable text box on the Launch tab
    [ObservableProperty] public partial string? ExecutableError { get; private set; }
    [ObservableProperty] public partial IReadOnlyList<CommandToken> CommandTokens { get; private set; } = [];

    public bool CanStart => ValidationError is null && !IsRunning;

    public int OutputModeIndex
    {
        get => (int)Options.OutputMode;
        set => Options.OutputMode = (OutputMode)Math.Max(0, value);
    }

    public int LogLevelIndex
    {
        get => (int)Options.LogLevel;
        set => Options.LogLevel = (LogLevel)Math.Max(0, value);
    }

    public bool IsOutputFolder => Options.OutputMode == OutputMode.Folder;
    public bool IsOutputFile => Options.OutputMode == OutputMode.File;

    private void OnOptionsChanged()
    {
        var target = Processes.Target;
        ValidationError = CommandLine.Validate(Options, Mode, target);
        ExecutableError = CommandLine.ExecutableError(Options.Executable);
        CommandTokens = CommandLine.Tokens(Options, Mode, target);
        OnPropertyChanged(nameof(CanStart));
        OnPropertyChanged(nameof(OutputModeIndex));
        OnPropertyChanged(nameof(LogLevelIndex));
        OnPropertyChanged(nameof(IsOutputFolder));
        OnPropertyChanged(nameof(IsOutputFile));
    }

    public string CommandLineText => CommandLine.PreviewText(Options, Mode, Processes.Target);

    [RelayCommand]
    private void ResetBasic() => Options.ResetBasic();

    [RelayCommand]
    private void ResetAdvanced() => Options.ResetAdvanced();

    [RelayCommand]
    private void AddProvider() =>
        Options.Providers.Add(new ProviderEntry());

    [RelayCommand]
    private void RemoveProvider(ProviderEntry entry) => Options.Providers.Remove(entry);

    public void SelectRecent(RecentLaunch recent)
    {
        Options.Executable = recent.Executable;
        Options.Arguments = recent.Arguments;
    }

    public WindowPlacement? WindowPlacement
    {
        get => m_settings.Window;
        set => m_settings.Window = value;
    }

    public event EventHandler? ThemeChanged;

    public int ThemeIndex
    {
        get => (int)m_settings.Theme;
        set
        {
            var theme = (AppTheme)Math.Clamp(value, 0, 2);
            if (theme == m_settings.Theme)
                return;
            m_settings.Theme = theme;
            OnPropertyChanged();
            ThemeChanged?.Invoke(this, EventArgs.Empty);
            SaveSettings();
        }
    }

    // Link sessions apply theme changes too, but don't save them (as any other setting)
    public Microsoft.UI.Xaml.ElementTheme ElementTheme => m_settings.Theme switch
    {
        AppTheme.Dark => Microsoft.UI.Xaml.ElementTheme.Dark,
        AppTheme.Light => Microsoft.UI.Xaml.ElementTheme.Light,
        _ => Microsoft.UI.Xaml.ElementTheme.Default,
    };

    public event EventHandler? PreferencesCleared;

    // Restores all options (including the launch target), the recent launches, the window placement and the theme to
    // their defaults
    public void ClearPreferences()
    {
        Options.ResetBasic();
        Options.ResetAdvanced();
        Options.Executable = "";
        Options.Arguments = "";
        RecentLaunches.Clear();
        m_settings.Window = null;
        ThemeIndex = (int)AppTheme.System;
        SaveSettings();
        PreferencesCleared?.Invoke(this, EventArgs.Empty);
    }

    public void SaveSettings()
    {
        if (!m_saveSettings)
            return;
        m_settings.RecentLaunches = [.. RecentLaunches];
        SettingsStore.Save(m_settings);
    }

    // Running --------------------------------------------------------------------------------------------------------

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanStart), nameof(IsIdle), nameof(CanSelectAttach), nameof(CanSelectLaunch),
                              nameof(ShowIdleBar), nameof(ShowBottomBar))]
    public partial bool IsRunning { get; private set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanStop))]
    public partial bool IsStopping { get; private set; }

    [ObservableProperty] public partial string RunningTitle { get; private set; } = "";
    [ObservableProperty] public partial string ElapsedText { get; private set; } = "00:00";

    public bool IsIdle => !IsRunning;
    public bool CanStop => !IsStopping;
    public bool ShowIdleBar => !IsRunning && IsMainTab;
    public bool ShowBottomBar => IsRunning || IsMainTab;

    // Raised when starting etwprof failed (not when the UAC prompt was cancelled)
    public event EventHandler<string>? StartFailed;

    [RelayCommand]
    public async Task StartAsync()
    {
        if (!CanStart)
            return;
        await RunAsync(Mode, Processes.Target, fromLink: false);
    }

    [RelayCommand]
    private async Task RerunWithDebugAsync()
    {
        if (!CanStart)
            return;
        await RunAsync(Mode, Processes.Target, fromLink: false, LogLevel.Debug);
    }

    // Starts profiling as requested by an etwprof:// link (after the user confirmed it). The options were set up by
    // ApplyLink; only the output folder may have been changed by the user.
    public async Task StartFromLinkAsync(LinkRequest link, string outputDirectory)
    {
        if (IsRunning)
            return;
        var (count, pid) = CountProcesses(link.TargetName);
        if (count == 0)
        {
            StartFailed?.Invoke(this, $"{link.TargetName} is not running.");
            return;
        }

        Options.OutputMode = OutputMode.Folder;
        Options.OutputDirectory = outputDirectory;
        var target = new AttachTarget(pid!.Value, link.TargetName, AllInstances: true);
        if (CommandLine.Validate(Options, ProfileMode.Attach, target) is { } error)
        {
            StartFailed?.Invoke(this, error);
            return;
        }
        SelectedTab = AppTab.Attach;
        await RunAsync(ProfileMode.Attach, target, fromLink: true);
    }

    // A fresh window opened by a link: apply its values to the (default) options
    public void ApplyLink(LinkRequest link)
    {
        if (!IsLinkSession)
            throw new InvalidOperationException("Not a link session");
        link.Apply(Options);
        SelectedTab = AppTab.Attach;
    }

    // The number of running processes with this image name (e.g. notepad.exe), and the PID of one of them
    public static (int Count, int? FirstPid) CountProcesses(string imageName)
    {
        var name = Path.GetFileNameWithoutExtension(imageName);
        var processes = Process.GetProcessesByName(name);
        try
        {
            return (processes.Length, processes.Length > 0 ? processes[0].Id : null);
        }
        finally
        {
            foreach (var p in processes)
                p.Dispose();
        }
    }

    private async Task RunAsync(ProfileMode mode, AttachTarget? target, bool fromLink, LogLevel? logLevel = null)
    {
        // CanStart might be stale (e.g. the selected process has just exited)
        if (CommandLine.Validate(Options, mode, target) is { } error)
        {
            OnOptionsChanged();
            StartFailed?.Invoke(this, error);
            return;
        }
        DismissResult();
        m_lastRunFromLink = fromLink;
        m_lastRunLogLevel = logLevel ?? Options.LogLevel;
        try
        {
            m_run = EtwprofRun.Start(Options, mode, target, fromLink, logLevel);
        }
        catch (Exception e) when (e is Win32Exception or IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            StartFailed?.Invoke(this, e.Message);
            return;
        }
        if (m_run is null)
            return;     // UAC prompt cancelled

        if (mode == ProfileMode.Launch)
            AddRecent();
        SaveSettings();

        RunningTitle = "Profiling " + (mode == ProfileMode.Attach
            ? target!.DisplayText
            : Path.GetFileName(Options.Executable.Trim().Trim('"')));
        ElapsedText = "00:00";
        IsStopping = false;
        IsRunning = true;
        m_elapsed.Restart();
        m_elapsedTimer.Start();

        try
        {
            ShowResult(await m_run.WaitAsync());
        }
        finally
        {
            m_elapsedTimer.Stop();
            m_elapsed.Stop();
            m_run.Dispose();
            m_run = null;
            IsRunning = false;
            IsStopping = false;
        }
    }

    [RelayCommand]
    public void Stop()
    {
        if (m_run is null || IsStopping)
            return;
        IsStopping = true;
        RunningTitle = "Finishing trace…";
        m_run.Stop();
    }

    private void AddRecent()
    {
        var exe = Options.Executable.Trim();
        var args = Options.Arguments.Trim();
        var existing = RecentLaunches.FirstOrDefault(r => r.Executable.Equals(exe, StringComparison.OrdinalIgnoreCase) &&
                                                          r.Arguments == args);
        if (existing is not null)
            RecentLaunches.Remove(existing);
        RecentLaunches.Insert(0, new RecentLaunch(exe, args, DateTime.Now));
        while (RecentLaunches.Count > MaxRecentLaunches)
            RecentLaunches.RemoveAt(RecentLaunches.Count - 1);
    }

    private static string FormatElapsed(TimeSpan t) =>
        t.TotalHours >= 1 ? t.ToString(@"h\:mm\:ss") : t.ToString(@"mm\:ss");

    // Result ---------------------------------------------------------------------------------------------------------

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSuccess), nameof(IsFailure))]
    public partial ResultKind Result { get; private set; }

    [ObservableProperty] public partial string ResultTitle { get; private set; } = "";
    [ObservableProperty] public partial string ResultMessage { get; private set; } = "";
    [ObservableProperty] public partial string ResultLog { get; private set; } = "";

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(OpenTraceCommand))]
    public partial bool CanOpenTrace { get; private set; }

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CopyTracePathCommand))]
    public partial bool HasTracePath { get; private set; }

    // Nothing can open .etl files, so WPA (the usual viewer) is most likely not installed
    [ObservableProperty] public partial bool ShowInstallWpa { get; private set; }

    private const string WpaStoreUrl = "https://apps.microsoft.com/detail/9N58QRW40DFW";
    [ObservableProperty] public partial bool CanRerunWithDebug { get; private set; }

    public bool IsSuccess => Result == ResultKind.Success;
    public bool IsFailure => Result == ResultKind.Failure;

    // Lost events (successful runs only)
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasLostEvents), nameof(LostEventsTitle), nameof(SuccessSeverity))]
    public partial ulong? EventsLost { get; private set; }

    public bool HasLostEvents => EventsLost is > 0;
    public string LostEventsTitle => EventsLost is { } n ? $"{n:N0} event{(n == 1 ? "" : "s")} lost" : "";
    public string LostEventsMessage =>
        "Try reducing the set of and/or the frequency of events, choose a different and/or faster drive for the trace save location, stop I/O intensive programs.";

    // The success panel turns into a warning if events were lost
    public InfoBarSeverity SuccessSeverity => HasLostEvents ? InfoBarSeverity.Warning : InfoBarSeverity.Success;

    private ProfileResult? m_lastResult;
    private bool m_lastRunFromLink;
    private LogLevel m_lastRunLogLevel;

    private void ShowResult(ProfileResult r)
    {
        m_lastResult = r;
        EventsLost = r.Succeeded ? r.EventsLost : null;
        if (r.Succeeded)
        {
            ResultTitle = r.TracePath is not null && File.Exists(r.TracePath)
                ? $"Trace saved · {FormatSize(new FileInfo(r.TracePath).Length)}"
                : "Trace saved";
            ResultMessage = r.TracePath ?? (Options.OutputMode == OutputMode.Folder ? CommandLine.ExpandedOutputDirectory(Options) : "");
            ResultLog = "";
            CanOpenTrace = r.TracePath is not null && NativeMethods.HasFileAssociation(Path.GetExtension(r.TracePath));
            HasTracePath = r.TracePath is not null;
            ShowInstallWpa = !NativeMethods.HasFileAssociation(".etl");
            Result = ResultKind.Success;
        }
        else
        {
            ResultTitle = "Profiling failed";
            ResultMessage = $"Exit code: {r.ExitCode}";
            ResultLog = EtwprofRun.FilterLog(r.Log);
            // Re-running needs the target selected in the process list, which a link session doesn't have
            CanRerunWithDebug = m_lastRunLogLevel != LogLevel.Debug && !m_lastRunFromLink;
            Result = ResultKind.Failure;
        }
        OnPropertyChanged(nameof(HasLog));
        OnPropertyChanged(nameof(HasFailureDetails));
    }

    [RelayCommand]
    public void DismissResult() => Result = ResultKind.None;

    [RelayCommand(CanExecute = nameof(CanOpenTrace))]
    private void OpenTrace()
    {
        if (m_lastResult?.TracePath is { } path)
            ShellOpen(path);
    }

    // Optimistic: assume WPA gets installed, rather than re-checking the association later
    [RelayCommand]
    private void InstallWpa()
    {
        ShellOpen(WpaStoreUrl);
        CanOpenTrace = m_lastResult?.TracePath is not null;
    }

    [RelayCommand(CanExecute = nameof(HasTracePath))]
    private void CopyTracePath()
    {
        if (m_lastResult?.TracePath is not { } path)
            return;
        var package = new Windows.ApplicationModel.DataTransfer.DataPackage();
        package.SetText(path);
        Windows.ApplicationModel.DataTransfer.Clipboard.SetContent(package);
    }

    [RelayCommand]
    private void ShowInFolder()
    {
        if (m_lastResult?.TracePath is { } path && File.Exists(path))
            Process.Start("explorer.exe", $"/select,\"{path}\"");
        else if (Options.OutputMode == OutputMode.Folder)
            ShellOpen(CommandLine.ExpandedOutputDirectory(Options));
    }

    [RelayCommand]
    private void OpenLog()
    {
        if (m_lastResult is not null && File.Exists(m_lastResult.LogPath))
            ShellOpen(m_lastResult.LogPath);
    }

    public bool HasLog => m_lastResult is not null && File.Exists(m_lastResult.LogPath);

    // E.g. etwprof fails before creating its log file on argument errors, and there is nothing to re-run after a debug run
    public bool HasFailureDetails => ResultLog.Length > 0 || CanRerunWithDebug || HasLog;

    public static void ShellOpen(string path)
    {
        try
        {
            Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (Win32Exception)
        {
            // E.g. no application is associated with the file type
        }
    }

    private static string FormatSize(long bytes) =>
        bytes >= 1L << 30 ? $"{bytes / (double)(1L << 30):0.0} GB" :
        bytes >= 1L << 20 ? $"{bytes / (double)(1L << 20):0.0} MB" : $"{bytes / 1024.0:0} KB";

    // Called when the window is being closed while profiling
    // TODO: The GUI exits without waiting for etwprof, so its temp log file is never deleted.
    public void StopForExit()
    {
        if (m_run is not null && !IsStopping)
            m_run.Stop();
        SaveSettings();
    }
}
