using System.ComponentModel;
using EtwprofGui.Model;
using EtwprofGui.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.ApplicationModel.DataTransfer;

namespace EtwprofGui.Views;

public sealed partial class AdvancedView : UserControl, INotifyPropertyChanged
{
    public AdvancedView()
    {
        m_rootPointerPressedHandler = Root_PointerPressed;
        InitializeComponent();
        VM.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MainViewModel.CommandTokens))
                RenderCommandLine();
        };
        VM.Options.Providers.CollectionChanged += (_, _) => PropertyChanged?.Invoke(this, new(nameof(NoProviders)));
        ActualThemeChanged += (_, _) => RenderCommandLine();
        RenderCommandLine();
        _ = ProviderCatalog.GetAsync();     // warm up in the background, so suggestions are ready when needed
        Loaded += (_, _) => LayoutAnimations.AnimateMoves(OptionsPanel, RootPanel);
        LayoutAnimations.FixFirstExpand(ProvidersExpander);
        if (!IsPackaged)
            Loaded += (_, _) => SyncLinkToggle();
        Loaded += (_, _) => HookRootPointerPressed();
        Unloaded += (_, _) => UnhookRootPointerPressed();
    }

    // The suggestion list only closes when the box loses focus, which doesn't happen when clicking on an empty area.
    // Listen on the whole window, as such clicks can land outside this view, too.
    private UIElement? m_pointerRoot;
    private readonly PointerEventHandler m_rootPointerPressedHandler;

    private void HookRootPointerPressed()
    {
        UnhookRootPointerPressed();
        m_pointerRoot = XamlRoot?.Content;
        m_pointerRoot?.AddHandler(PointerPressedEvent, m_rootPointerPressedHandler, true);
    }

    private void UnhookRootPointerPressed()
    {
        m_pointerRoot?.RemoveHandler(PointerPressedEvent, m_rootPointerPressedHandler);
        m_pointerRoot = null;
    }

    // Clicks inside the open list don't get here, as popups are not part of the window content's tree
    private void Root_PointerPressed(object sender, PointerRoutedEventArgs e)
    {
        if (XamlRoot == null)
            return;
        for (var d = FocusManager.GetFocusedElement(XamlRoot) as DependencyObject; d != null; d = VisualTreeHelper.GetParent(d))
        {
            if (d is AutoSuggestBox { IsSuggestionListOpen: true } box)
            {
                if (!IsWithin(e.OriginalSource as DependencyObject, box))
                    box.IsSuggestionListOpen = false;
                return;
            }
        }
    }

    private static bool IsWithin(DependencyObject? d, DependencyObject ancestor)
    {
        for (; d != null; d = VisualTreeHelper.GetParent(d))
        {
            if (d == ancestor)
                return true;
        }
        return false;
    }

    public bool IsPackaged => ProtocolRegistration.IsPackaged;

    private bool m_syncingLinkToggle;

    // Reflects the current registration (it can be changed by other instances or builds, too)
    private void SyncLinkToggle()
    {
        var state = ProtocolRegistration.State;
        m_syncingLinkToggle = true;
        LinkToggle.IsOn = state == ProtocolRegistrationState.Registered;
        m_syncingLinkToggle = false;
        LinkHint.Text = state == ProtocolRegistrationState.RegisteredElsewhere
            ? "Currently registered for a different location"
            : "";
    }

    private void LinkToggle_Toggled(object sender, RoutedEventArgs e)
    {
        if (m_syncingLinkToggle)
            return;
        try
        {
            if (LinkToggle.IsOn)
                ProtocolRegistration.Register();
            else
                ProtocolRegistration.Unregister();
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException or System.Security.SecurityException)
        {
            _ = App.MainWindow.ShowMessageAsync("Unable to change the link registration", ex.Message);
        }
        SyncLinkToggle();
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    public MainViewModel VM => App.ViewModel;

    public bool NoProviders => VM.Options.Providers.Count == 0;

    private void RenderCommandLine()
    {
        var paragraph = new Paragraph();
        foreach (var token in VM.CommandTokens)
        {
            var run = new Run { Text = token.Text };
            switch (token.Kind)
            {
                case TokenKind.Exe:
                    run.Foreground = Brush("CmdExeBrush");
                    run.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
                    break;
                case TokenKind.Key:
                    run.Foreground = Brush("CmdKeyBrush");
                    break;
                case TokenKind.Value:
                    run.Foreground = Brush("CmdValueBrush");
                    break;
                case TokenKind.Placeholder:
                    run.Foreground = Brush("CmdDimBrush");
                    run.FontStyle = Windows.UI.Text.FontStyle.Italic;
                    break;
                case TokenKind.Separator:
                    run.Foreground = Brush("CmdDimBrush");
                    break;
            }
            paragraph.Inlines.Add(run);
        }
        CommandLineBlock.Blocks.Clear();
        CommandLineBlock.Blocks.Add(paragraph);
    }

    // Theme resources have to be looked up for the current theme of this element
    private Brush Brush(string key)
    {
        var theme = ActualTheme == ElementTheme.Dark ? "Dark" : "Light";
        if (Application.Current.Resources.ThemeDictionaries.TryGetValue(theme, out var dict) &&
            dict is ResourceDictionary rd && rd.TryGetValue(key, out var brush))
        {
            return (Brush)brush;
        }
        return (Brush)Application.Current.Resources[key];
    }

    private void CopyCommandLine_Click(object sender, RoutedEventArgs e)
    {
        var package = new DataPackage();
        package.SetText(VM.CommandLineText);
        Clipboard.SetContent(package);
    }

    private async void ClearPreferences_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new ContentDialog
        {
            XamlRoot = XamlRoot,
            // Dialogs are not in this element's tree, so they don't inherit its theme
            RequestedTheme = ActualTheme,
            Title = "Are you sure?",
            Content = "This will reset all preferences, tracing options, and delete recent sessions.",
            PrimaryButtonText = Interop.NativeMethods.YesText,
            CloseButtonText = Interop.NativeMethods.NoText,
            DefaultButton = ContentDialogButton.Primary,
        };
        if (await dialog.ShowAsync() == ContentDialogResult.Primary)
            VM.ClearPreferences();
    }

    private void RemoveProvider_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is ProviderEntry entry)
            VM.RemoveProviderCommand.Execute(entry);
    }

    // Provider name suggestions ---------------------------------------------------------------------------------------

    private void ProviderBox_Loaded(object sender, RoutedEventArgs e) => ComboBox_Loaded(sender, e);

    private void ProviderBox_TextChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
    {
        if (args.Reason == AutoSuggestionBoxTextChangeReason.UserInput)
            ShowSuggestions(sender, sender.Text);
    }

    // The query icon is a dropdown chevron that toggles the full list. Enter and clicking a suggestion raise the same
    // event; they just close the list.
    private bool m_enterDown;

    private void ProviderBox_PreviewKeyDown(object sender, KeyRoutedEventArgs e) => m_enterDown = e.Key == Windows.System.VirtualKey.Enter;

    private void ProviderBox_PreviewKeyUp(object sender, KeyRoutedEventArgs e) => m_enterDown = false;

    private void ProviderBox_QuerySubmitted(AutoSuggestBox sender, AutoSuggestBoxQuerySubmittedEventArgs args)
    {
        if (m_enterDown || args.ChosenSuggestion != null || sender.IsSuggestionListOpen)
        {
            sender.IsSuggestionListOpen = false;
        }
        else
        {
            // The chevron is raised before the box gets focus; the box closes the list when focus arrives afterwards
            sender.Focus(FocusState.Pointer);
            ShowSuggestions(sender, "");
        }
    }

    private async void ShowSuggestions(AutoSuggestBox box, string text)
    {
        var catalog = ProviderCatalog.GetAsync();
        if (!catalog.IsCompleted)
        {
            await catalog;
            // The user may have moved on while the providers were being enumerated
            if (box.XamlRoot == null || !HasFocusWithin(box))
                return;
            text = box.Text;
        }
        var matches = ProviderCatalog.Filter(catalog.Result, text);
        box.ItemsSource = matches;
        box.IsSuggestionListOpen = matches.Count > 0;
    }

    // Keyboard focus is on the TextBox inside the AutoSuggestBox, not on the box itself
    private static bool HasFocusWithin(UIElement element) =>
        IsWithin(FocusManager.GetFocusedElement(element.XamlRoot) as DependencyObject, element);

    // WORKAROUND: a windowed dropdown keeps the DPI scale of the monitor it was first opened on, so it is blurry after
    // moving the window to a monitor with a different scale. Rendering it inside the window avoids that.
    private void ComboBox_Loaded(object sender, RoutedEventArgs e)
    {
        if (FindDescendant<Popup>((DependencyObject)sender) is { } popup)
            popup.ShouldConstrainToRootBounds = true;
    }

    private static T? FindDescendant<T>(DependencyObject parent) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if ((child as T ?? FindDescendant<T>(child)) is { } found)
                return found;
        }
        return null;
    }
}
