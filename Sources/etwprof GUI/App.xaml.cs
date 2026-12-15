using EtwprofGui.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.Windows.AppLifecycle;
using Windows.ApplicationModel.Activation;

namespace EtwprofGui;

public partial class App : Application
{
    public static MainViewModel ViewModel { get; private set; } = null!;
    public static MainWindow MainWindow { get; private set; } = null!;

    // The etwprof:// link this instance was opened with (as received, not yet validated), or null
    public static string? ActivationLink { get; private set; }

    public App()
    {
        InitializeComponent();
    }

    protected override void OnLaunched(Microsoft.UI.Xaml.LaunchActivatedEventArgs args)
    {
        ActivationLink = GetActivationLink();
        ViewModel = new MainViewModel(isLinkSession: ActivationLink is not null);
        MainWindow = new MainWindow();
        MainWindow.Activate();
    }

    // Works for packaged (manifest) and unpackaged (see ProtocolRegistration) protocol registrations alike
    private static string? GetActivationLink()
    {
        var activation = AppInstance.GetCurrent().GetActivatedEventArgs();
        if (activation.Kind != ExtendedActivationKind.Protocol || activation.Data is not IProtocolActivatedEventArgs protocol)
            return null;
        // The original string: a normalized URI could differ from what is validated and shown to the user. An empty
        // string still opens a (non-saving) link session, which then reports the link as invalid.
        var link = protocol.Uri?.OriginalString ?? "";
        return Model.ProtocolRegistration.IsPackaged ? link : RawUnpackagedLink(link);
    }

    // The shell substitutes the link into "----ms-protocol:%1" (see ProtocolRegistration) without escaping, so a '"' in
    // the link ends the quoted argument, and the parsed argument differs from the link. Take the link from the raw
    // command line instead, so such characters reach (and are rejected by) the link parser.
    private static string RawUnpackagedLink(string fallback)
    {
        const string Marker = "\"----ms-protocol:";
        var commandLine = Interop.NativeMethods.RawCommandLine();
        int i = commandLine.IndexOf(Marker, StringComparison.Ordinal);
        if (i < 0 || !commandLine.EndsWith('"'))
            return fallback;
        return commandLine[(i + Marker.Length)..^1];
    }
}
