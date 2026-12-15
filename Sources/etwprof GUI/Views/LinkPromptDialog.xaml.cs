using EtwprofGui.Model;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.Windows.Storage.Pickers;

namespace EtwprofGui.Views;

// Asks the user to confirm profiling requested by an etwprof:// link.
public sealed partial class LinkPromptDialog : ContentDialog
{
    public LinkPromptDialog(LinkRequest link, ProfileOptions options, int instanceCount)
    {
        InitializeComponent();

        Title = $"Profile {link.TargetName}?";
        IntroText.Text = $"A link asked etwprof GUI to profile {link.TargetName}. " + (instanceCount == 1
            ? "1 instance is running."
            : $"{instanceCount} instances are running; all of them will be profiled.");
        OutputFolderBox.Text = options.OutputDirectory;
        IsPrimaryButtonEnabled = OutputFolder.Length > 0;
    }

    public string OutputFolder => OutputFolderBox.Text.Trim();

    private void OutputFolderBox_TextChanged(object sender, TextChangedEventArgs e) =>
        IsPrimaryButtonEnabled = OutputFolder.Length > 0;

    private async void BrowseFolder_Click(object sender, RoutedEventArgs e)
    {
        var picker = new FolderPicker(App.MainWindow.AppWindow.Id)
        {
            SuggestedStartLocation = PickerLocationId.DocumentsLibrary,
        };
        var result = await picker.PickSingleFolderAsync();
        if (result is not null)
            OutputFolderBox.Text = result.Path;
    }
}
