using System.ComponentModel;
using EtwprofGui.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;

namespace EtwprofGui.Views;

public sealed partial class AttachView : UserControl, INotifyPropertyChanged
{
    public AttachView()
    {
        InitializeComponent();
        VM.Processes.PropertyChanged += OnProcessesPropertyChanged;
        UpdateSortGlyphs();
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public MainViewModel VM => App.ViewModel;

    public bool HasSelection => VM.Processes.SelectedItem is not null;
    public bool MultipleInstances => VM.Processes.InstanceCount > 1;
    public string SelectedPidText => VM.Processes.SelectedItem is { } p ? $"PID {p.Pid}" : "";

    private void OnProcessesPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(ProcessListViewModel.SelectedItem):
                PropertyChanged?.Invoke(this, new(nameof(HasSelection)));
                PropertyChanged?.Invoke(this, new(nameof(SelectedPidText)));
                break;
            case nameof(ProcessListViewModel.InstanceCount):
                PropertyChanged?.Invoke(this, new(nameof(MultipleInstances)));
                break;
            case nameof(ProcessListViewModel.SortColumn):
            case nameof(ProcessListViewModel.SortDescending):
                UpdateSortGlyphs();
                break;
        }
    }

    private void UpdateSortGlyphs()
    {
        var glyph = VM.Processes.SortDescending ? "\uE70D" : "\uE70E";
        NameSortGlyph.Glyph = VM.Processes.SortColumn == ProcessSortColumn.Name ? glyph : "";
        PidSortGlyph.Glyph = VM.Processes.SortColumn == ProcessSortColumn.Pid ? glyph : "";
        CpuSortGlyph.Glyph = VM.Processes.SortColumn == ProcessSortColumn.Cpu ? glyph : "";
        MemorySortGlyph.Glyph = VM.Processes.SortColumn == ProcessSortColumn.Memory ? glyph : "";
        TitleSortGlyph.Glyph = VM.Processes.SortColumn == ProcessSortColumn.Title ? glyph : "";
    }

    private void SortName_Click(object sender, RoutedEventArgs e) => VM.Processes.Sort(ProcessSortColumn.Name);
    private void SortPid_Click(object sender, RoutedEventArgs e) => VM.Processes.Sort(ProcessSortColumn.Pid);
    private void SortCpu_Click(object sender, RoutedEventArgs e) => VM.Processes.Sort(ProcessSortColumn.Cpu);
    private void SortMemory_Click(object sender, RoutedEventArgs e) => VM.Processes.Sort(ProcessSortColumn.Memory);
    private void SortTitle_Click(object sender, RoutedEventArgs e) => VM.Processes.Sort(ProcessSortColumn.Title);

    private async void Refresh_Click(object sender, RoutedEventArgs e) => await VM.Processes.RefreshAsync();

    private void ProcessList_SelectionChanged(object sender, SelectionChangedEventArgs e) =>
        VM.Processes.SelectedItem = ProcessList.SelectedItem as ProcessItem;

    private async void ProcessList_DoubleTapped(object sender, DoubleTappedRoutedEventArgs e)
    {
        if ((e.OriginalSource as FrameworkElement)?.DataContext is ProcessItem item && VM.IsIdle)
        {
            VM.Processes.SelectedItem = item;
            await VM.StartAsync();
        }
    }
}
