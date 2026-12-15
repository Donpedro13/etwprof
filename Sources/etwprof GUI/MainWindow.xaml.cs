using System.ComponentModel;
using System.Runtime.InteropServices;
using EtwprofGui.Interop;
using EtwprofGui.Model;
using EtwprofGui.ViewModels;
using EtwprofGui.Views;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Microsoft.Win32;
using Windows.Graphics;

namespace EtwprofGui;

public sealed partial class MainWindow : Window
{
    private const int DefaultWidth = 1080;
    private const int DefaultHeight = 720;
    private const int MinWidth = 860;
    private const int MinHeight = 600;

    private bool m_closeConfirmed;
    private bool m_closed;
    private bool m_placementCleared;

    // The minimum window height in DIPs (including the frame); see UpdateMinimumHeight
    private double m_minHeight = MinHeight;
    // Kept alive for as long as the window is subclassed
    private readonly NativeMethods.SubclassProc m_minimumSize;
    private readonly NativeMethods.SubclassProc m_systemThemeChange;
    private readonly Windows.UI.ViewManagement.UISettings m_uiSettings = new();

    public MainWindow()
    {
        InitializeComponent();

        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);
        UpdateWindowIcon();
        UpdateTitleBarIcon();
        Root.ActualThemeChanged += (_, _) => UpdateTitleBarIcon();

        var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        m_minimumSize = MinimumSizeProc;
        m_systemThemeChange = SystemThemeChangeProc;
        NativeMethods.SetWindowSubclass(hwnd, s_maximizedFrameFix, 0, 0);
        NativeMethods.SetWindowSubclass(hwnd, m_minimumSize, 1, 0);
        NativeMethods.SetWindowSubclass(hwnd, m_systemThemeChange, 2, 0);
        HideUntilFirstFrame(hwnd);

        if (!RestorePlacement(hwnd))
        {
            double scale = NativeMethods.GetDpiForWindow(hwnd) / 96.0;
            AppWindow.Resize(new SizeInt32((int)(DefaultWidth * scale), (int)(DefaultHeight * scale)));
        }

        SyncTabs();
        ApplyTheme();
        VM.ThemeChanged += (_, _) => ApplyTheme();
        // After clearing the preferences, the default placement is kept, unless the window is moved or resized again
        VM.PreferencesCleared += (_, _) => m_placementCleared = true;
        AppWindow.Changed += (_, args) =>
        {
            if (args.DidPositionChange || args.DidSizeChange)
                m_placementCleared = false;
        };
        VM.PropertyChanged += OnViewModelPropertyChanged;
        VM.StartFailed += async (_, message) =>
            await ShowMessageAsync("Unable to start etwprof", message);
        AppWindow.Closing += OnClosing;
        Closed += (_, _) => m_closed = true;

        Root.Loaded += (_, _) =>
        {
            UpdateMinimumHeight();
            // The measured sizes depend on the scale (layout rounding), so measure again on another monitor
            double rasterizationScale = Root.XamlRoot.RasterizationScale;
            Root.XamlRoot.Changed += (sender, _) =>
            {
                if (sender.RasterizationScale == rasterizationScale)
                    return;
                rasterizationScale = sender.RasterizationScale;
                UpdateMinimumHeightLater();
            };
        };
        // Hidden pages aren't complete yet (e.g. their controls' templates are applied when they are first shown), so
        // they are measured again then. This is only done once per page, so that e.g. expanding an expander doesn't
        // grow the window.
        foreach (var page in new FrameworkElement[] { AdvancedPage, AboutPage })
        {
            long token = 0;
            token = page.RegisterPropertyChangedCallback(UIElement.VisibilityProperty, (_, _) =>
            {
                if (page.Visibility != Visibility.Visible)
                    return;
                page.UnregisterPropertyChangedCallback(UIElement.VisibilityProperty, token);
                UpdateMinimumHeightLater();
            });
        }
        AboutPage.InfoLoaded += (_, _) => UpdateMinimumHeightLater();
        m_uiSettings.TextScaleFactorChanged += (_, _) => UpdateMinimumHeightLater();

