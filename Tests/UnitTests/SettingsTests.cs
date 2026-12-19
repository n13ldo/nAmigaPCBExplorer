using System.IO;
using System.Text.Json;
using AmigaPcbExplorer;

namespace AmigaPcbExplorer.Tests;

// Tests for persisted settings (theme, labels, boxes) and data-directory
// resolution (argument, environment variable, discovered folder).
public static class SettingsTests
{
    public static void Run()
    {
        try { ThemeSettingsRoundTrip(); } catch (Exception ex) { T.Fail("theme-settings", ex); }
        try { DataDirResolution(); } catch (Exception ex) { T.Fail("data-dirs", ex); }
    }

    static void ThemeSettingsRoundTrip()
    {
        T.Section("theme + option persistence");
        Theme.Load(); // capture the real persisted values, not the field defaults
        bool oldDark = Theme.Dark, oldSeen = Theme.Seen, oldLabels = Theme.Labels, oldBoxes = Theme.Boxes;
        try
        {
            Theme.Dark = false; Theme.Seen = true; Theme.Labels = false; Theme.Boxes = true;
            Theme.Save();

            using var doc = JsonDocument.Parse(File.ReadAllText(Theme.SettingsPath));
            T.Check(!doc.RootElement.GetProperty("dark").GetBoolean(), "settings file stores dark=false");
            T.Check(doc.RootElement.GetProperty("seen").GetBoolean(), "settings file stores seen=true");
            T.Check(!doc.RootElement.GetProperty("labels").GetBoolean(), "settings file stores labels=false");
            T.Check(doc.RootElement.GetProperty("boxes").GetBoolean(), "settings file stores boxes=true");

            Theme.Dark = true; Theme.Labels = true; Theme.Boxes = false; // drift in memory
            Theme.Load();
            T.Check(!Theme.Dark, "load restores dark from disk");
            T.Check(!Theme.Labels, "load restores labels checkbox from disk");
            T.Check(Theme.Boxes, "load restores boxes checkbox from disk");
            T.Check(Theme.Seen, "load restores seen from disk");
        }
        finally
        {
            Theme.Dark = oldDark; Theme.Seen = oldSeen; Theme.Labels = oldLabels; Theme.Boxes = oldBoxes;
            Theme.Save();
        }
    }

    static void DataDirResolution()
    {
        T.Section("data directory resolution");
        var a = T.TempRoot("dirA");
        File.WriteAllText(Path.Combine(a, "index.json"), "{\"code\":\"0\",\"data\":{\"boards\":[]}}");
        T.Check(DataDirs.Resolve(a) == a, "explicit directory wins");

        var b = T.TempRoot("dirB");
        File.WriteAllText(Path.Combine(b, "index.json"), "{\"code\":\"0\",\"data\":{\"boards\":[]}}");
        var old = Environment.GetEnvironmentVariable("AMIGAPCB_DATA");
        Environment.SetEnvironmentVariable("AMIGAPCB_DATA", b);
        try
        {
            T.Check(DataDirs.Resolve(null) == b, "AMIGAPCB_DATA env is used when no argument");
            T.Check(DataDirs.Resolve(a) == a, "explicit argument still wins over env");
        }
        finally
        {
            Environment.SetEnvironmentVariable("AMIGAPCB_DATA", old);
        }

        var fallback = DataDirs.Resolve(Path.Combine(T.TempRoot("dirC"), "nope"));
        T.Check(fallback != null && Directory.Exists(fallback),
            "missing argument falls back to a discovered directory");
    }
}