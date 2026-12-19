using System.IO;
using System.Text.Json;
using Avalonia;
using Avalonia.Media;

namespace AmigaPcbExplorer;

/// Light/dark theme. The colour choices live here so the XAML (through
/// application resources) and the canvas renderer follow the same switch,
/// and the choice is persisted between runs.
public static class Theme
{
    public static bool Dark = true;

    // True once the first-run attribution popup has been seen on this PC.
    public static bool Seen;

    // Canvas-side colours, read by BoardCanvas on every render.
    public static Color CanvasBg = Color.FromRgb(0x14, 0x14, 0x14);
    public static Color LabelFg = Colors.White;
    public static Color LabelShadow = Colors.Black;
    public static Color BoxFg = Color.FromArgb(0xAA, 0xFF, 0xFF, 0xFF);

    static readonly string SettingsPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "AmigaPcbExplorer", "settings.json");

    public static void Load()
    {
        try
        {
            if (File.Exists(SettingsPath))
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(SettingsPath));
                if (doc.RootElement.TryGetProperty("dark", out var el) &&
                    (el.ValueKind == JsonValueKind.True || el.ValueKind == JsonValueKind.False))
                    Dark = el.GetBoolean();
                if (doc.RootElement.TryGetProperty("seen", out var seen) &&
                    (seen.ValueKind == JsonValueKind.True || seen.ValueKind == JsonValueKind.False))
                    Seen = seen.GetBoolean();
            }
        }
        catch { /* missing or corrupt settings: keep the default */ }
        Apply();
    }

    public static void Toggle()
    {
        Dark = !Dark;
        Apply();
        Save();
    }

    public static void Apply()
    {
        CanvasBg = Dark ? Color.FromRgb(20, 20, 20) : Color.FromRgb(236, 236, 236);
        LabelFg = Dark ? Colors.White : Colors.Black;
        LabelShadow = Dark ? Colors.Black : Colors.White;
        BoxFg = Dark ? Colors.White : Colors.Black;
        if (Application.Current != null)
            Application.Current.RequestedThemeVariant = Dark
                ? Avalonia.Styling.ThemeVariant.Dark : Avalonia.Styling.ThemeVariant.Light;
    }

    public static void MarkSeen()
    {
        Seen = true;
        Save();
    }

    static void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath));
            File.WriteAllText(SettingsPath, JsonSerializer.Serialize(new { dark = Dark, seen = Seen }));
        }
        catch { /* persistence is best effort */ }
    }
}