using System.Collections.ObjectModel;
using System.Diagnostics;
using CommunityToolkit.Mvvm.ComponentModel;
using EtwprofGui.Interop;
using EtwprofGui.Model;

namespace EtwprofGui.ViewModels;

public sealed partial class ProcessItem : ObservableObject
{
    public required int Pid { get; init; }
    public required string Name { get; init; }
    public required int SessionId { get; init; }
    public string Badge => Name.Length > 0 ? char.ToUpperInvariant(Name[0]).ToString() : "?";
    public int BadgeColorIndex => Bind.BadgeColorIndex(Name);

    [ObservableProperty] public partial double Cpu { get; set; }
    [ObservableProperty] public partial string CpuText { get; set; } = "";
    [ObservableProperty] public partial long Memory { get; set; }
    [ObservableProperty] public partial string MemoryText { get; set; } = "";
    [ObservableProperty] public partial string Title { get; set; } = "";

    internal TimeSpan? LastCpuTime { get; set; }

    // Used as the accessible name of the list item
    public override string ToString() => $"{Name}, PID {Pid}";

    internal bool CpuTimeInaccessible { get; set; }
}

public enum ProcessSortColumn { Name, Pid, Cpu, Memory, Title }

// The process list of the Attach tab
public sealed partial class ProcessListViewModel : ObservableObject
{
    // Processes without an image file; etwprof's name matching does not use an .exe extension for these
    private static readonly HashSet<string> s_pseudoProcesses =
        new(StringComparer.OrdinalIgnoreCase) { "System", "Registry", "Memory Compression", "Secure System", "vmmem", "vmmemWSA" };
    private static readonly int s_currentSessionId = Process.GetCurrentProcess().SessionId;

    private readonly Dictionary<int, ProcessItem> m_all = [];
    private readonly Stopwatch m_sinceLastRefresh = new();
    private bool m_refreshing;
    private bool m_syncing;

    public ObservableCollection<ProcessItem> Items { get; } = [];

    [ObservableProperty] public partial string Filter { get; set; } = "";
    [ObservableProperty] public partial bool ShowAllUsers { get; set; }
    [ObservableProperty] public partial ProcessSortColumn SortColumn { get; set; } = ProcessSortColumn.Name;
    [ObservableProperty] public partial bool SortDescending { get; set; }
    [ObservableProperty] public partial ProcessItem? SelectedItem { get; set; }
    [ObservableProperty] public partial bool AllInstances { get; set; }
    [ObservableProperty] public partial int InstanceCount { get; set; }

    public AttachTarget? Target =>
        SelectedItem is { } p ? new AttachTarget(p.Pid, p.Name, AllInstances && InstanceCount > 1) : null;

    public event EventHandler? TargetChanged;

    partial void OnFilterChanged(string value) => ApplyView();
    partial void OnShowAllUsersChanged(bool value) => ApplyView();
    partial void OnSortColumnChanged(ProcessSortColumn value) => ApplyView();
    partial void OnSortDescendingChanged(bool value) => ApplyView();

    partial void OnSelectedItemChanged(ProcessItem? value)
    {
        // Ignore the transient deselection while the list is being reordered
        if (m_syncing)
            return;
        OnSelectionChanged();
    }

    private void OnSelectionChanged()
    {
        AllInstances = false;
        UpdateInstanceCount();
        TargetChanged?.Invoke(this, EventArgs.Empty);
    }

    partial void OnAllInstancesChanged(bool value) => TargetChanged?.Invoke(this, EventArgs.Empty);

    public void Sort(ProcessSortColumn column)
    {
        if (SortColumn == column)
        {
            SortDescending = !SortDescending;
        }
        else
        {
            SortColumn = column;
            SortDescending = column is ProcessSortColumn.Cpu or ProcessSortColumn.Memory;
        }
    }

    public async Task RefreshAsync()
    {
        if (m_refreshing)
            return;
        m_refreshing = true;
        try
        {
            var elapsed = m_sinceLastRefresh.Elapsed;
            m_sinceLastRefresh.Restart();
            var known = m_all.ToDictionary(kv => kv.Key, kv => kv.Value);
            var snapshot = await Task.Run(() => TakeSnapshot(known, elapsed));

            m_all.Clear();
            foreach (var (item, cpu, memory, title, cpuTime) in snapshot)
            {
                m_all[item.Pid] = item;
                item.Cpu = cpu ?? 0;
                item.CpuText = cpu is { } c ? c.ToString("0.0") : "";
                item.Memory = memory;
                item.MemoryText = FormatMemory(memory);
                item.Title = title;
                item.LastCpuTime = cpuTime;
            }
            ApplyView();
        }
        finally
        {
            m_refreshing = false;
        }
    }

