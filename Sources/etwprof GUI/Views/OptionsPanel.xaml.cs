using EtwprofGui.Model;
using EtwprofGui.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Windows.Storage.Pickers;

namespace EtwprofGui.Views;

public sealed partial class OptionsPanel : UserControl
{
    public OptionsPanel()
    {
        InitializeComponent();
    }

    public MainViewModel VM => App.ViewModel;

    private async void BrowseFolder_Click(object sender, RoutedEventArgs e)
    {
        var picker = new FolderPicker(App.MainWindow.AppWindow.Id)
        {
            SuggestedStartLocation = PickerLocationId.DocumentsLibrary,
        };
        var result = await picker.PickSingleFolderAsync();
        if (result is not null)
            VM.Options.OutputDirectory = result.Path;
    }

    private async void BrowseFile_Click(object sender, RoutedEventArgs e)
    {
        var picker = new FileSavePicker(App.MainWindow.AppWindow.Id)
        {
            SuggestedStartLocation = PickerLocationId.DocumentsLibrary,
            SuggestedFileName = "trace",
            DefaultFileExtension = ".etl",
        };
        picker.FileTypeChoices.Add("ETW trace", [".etl"]);
        var result = await picker.PickSaveFileAsync();
        if (result is not null)
            VM.Options.OutputFile = result.Path;
    }

    private void MoreOptions_Click(object sender, RoutedEventArgs e) => VM.SelectedTab = AppTab.Advanced;
}
