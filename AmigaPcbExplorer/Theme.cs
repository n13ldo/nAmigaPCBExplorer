using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;

namespace AmigaPcbExplorer;

/// Light/dark theme. The colour choices live here so the XAML (through
/// application resources) and the canvas renderer follow the same switch,
/// and the choice is persisted between runs.
public static class Theme
{
    public static bool Dark = true;

    // True once the first-run attribution popup has been seen on this PC.
    public static bool Seen;

    // Persisted option checkboxes (labels / part boxes), restored on startup.
    public static bool Labels = true;
    public static bool Boxes;

    // Canvas-side colours, read by BoardCanvas on every render.
    public static Color CanvasBg = Color.FromRgb(0x14, 0x14, 0x14);
    public static Color LabelFg = Colors.White;
    public static Color LabelShadow = Colors.Black;
    public static Color BoxFg = Color.FromArgb(0xAA, 0xFF, 0xFF, 0xFF);

    public static readonly string SettingsPath = Path.Combine(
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
                if (doc.RootElement.TryGetProperty("labels", out var labels) &&
                    (labels.ValueKind == JsonValueKind.True || labels.ValueKind == JsonValueKind.False))
                    Labels = labels.GetBoolean();
                if (doc.RootElement.TryGetProperty("boxes", out var boxes) &&
                    (boxes.ValueKind == JsonValueKind.True || boxes.ValueKind == JsonValueKind.False))
                    Boxes = boxes.GetBoolean();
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
        if (Dark)
        {
            CanvasBg = Color.FromRgb(0x14, 0x14, 0x14);
            LabelFg = Colors.White;
            LabelShadow = Colors.Black;
            BoxFg = Color.FromArgb(0xAA, 0xFF, 0xFF, 0xFF);

            SetResource("AppBg", 0x1B, 0x1B, 0x1B);
            SetResource("PanelBg", 0x25, 0x25, 0x26);
            SetResource("PanelBorder", 0x3F, 0x3F, 0x46);
            SetResource("Text", 0xE6, 0xE6, 0xE6);
            SetResource("DimText", 0x80, 0x80, 0x80);
            SetResource("TitleBg", 0x20, 0x20, 0x20);
            SetResource("TitleText", 0xE6, 0xE6, 0xE6);
            SetResource("ScrollThumb", 0x3F, 0x3F, 0x46);
            SetResource("ScrollThumbHover", 0x5A, 0x5A, 0x64);
            SetResource("BtnHover", 0x3F, 0x3F, 0x46);
        }
        else
        {
            CanvasBg = Color.FromRgb(0xEC, 0xEC, 0xEC);
            LabelFg = Color.FromRgb(0x20, 0x20, 0x20);
            LabelShadow = Color.FromArgb(0x70, 0xFF, 0xFF, 0xFF);
            BoxFg = Color.FromArgb(0xAA, 0x30, 0x30, 0x30);

            SetResource("AppBg", 0xF3, 0xF3, 0xF3);
            SetResource("PanelBg", 0xFB, 0xFB, 0xFB);
            SetResource("PanelBorder", 0xC8, 0xC8, 0xC8);
            SetResource("Text", 0x1B, 0x1B, 0x1B);
            SetResource("DimText", 0x66, 0x66, 0x66);
            SetResource("TitleBg", 0xE8, 0xE8, 0xE8);
            SetResource("TitleText", 0x1B, 0x1B, 0x1B);
            SetResource("ScrollThumb", 0xC0, 0xC0, 0xC0);
            SetResource("ScrollThumbHover", 0x9A, 0x9A, 0x9A);
            SetResource("BtnHover", 0xD8, 0xD8, 0xD8);
        }
    }

    static void SetResource(string key, byte r, byte g, byte b)
    {
        var app = Application.Current;
        if (app == null) return;
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        app.Resources[key] = brush;
    }

    public static void MarkSeen()
    {
        Seen = true;
        Save();
    }

    public static void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath));
            File.WriteAllText(SettingsPath,
                JsonSerializer.Serialize(new { dark = Dark, seen = Seen, labels = Labels, boxes = Boxes }));
        }
        catch { /* persistence is best effort */ }
    }
}