using System.Text.Json;
using System.Text.Json.Serialization;

namespace EtwprofGui.Model;

public sealed class Settings
{
    public ProfileOptions Options { get; set; } = new();
    public List<RecentLaunch> RecentLaunches { get; set; } = [];
    public WindowPlacement? Window { get; set; }
    public AppTheme Theme { get; set; } = AppTheme.System;
}

public enum AppTheme { System, Dark, Light }

// The main window's restored (non-maximized) bounds, in physical pixels, workspace coordinates (as WINDOWPLACEMENT)
public sealed class WindowPlacement
{
    public int Left { get; set; }
    public int Top { get; set; }
    public int Right { get; set; }
    public int Bottom { get; set; }
    public bool Maximized { get; set; }
}

// Loads/saves settings as JSON under %LOCALAPPDATA%\etwprof GUI (redirected into the package's data folder for
// packaged builds)
public static class SettingsStore
{
    private static readonly string s_path = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "etwprof GUI", "settings.json");

    private static readonly JsonSerializerOptions s_jsonOptions = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
    };

    public static Settings Load()
    {
        try
        {
            if (File.Exists(s_path))
                return JsonSerializer.Deserialize<Settings>(File.ReadAllText(s_path), s_jsonOptions) ?? new();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            // Corrupt or inaccessible settings: start with defaults
        }
        return new();
    }

    public static void Save(Settings settings)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(s_path)!);
            File.WriteAllText(s_path, JsonSerializer.Serialize(settings, s_jsonOptions));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Not being able to persist settings is not worth bothering the user with
        }
    }
}
