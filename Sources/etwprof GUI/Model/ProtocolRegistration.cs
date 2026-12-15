using EtwprofGui.Interop;
using Microsoft.Win32;

namespace EtwprofGui.Model;

public enum ProtocolRegistrationState { NotRegistered, Registered, RegisteredElsewhere }

// Registration of etwprof:// links for unpackaged builds (per user, no elevation needed). Packaged builds declare the
// protocol in their manifest instead.
//
// ActivationRegistrationManager.RegisterForProtocolActivation is deliberately not used: (as of Windows App SDK 2.7) it
// writes the command without quoting the executable's path. As the GUI lives in "etwprof GUI", next to etwprof.exe,
// the shell then started ...\etwprof.exe (the CLI!) with the link as its arguments. So the standard URL protocol keys
// are written here, with a quoted path. AppInstance.GetActivatedEventArgs recognizes the "----ms-protocol:" argument.
//
// NOTE: The registration points to the absolute path of the executable, so it goes stale if the folder is moved. This
// is only detected (RegisteredElsewhere), not repaired automatically.
public static class ProtocolRegistration
{
    private const string KeyPath = @"Software\Classes\" + ProfileLink.Scheme;

    public static bool IsPackaged { get; } = NativeMethods.IsPackaged();

    private static string ExePath => Environment.ProcessPath!;

    private static string Command => $"\"{ExePath}\" \"----ms-protocol:%1\"";

    public static ProtocolRegistrationState State
    {
        get
        {
            using var key = Registry.CurrentUser.OpenSubKey(KeyPath + @"\shell\open\command");
            if (key?.GetValue(null) is not string command || command.Length == 0)
                return ProtocolRegistrationState.NotRegistered;
            return command.Equals(Command, StringComparison.OrdinalIgnoreCase)
                ? ProtocolRegistrationState.Registered
                : ProtocolRegistrationState.RegisteredElsewhere;
        }
    }

    public static void Register()
    {
        // Replace any previous registration (e.g. of a moved folder) completely
        Registry.CurrentUser.DeleteSubKeyTree(KeyPath, throwOnMissingSubKey: false);
        using var key = Registry.CurrentUser.CreateSubKey(KeyPath);
        key.SetValue(null, "URL:etwprof GUI link");
        key.SetValue("URL Protocol", "");
        using (var icon = key.CreateSubKey("DefaultIcon"))
            icon.SetValue(null, $"\"{ExePath}\",0");
        using (var command = key.CreateSubKey(@"shell\open\command"))
            command.SetValue(null, Command);
    }

    // Only removes the registration if it belongs to this executable
    public static void Unregister()
    {
        if (State == ProtocolRegistrationState.Registered)
            Registry.CurrentUser.DeleteSubKeyTree(KeyPath, throwOnMissingSubKey: false);
    }
}
