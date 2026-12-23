using System.Diagnostics;
using System.Reflection;
using System.Text.RegularExpressions;
using EtwprofGui.Model;
using EtwprofGui.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.ApplicationModel.DataTransfer;

namespace EtwprofGui.Views;

public sealed partial class AboutView : UserControl
{
    private EtwprofInfo? m_info;

    public AboutView()
    {
        InitializeComponent();
        Loaded += OnLoaded;
        Loaded += (_, _) => LayoutAnimations.AnimateMoves(Cards);
        foreach (var expander in Cards.Children.OfType<Expander>())
            LayoutAnimations.FixFirstExpand(expander);

        SevenZipVersion.Text = FileVersion("7zr.exe");
        KtcVersion.Text = FileVersion("kerneltracecontrol.dll");
    }

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (m_info is not null)
            return;
        m_info = await EtwprofInfo.QueryAsync();
        ShowVersionInfo(m_info);
        InfoLoaded?.Invoke(this, EventArgs.Empty);
    }

    // The version info is shown asynchronously, after the page has been loaded (which changes its height)
    public event EventHandler? InfoLoaded;

    private void ShowVersionInfo(EtwprofInfo info)
    {
        VersionDetails.Children.Clear();
        VersionDetails.RowDefinitions.Clear();
        if (!info.Succeeded)
        {
            VersionDetails.Children.Add(new TextBlock { Text = info.Text, TextWrapping = TextWrapping.Wrap });
            return;
        }

        foreach (var (key, value) in info.Details)
        {
            VersionDetails.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var keyBlock = new TextBlock
            {
                Text = key,
                Foreground = (Microsoft.UI.Xaml.Media.Brush)Application.Current.Resources["TextFillColorSecondaryBrush"],
            };
            var valueBlock = new TextBlock { Text = value, IsTextSelectionEnabled = true, TextWrapping = TextWrapping.Wrap };
            if (key == "Location")
                valueBlock.FontFamily = (Microsoft.UI.Xaml.Media.FontFamily)Application.Current.Resources["MonoFontFamily"];
            Grid.SetRow(keyBlock, VersionDetails.RowDefinitions.Count - 1);
            Grid.SetRow(valueBlock, VersionDetails.RowDefinitions.Count - 1);
            Grid.SetColumn(valueBlock, 1);
            VersionDetails.Children.Add(keyBlock);
            VersionDetails.Children.Add(valueBlock);
        }

        HeroTags.Children.Clear();
        HeroTags.Children.Add(MakeTag("Version " + info.Version));
    }

    private void HeroText_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        if (Math.Abs(HeroLogo.Height - e.NewSize.Height) < 0.5)
            return;
        HeroLogo.Width = HeroLogo.Height = e.NewSize.Height;
    }

    private static string? Detail(EtwprofInfo info, string key) =>
        info.Details.FirstOrDefault(d => d.Key.Equals(key, StringComparison.OrdinalIgnoreCase)).Value;

    private static Border MakeTag(string text) => new()
    {
        Style = (Style)Application.Current.Resources["TagStyle"],
        Child = new TextBlock { Text = text, Style = (Style)Application.Current.Resources["CaptionTextBlockStyle"] },
    };

    private static string FileVersion(string fileName)
    {
        var path = Path.Combine(EtwprofInfo.BinariesDirectory, fileName);
        if (!File.Exists(path))
            return "(missing)";
        var info = FileVersionInfo.GetVersionInfo(path);
        return $"{info.FileMajorPart}.{info.FileMinorPart}.{info.FileBuildPart}.{info.FilePrivatePart}";
    }

    private void CopyVersion_Click(object sender, RoutedEventArgs e)
    {
        if (m_info is null)
            return;
        var text = m_info.Succeeded
            ? string.Join(Environment.NewLine, m_info.Details.Where(d => d.Key != "Location").Select(d => $"{d.Key}: {d.Value}"))
            : m_info.Text;
        var package = new DataPackage();
        package.SetText(text);
        Clipboard.SetContent(package);
    }

    private void OpenGitHub_Click(object sender, RoutedEventArgs e) =>
        MainViewModel.ShellOpen("https://github.com/Donpedro13/etwprof");

    private void OpenDocs_Click(object sender, RoutedEventArgs e) => OpenRepoFile("README.md");

    private void OpenPrivacyPolicy_Click(object sender, RoutedEventArgs e) => OpenRepoFile("PRIVACY.md");

    // Opens the file as of this version's release tag (or master, if the version is unknown)
    private void OpenRepoFile(string path)
    {
        // Version is e.g. "0.4.1 (x64) [DEBUG BUILD]"; release tags are "v0.4.1"
        var match = m_info is { Succeeded: true } ? LeadingVersionRegex().Match(m_info.Version) : Match.Empty;
        var gitRef = match.Success ? "v" + match.Value : "master";
        MainViewModel.ShellOpen($"https://github.com/Donpedro13/etwprof/blob/{gitRef}/{path}");
    }

    [GeneratedRegex(@"^\d+(\.\d+)*")]
    private static partial Regex LeadingVersionRegex();

    private void ReportIssue_Click(object sender, RoutedEventArgs e) =>
        MainViewModel.ShellOpen("https://github.com/Donpedro13/etwprof/issues/new");

    private void OpenBlog_Click(object sender, RoutedEventArgs e) =>
        MainViewModel.ShellOpen("https://peteronprogramming.wordpress.com/");

    private void OpenSocial_Click(object sender, RoutedEventArgs e) =>
        MainViewModel.ShellOpen("https://x.com/Donp3dro");

    private void OpenTipJar_Click(object sender, RoutedEventArgs e) =>
        MainViewModel.ShellOpen("https://buymeacoffee.com/Donpedro13");

    private void ViewLicense_Click(object sender, RoutedEventArgs e) =>
        MainViewModel.ShellOpen(Path.Combine(AppContext.BaseDirectory, "LICENSE.txt"));

    private void ViewNotices_Click(object sender, RoutedEventArgs e) =>
        MainViewModel.ShellOpen(Path.Combine(AppContext.BaseDirectory, "THIRD-PARTY-NOTICES.txt"));
}
