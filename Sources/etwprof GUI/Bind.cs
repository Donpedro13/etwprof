using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Media;
using Windows.UI;

namespace EtwprofGui;

// Helper functions for x:Bind
public static class Bind
{
    private static readonly Color[] s_badgeColors =
    [
        Color.FromArgb(255, 0, 120, 212), Color.FromArgb(255, 135, 100, 184), Color.FromArgb(255, 0, 153, 188),
        Color.FromArgb(255, 202, 80, 16), Color.FromArgb(255, 16, 124, 16), Color.FromArgb(255, 194, 57, 179),
    ];

    public static bool Not(bool value) => !value;

    public static bool And(bool a, bool b) => a && b;

    public static Visibility VisibleIf(bool value) => value ? Visibility.Visible : Visibility.Collapsed;

    public static Visibility CollapsedIf(bool value) => value ? Visibility.Collapsed : Visibility.Visible;

    public static Visibility VisibleIfAnd(bool a, bool b) => a && b ? Visibility.Visible : Visibility.Collapsed;

    public static Visibility VisibleIfNotEmpty(string? value) =>
        string.IsNullOrEmpty(value) ? Visibility.Collapsed : Visibility.Visible;

    public static Visibility VisibleIfZero(int value) => value == 0 ? Visibility.Visible : Visibility.Collapsed;

    public static Visibility VisibleIfMoreThanOne(int value) => value > 1 ? Visibility.Visible : Visibility.Collapsed;

    public static Brush BadgeBrush(int index) => new SolidColorBrush(s_badgeColors[index % s_badgeColors.Length]);

    public static string BaseName(string path)
    {
        var name = Path.GetFileName(path.Trim().Trim('"'));
        return name.Length > 0 ? name : path;
    }

    public static string Badge(string path)
    {
        var name = BaseName(path);
        return name.Length > 0 ? char.ToUpperInvariant(name[0]).ToString() : "?";
    }

    public static Brush BadgeBrushFor(string path) => BadgeBrush(BadgeColorIndex(BaseName(path)));

    // Stable across runs (unlike string.GetHashCode)
    public static int BadgeColorIndex(string name)
    {
        uint hash = 0;
        foreach (var c in name.ToUpperInvariant())
            hash = hash * 31 + c;
        return (int)(hash % (uint)s_badgeColors.Length);
    }

    public static string RelativeTime(DateTime when)
    {
        var ago = DateTime.Now - when;
        if (ago.TotalMinutes < 1)
            return "just now";
        if (ago.TotalHours < 1)
            return $"{(int)ago.TotalMinutes} min ago";
        if (ago.TotalDays < 1)
            return $"{(int)ago.TotalHours} h ago";
        if (ago.TotalDays < 2)
            return "yesterday";
        return when.ToShortDateString();
    }

    public static string InstancesText(int count) => $"All {count} instances";

    public static string AttachOnlyHint(bool attachMode) => attachMode ? "" : "(attach only)";

    public static Visibility VisibleIfDebug(Model.LogLevel level) =>
        level == Model.LogLevel.Debug ? Visibility.Visible : Visibility.Collapsed;

    public static string ProviderCountText(int count) => count == 0 ? "None" : $"{count} enabled";
}
