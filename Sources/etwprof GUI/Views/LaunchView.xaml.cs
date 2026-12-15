using EtwprofGui.Model;
using EtwprofGui.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Windows.Storage.Pickers;

namespace EtwprofGui.Views;

public sealed partial class LaunchView : UserControl
{
    public LaunchView()
    {
        InitializeComponent();
    }

    public MainViewModel VM => App.ViewModel;

    private async void BrowseExe_Click(object sender, RoutedEventArgs e)
    {
        var picker = new FileOpenPicker(App.MainWindow.AppWindow.Id)
        {
            SuggestedStartLocation = PickerLocationId.ComputerFolder,
        };
        picker.FileTypeFilter.Add(".exe");
        var result = await picker.PickSingleFileAsync();
        if (result is not null)
            VM.Options.Executable = result.Path;
    }

    private void Recent_ItemClick(object sender, ItemClickEventArgs e)
    {
        if (e.ClickedItem is RecentLaunch recent)
            VM.SelectRecent(recent);
    }
}