    private static List<(ProcessItem, double?, long, string, TimeSpan?)> TakeSnapshot(Dictionary<int, ProcessItem> known,
                                                                                    TimeSpan elapsed)
    {
        var titles = NativeMethods.GetMainWindowTitles();
        var result = new List<(ProcessItem, double?, long, string, TimeSpan?)>();
        foreach (var process in Process.GetProcesses())
        {
            using (process)
            {
                if (process.Id == 0)
                    continue;
                if (!known.TryGetValue(process.Id, out var item) || item.Name != ImageName(process))
                {
                    item = new ProcessItem { Pid = process.Id, Name = ImageName(process), SessionId = process.SessionId };
                }

                TimeSpan? cpuTime = null;
                if (!item.CpuTimeInaccessible)
                {
                    try
                    {
                        cpuTime = process.TotalProcessorTime;
                    }
                    catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
                    {
                        item.CpuTimeInaccessible = true;    // Don't try again (exceptions are expensive)
                    }
                }

                double? cpu = null;
                if (cpuTime is { } now && item.LastCpuTime is { } before && elapsed > TimeSpan.Zero)
                    cpu = Math.Clamp((now - before) / elapsed / Environment.ProcessorCount * 100, 0, 100);

                long memory = 0;
                try
                {
                    memory = process.WorkingSet64;
                }
                catch (InvalidOperationException)
                {
                }

                result.Add((item, cpu, memory, titles.GetValueOrDefault(process.Id, ""), cpuTime));
            }
        }
        return result;
    }

    private static string ImageName(Process p) =>
        s_pseudoProcesses.Contains(p.ProcessName) ? p.ProcessName : p.ProcessName + ".exe";

    private static string FormatMemory(long bytes) =>
        bytes <= 0 ? "" : bytes >= 1L << 30 ? $"{bytes / (double)(1L << 30):0.0} GB" : $"{bytes / (double)(1L << 20):0.0} MB";

    // Filters and sorts the known processes into Items, keeping the existing item objects (and thus the selection)
    private void ApplyView()
    {
        var filter = Filter.Trim();
        IEnumerable<ProcessItem> query = m_all.Values;
        if (!ShowAllUsers)
            query = query.Where(p => p.SessionId == s_currentSessionId);
        if (filter.Length > 0)
        {
            query = query.Where(p => p.Name.Contains(filter, StringComparison.OrdinalIgnoreCase) ||
                                     p.Title.Contains(filter, StringComparison.OrdinalIgnoreCase) ||
                                     p.Pid.ToString().StartsWith(filter, StringComparison.Ordinal));
        }

        query = SortColumn switch
        {
            ProcessSortColumn.Pid => query.OrderBy(p => p.Pid),
            ProcessSortColumn.Cpu => query.OrderBy(p => p.Cpu).ThenBy(p => p.Name, StringComparer.OrdinalIgnoreCase),
            ProcessSortColumn.Memory => query.OrderBy(p => p.Memory).ThenBy(p => p.Name, StringComparer.OrdinalIgnoreCase),
            ProcessSortColumn.Title => query.OrderBy(p => p.Title.Length == 0).ThenBy(p => p.Title, StringComparer.CurrentCultureIgnoreCase),
            _ => query.OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ThenBy(p => p.Pid),
        };
        var desired = query.ToList();
        if (SortDescending && SortColumn != ProcessSortColumn.Title)
            desired.Reverse();

        var selected = SelectedItem;
        m_syncing = true;
        try
        {
            var desiredSet = desired.ToHashSet();
            for (int i = Items.Count - 1; i >= 0; i--)
            {
                if (!desiredSet.Contains(Items[i]))
                    Items.RemoveAt(i);
            }
            for (int i = 0; i < desired.Count; i++)
            {
                if (i < Items.Count && ReferenceEquals(Items[i], desired[i]))
                    continue;
                int existing = Items.IndexOf(desired[i]);
                if (existing >= 0)
                    Items.Move(existing, i);
                else
                    Items.Insert(i, desired[i]);
            }
        }
        finally
        {
            m_syncing = false;
        }

        // Restore the selection if reordering cleared it; drop it if the process is gone (or filtered out)
        var keep = selected;
        if (keep is not null && m_all.ContainsKey(keep.Pid) && Items.Contains(keep))
        {
            if (!ReferenceEquals(SelectedItem, keep))
            {
                m_syncing = true;
                SelectedItem = keep;
                m_syncing = false;
            }
            UpdateInstanceCount();
        }
        else if (keep is not null)
        {
            // Removing the selected item makes the ListView clear the selection while syncing (which is ignored), so
            // setting it to null here might not be a change
            if (SelectedItem is null)
                OnSelectionChanged();
            else
                SelectedItem = null;
        }
    }

    private void UpdateInstanceCount()
    {
        var name = SelectedItem?.Name;
        InstanceCount = name is null ? 0 : m_all.Values.Count(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (InstanceCount <= 1)
            AllInstances = false;
        TargetChanged?.Invoke(this, EventArgs.Empty);
    }
}
