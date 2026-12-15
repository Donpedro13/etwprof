using System.Runtime.InteropServices;
using System.Text;

namespace EtwprofGui.Interop;

internal static class NativeMethods
{
    public const int ERROR_CANCELLED = 1223;

    // Top-level windows ---------------------------------------------------------------------------------------------

    [DllImport("user32.dll")]
    public static extern uint GetDpiForWindow(IntPtr hwnd);

    [DllImport("user32.dll")]
    public static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);

    [DllImport("user32.dll")]
    public static extern bool GetClientRect(IntPtr hwnd, out RECT rect);

    // Window placement persistence (see MainWindow) -------------------------------------------------------------------

    public const int SW_HIDE = 0;
    public const int SW_SHOWMINIMIZED = 2;
    public const int SW_SHOWMAXIMIZED = 3;
    public const int WPF_RESTORETOMAXIMIZED = 2;

    [StructLayout(LayoutKind.Sequential)]
    public struct RECT
    {
        public int Left, Top, Right, Bottom;
    }

    [StructLayout(LayoutKind.Sequential)]
    public struct WINDOWPLACEMENT
    {
        public int length;
        public int flags;
        public int showCmd;
        public int ptMinX, ptMinY;
        public int ptMaxX, ptMaxY;
        public RECT rcNormalPosition;
    }

    [DllImport("user32.dll")]
    public static extern bool GetWindowPlacement(IntPtr hwnd, ref WINDOWPLACEMENT placement);

    [DllImport("user32.dll")]
    public static extern bool SetWindowPlacement(IntPtr hwnd, ref WINDOWPLACEMENT placement);

    // Maximized window frame workaround (see MainWindow) --------------------------------------------------------------

    public delegate IntPtr SubclassProc(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam, UIntPtr id, UIntPtr refData);

    [DllImport("comctl32.dll")]
    public static extern bool SetWindowSubclass(IntPtr hwnd, SubclassProc proc, UIntPtr id, UIntPtr refData);

    [DllImport("comctl32.dll")]
    public static extern IntPtr DefSubclassProc(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    public static extern bool IsZoomed(IntPtr hwnd);

    [DllImport("user32.dll")]
    public static extern int GetSystemMetricsForDpi(int index, uint dpi);

    // Startup cloaking (see MainWindow) --------------------------------------------------------------------------------

    private const int DWMWA_CLOAK = 13;

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    public static void SetCloaked(IntPtr hwnd, bool cloaked)
    {
        int value = cloaked ? 1 : 0;
        DwmSetWindowAttribute(hwnd, DWMWA_CLOAK, ref value, sizeof(int));
    }

    // ETW provider enumeration (see ProviderCatalog) -------------------------------------------------------------------

    [DllImport("tdh.dll")]
    public static extern int TdhEnumerateProviders(IntPtr buffer, ref uint bufferSize);

    // Command line splitting (see CommandLine.VerifyLinkArguments) -----------------------------------------------------

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CommandLineToArgvW(string commandLine, out int argc);

    [DllImport("kernel32.dll")]
    private static extern IntPtr LocalFree(IntPtr mem);

    // Splits a command line like the C runtime of etwprof.exe does (the first token is the program name)
    public static string[] SplitCommandLine(string commandLine)
    {
        var argv = CommandLineToArgvW(commandLine, out int argc);
        if (argv == IntPtr.Zero)
            throw new System.ComponentModel.Win32Exception();
        try
        {
            var result = new string[argc];
            for (int i = 0; i < argc; i++)
                result[i] = Marshal.PtrToStringUni(Marshal.ReadIntPtr(argv, i * IntPtr.Size))!;
            return result;
        }
        finally
        {
            LocalFree(argv);
        }
    }

    [DllImport("kernel32.dll", EntryPoint = "GetCommandLineW", CharSet = CharSet.Unicode)]
    private static extern IntPtr GetCommandLineNative();

    // Environment.CommandLine is re-joined from the parsed arguments in .NET; this is the string the process got
    public static string RawCommandLine() => Marshal.PtrToStringUni(GetCommandLineNative()) ?? "";

    // File associations ------------------------------------------------------------------------------------------------

    private const uint ASSOCF_INIT_IGNOREUNKNOWN = 0x400;
    private const int ASSOCSTR_FRIENDLYAPPNAME = 4;

    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)]
    private static extern int AssocQueryStringW(uint flags, int str, string assoc, string? extra, StringBuilder? output,
                                                ref uint length);

    // The friendly app name is queried, as packaged (e.g. Store) apps have no command
    public static bool HasFileAssociation(string extension)
    {
        uint length = 0;
        return AssocQueryStringW(ASSOCF_INIT_IGNOREUNKNOWN, ASSOCSTR_FRIENDLYAPPNAME, extension, null, null, ref length) >= 0;
    }

    // System message box button labels -------------------------------------------------------------------------------

    private const uint IDYES = 6;
    private const uint IDNO = 7;

    // Exported by user32 since Windows XP; takes a button ID minus one, returns a string owned by user32
    [DllImport("user32.dll")]
    private static extern IntPtr MB_GetString(uint id);

    public static string YesText => MessageBoxButtonText(IDYES, "Yes");
    public static string NoText => MessageBoxButtonText(IDNO, "No");

    // The labels contain an access key, as "&Yes", or as "はい(&Y)" in some languages
    private static string MessageBoxButtonText(uint id, string fallback)
    {
        try
        {
            var text = Marshal.PtrToStringUni(MB_GetString(id - 1));
            if (string.IsNullOrWhiteSpace(text))
                return fallback;
            text = System.Text.RegularExpressions.Regex.Replace(text, @"\s*\(&.\)$", "");
            return text.Replace("&&", "\0").Replace("&", "").Replace("\0", "&");
        }
        catch (Exception e) when (e is EntryPointNotFoundException or DllNotFoundException)
        {
            return fallback;
        }
    }

    // Packaging --------------------------------------------------------------------------------------------------------

    private const int APPMODEL_ERROR_NO_PACKAGE = 15700;

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetCurrentPackageFullName(ref uint length, StringBuilder? fullName);

    public static bool IsPackaged()
    {
        uint length = 0;
        return GetCurrentPackageFullName(ref length, null) != APPMODEL_ERROR_NO_PACKAGE;
    }

    private delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern bool IsWindowVisible(IntPtr hwnd);

    [DllImport("user32.dll")]
    private static extern IntPtr GetWindow(IntPtr hwnd, uint cmd);

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint processId);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetWindowTextW(IntPtr hwnd, StringBuilder text, int maxCount);

    // Maps process IDs to the title of their first visible, unowned, titled top-level window
    public static Dictionary<int, string> GetMainWindowTitles()
    {
        const uint GW_OWNER = 4;
        var titles = new Dictionary<int, string>();
        var sb = new StringBuilder(256);
        EnumWindows((hwnd, _) =>
        {
            if (!IsWindowVisible(hwnd) || GetWindow(hwnd, GW_OWNER) != IntPtr.Zero)
                return true;
            GetWindowThreadProcessId(hwnd, out var pid);
            if (titles.ContainsKey((int)pid))
                return true;
            sb.Clear();
            if (GetWindowTextW(hwnd, sb, sb.Capacity) > 0)
                titles[(int)pid] = sb.ToString();
            return true;
        }, IntPtr.Zero);
        return titles;
    }
}