        if (App.ActivationLink is { } link)
        {
            RoutedEventHandler? onLoaded = null;
            onLoaded = async (_, _) =>
            {
                Root.Loaded -= onLoaded;
                await HandleLinkAsync(link);
            };
            Root.Loaded += onLoaded;
        }
    }

    // Opened by an etwprof:// link: validate it, ask the user to confirm, then start profiling
    private async Task HandleLinkAsync(string rawLink)
    {
        var request = ProfileLink.Parse(rawLink);
        if (request is null)
        {
            await ShowMessageAsync("This link can't be used", "The link is invalid. No profiling was started.", "Exit");
            CloseWindow();
            return;
        }

        var (count, _) = MainViewModel.CountProcesses(request.TargetName);
        if (count == 0)
        {
            await ShowMessageAsync($"{request.TargetName} is not running",
                                   $"The link asked to profile {request.TargetName}, but it is not running. Start it, then open the link again.",
                                   "Exit");
            CloseWindow();
            return;
        }

        VM.ApplyLink(request);
        var dialog = new LinkPromptDialog(request, VM.Options, count) { XamlRoot = Content.XamlRoot, RequestedTheme = Root.ActualTheme };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary)
        {
            CloseWindow();
            return;
        }
        await VM.StartFromLinkAsync(request, dialog.OutputFolder);
    }

    private void CloseWindow()
    {
        if (m_closed)
            return;
        HideForClose();
        Close();
    }

    public MainViewModel VM => App.ViewModel;

    // Activate shows the window before XAML has rendered anything, so it is black for a while. Keep it cloaked (it is
    // still shown, activated and on the taskbar, just not drawn) until its content and backdrop have been rendered.
    private void HideUntilFirstFrame(IntPtr hwnd)
    {
        NativeMethods.SetCloaked(hwnd, true);

        var fallback = DispatcherQueue.CreateTimer();
        EventHandler<object>? onRendering = null;
        void Uncloak()
        {
            CompositionTarget.Rendering -= onRendering;
            fallback.Stop();
            NativeMethods.SetCloaked(hwnd, false);
        }

        // The Mica backdrop is set up asynchronously, and is black until then, so wait a few frames for it. Rendering is
        // raised before the frame is committed: uncloak after the current frame's work has finished.
        const int FramesToWait = 8;
        int frames = 0;
        onRendering = (_, _) =>
        {
            if (++frames < FramesToWait)
                return;
            CompositionTarget.Rendering -= onRendering;
            DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, Uncloak);
        };
        Root.Loaded += (_, _) => CompositionTarget.Rendering += onRendering;

        // Never leave the window invisible, e.g. if no frame is rendered for some reason
        fallback.Interval = TimeSpan.FromSeconds(2);
        fallback.IsRepeating = false;
        fallback.Tick += (_, _) => Uncloak();
        fallback.Start();
    }

    // OverlappedPresenter.PreferredMinimumWidth/Height don't follow DPI changes reliably (after moving the window to a
    // monitor with a different scale, the minimum is sometimes applied with the wrong scale, resizing the window).
    // Enforce the minimum here instead, always with the window's current DPI.
    private IntPtr MinimumSizeProc(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam, UIntPtr id, UIntPtr refData)
    {
        const uint WM_GETMINMAXINFO = 0x0024;
        const int PtMinTrackSizeOffset = 24;

        var result = NativeMethods.DefSubclassProc(hwnd, msg, wParam, lParam);
        if (msg == WM_GETMINMAXINFO)
        {
            double scale = NativeMethods.GetDpiForWindow(hwnd) / 96.0;
            Marshal.WriteInt32(lParam, PtMinTrackSizeOffset, (int)Math.Ceiling(MinWidth * scale));
            Marshal.WriteInt32(lParam, PtMinTrackSizeOffset + 4, (int)Math.Ceiling(m_minHeight * scale));
        }
        return result;
    }

    // The pages scroll, but in their default state (e.g. with the expanders collapsed) they shouldn't need to at the
    // minimum window size. So the minimum height is measured from the content (at the minimum width) instead of being
    // a constant that has to be kept in sync with it. MinHeight is still the lower bound, as the process and recent
    // launch lists have no natural height.
    // After the current layout pass, so that the measurement reflects the latest changes
    private void UpdateMinimumHeightLater() =>
        DispatcherQueue.TryEnqueue(Microsoft.UI.Dispatching.DispatcherQueuePriority.Low, UpdateMinimumHeight);

    private void UpdateMinimumHeight()
    {
        var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        double scale = NativeMethods.GetDpiForWindow(hwnd) / 96.0;
        if (!NativeMethods.GetWindowRect(hwnd, out var window) || !NativeMethods.GetClientRect(hwnd, out var client))
            return;
        double frameWidth = (window.Right - window.Left - client.Right) / scale;
        double frameHeight = (window.Bottom - window.Top - client.Bottom) / scale;
        // The content doesn't fill the whole client area: the top border is drawn inside it (one pixel, which the
        // content is shifted down by)
        double border = 1 / scale;
        if (AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Restored } && Root.ActualHeight > 0)
            border = Math.Max(border, client.Bottom / scale - Root.ActualHeight);
        double clientWidth = MinWidth - frameWidth;

        // Layout rounding snaps each element to whole pixels, so the arranged sizes can differ from the measured ones
        // by a fraction of a pixel. Round the parts up and leave a pixel to spare, so that the pages don't end up a
        // fraction of a pixel too short (which shows a scroll bar).
        double Snap(double value) => Math.Ceiling(value * scale) / scale;
        double titleBar = Snap(MeasureHeight(AppTitleBar, clientWidth));
        double mainTabs = Snap(MeasureHeight(OptionsPane, OptionsColumn.Width.Value)) +
                          Snap(MeasureHeight(BottomBar, clientWidth));
        double advanced = Snap(MeasureHeight(AdvancedPage, clientWidth));
        double about = Snap(MeasureHeight(AboutPage, clientWidth));
        m_minHeight = Math.Max(MinHeight,
            titleBar + Math.Max(mainTabs, Math.Max(advanced, about)) + frameHeight + Snap(border) + 1 / scale);

        // The minimum is only enforced by the system when resizing
        int minHeight = (int)Math.Ceiling(m_minHeight * scale);
        if (AppWindow.Presenter is OverlappedPresenter { State: OverlappedPresenterState.Restored } &&
            AppWindow.Size.Height < minHeight)
        {
            AppWindow.Resize(new SizeInt32(AppWindow.Size.Width, minHeight));
        }
    }

    // The height an element needs at the given width, with unlimited height (so scrollable content is measured in
    // full). For user controls the content is measured, as the (hidden) pages themselves would be measured as empty.
    private static double MeasureHeight(FrameworkElement element, double width)
    {
        var target = element is UserControl { Content: FrameworkElement content } ? content : element;
        var border = element is Control control ? control.BorderThickness : default;
        target.Measure(new Windows.Foundation.Size(width - border.Left - border.Right, double.PositiveInfinity));
        double height = target.DesiredSize.Height + border.Top + border.Bottom;
        // Let the next layout pass measure it again with the actual constraints
        target.InvalidateMeasure();
        return Math.Max(height, element.MinHeight);
    }

    // Restores the size and position of the previous session. SetWindowPlacement moves the window onto a monitor if
    // the saved one is no longer there.
    private bool RestorePlacement(IntPtr hwnd)
    {
        if (VM.WindowPlacement is not { } saved || saved.Right <= saved.Left || saved.Bottom <= saved.Top)
            return false;

        var placement = new NativeMethods.WINDOWPLACEMENT
        {
            length = Marshal.SizeOf<NativeMethods.WINDOWPLACEMENT>(),
            showCmd = NativeMethods.SW_HIDE,
            rcNormalPosition = new() { Left = saved.Left, Top = saved.Top, Right = saved.Right, Bottom = saved.Bottom },
        };
        if (!NativeMethods.SetWindowPlacement(hwnd, ref placement))
            return false;
        if (saved.Maximized && AppWindow.Presenter is OverlappedPresenter presenter)
            presenter.Maximize();
        return true;
    }

    private void SavePlacement()
    {
        if (m_placementCleared)
            return;
        var hwnd = WinRT.Interop.WindowNative.GetWindowHandle(this);
        var placement = new NativeMethods.WINDOWPLACEMENT { length = Marshal.SizeOf<NativeMethods.WINDOWPLACEMENT>() };
        if (!NativeMethods.GetWindowPlacement(hwnd, ref placement))
            return;
        var rect = placement.rcNormalPosition;
        VM.WindowPlacement = new WindowPlacement
        {
            Left = rect.Left,
            Top = rect.Top,
            Right = rect.Right,
            Bottom = rect.Bottom,
            Maximized = placement.showCmd == NativeMethods.SW_SHOWMAXIMIZED ||
                        (placement.showCmd == NativeMethods.SW_SHOWMINIMIZED &&
                         (placement.flags & NativeMethods.WPF_RESTORETOMAXIMIZED) != 0),
        };
    }

    // WORKAROUND: microsoft/microsoft-ui-xaml#10371. With the content extended into the title bar, WinUI computes the
    // top frame of a maximized window with the primary monitor's DPI. On a monitor with a lower scale, this leaves a
    // white strip at the top. Recompute the top of the client area with the window's own DPI.
    private static readonly NativeMethods.SubclassProc s_maximizedFrameFix = (hwnd, msg, wParam, lParam, _, _) =>
    {
        const uint WM_NCCALCSIZE = 0x0083;
        const int SM_CYFRAME = 33;
        const int SM_CXPADDEDBORDER = 92;

        if (msg != WM_NCCALCSIZE || wParam == 0 || !NativeMethods.IsZoomed(hwnd))
            return NativeMethods.DefSubclassProc(hwnd, msg, wParam, lParam);

        // lParam points to NCCALCSIZE_PARAMS, whose first RECT is the proposed window rect on input and the client
        // rect on output
        int windowTop = Marshal.ReadInt32(lParam, 4);
        var result = NativeMethods.DefSubclassProc(hwnd, msg, wParam, lParam);
        uint dpi = NativeMethods.GetDpiForWindow(hwnd);
        int frame = NativeMethods.GetSystemMetricsForDpi(SM_CYFRAME, dpi) +
                    NativeMethods.GetSystemMetricsForDpi(SM_CXPADDEDBORDER, dpi);
        Marshal.WriteInt32(lParam, 4, windowTop + frame);
        return result;
    };

    public string AdminSubtitle => VM.IsElevated ? "Administrator" : "";

    // A UAC shield when etwprof will need to ask for elevation
    public string StartGlyph => VM.IsElevated ? "\uE768" : "\uEA18";

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(MainViewModel.SelectedTab):
                SyncTabs();
                break;
            case nameof(MainViewModel.IsRunning):
                if (VM.IsRunning)
                    RecordingBlink.Begin();
                else
                    RecordingBlink.Stop();
                break;
            case nameof(MainViewModel.ResultLog):
                // The error is usually at the end of the log
                DispatcherQueue.TryEnqueue(() =>
                {
                    LogScroller.UpdateLayout();
                    LogScroller.ChangeView(null, LogScroller.ScrollableHeight, null, disableAnimation: true);
                });
                break;
        }
    }

    private void SyncTabs()
    {
        Tabs.SelectedItem = VM.SelectedTab switch
        {
            AppTab.Launch => LaunchTab,
            AppTab.Advanced => AdvancedTab,
            AppTab.About => AboutTab,
            _ => AttachTab,
        };
    }

    private void Tabs_SelectionChanged(SelectorBar sender, SelectorBarSelectionChangedEventArgs args)
    {
        var item = sender.SelectedItem;
        if (item is null)
        {
            SyncTabs();
            return;
        }
        VM.SelectedTab = item == LaunchTab ? AppTab.Launch :
                         item == AdvancedTab ? AppTab.Advanced :
                         item == AboutTab ? AppTab.About : AppTab.Attach;
    }

    private void ResultInfoBar_CloseButtonClick(InfoBar sender, object args) => VM.DismissResult();

    private async void OnClosing(AppWindow sender, AppWindowClosingEventArgs args)
    {
        if (!VM.IsRunning || m_closeConfirmed)
        {
            SavePlacement();
            VM.SaveSettings();
            HideForClose();
            return;
        }

        args.Cancel = true;
        var dialog = new ContentDialog
        {
            XamlRoot = Content.XamlRoot,
            RequestedTheme = Root.ActualTheme,
            Title = "Stop profiling and close?",
            Content = "Profiling is in progress. etwprof will be stopped and the trace will be saved.",
            PrimaryButtonText = "Stop and close",
            CloseButtonText = "Cancel",
            DefaultButton = ContentDialogButton.Close,
        };
        if (await dialog.ShowAsync() != ContentDialogResult.Primary)
            return;

        SavePlacement();
        VM.StopForExit();
        m_closeConfirmed = true;
        HideForClose();
        Close();
    }

    // When closing, WinUI tears down the content (and the backdrop) while the window is still shown, and DWM's close
    // animation then fades out a black window. Hiding the window first makes the animation fade out the content instead.
    private void HideForClose() => AppWindow.Hide();

    // The logo has a dark and a light variant. The window icon is shown on the taskbar, which follows the system theme
    // (not the app theme), so it's updated when the system theme changes (see SystemThemeChangeProc).
    private void UpdateWindowIcon()
    {
        var icon = IsSystemThemeLight() ? "logoLight.ico" : "logo.ico";
        AppWindow.SetIcon(Path.Combine(AppContext.BaseDirectory, "Assets", icon));
    }

    private void UpdateTitleBarIcon()
    {
        var image = Root.ActualTheme == ElementTheme.Light ? "Square44x44LogoLight.png" : "Square44x44Logo.png";
        AppTitleBar.IconSource = new ImageIconSource { ImageSource = new BitmapImage(new Uri($"ms-appx:///Assets/{image}")) };
    }

    private static bool IsSystemThemeLight() =>
        Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize",
                          "SystemUsesLightTheme", 0) is int value && value != 0;

    private IntPtr SystemThemeChangeProc(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam, UIntPtr id, UIntPtr refData)
    {
        const uint WM_SETTINGCHANGE = 0x001A;

        if (msg == WM_SETTINGCHANGE && lParam != 0 && Marshal.PtrToStringUni(lParam) == "ImmersiveColorSet" && !m_closed)
            UpdateWindowIcon();
        return NativeMethods.DefSubclassProc(hwnd, msg, wParam, lParam);
    }

    // The caption buttons are drawn by the system, and follow the system theme unless told otherwise
    private void ApplyTheme()
    {
        Root.RequestedTheme = VM.ElementTheme;
        AppWindow.TitleBar.PreferredTheme = VM.ElementTheme switch
        {
            ElementTheme.Dark => TitleBarTheme.Dark,
            ElementTheme.Light => TitleBarTheme.Light,
            _ => TitleBarTheme.UseDefaultAppMode,
        };
    }

    public async Task ShowMessageAsync(string title, string message, string closeButtonText = "OK")
    {
        var dialog = new ContentDialog
        {
            XamlRoot = Content.XamlRoot,
            RequestedTheme = Root.ActualTheme,
            Title = title,
            Content = message,
            CloseButtonText = closeButtonText,
        };
        await dialog.ShowAsync();
    }
}
