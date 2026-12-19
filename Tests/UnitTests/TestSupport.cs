using System.IO;
using System.Reflection;
using System.Windows;
using AmigaPcbExplorer;

namespace AmigaPcbExplorer.Tests;

// Shared harness and synthetic-board builder. No test framework, no packages:
// plain asserts so the offline, zero-dependency rule still holds.
public static class T
{
    public static int Passed, Failed;
    public static readonly List<string> Failures = new();

    public static void Check(bool ok, string name)
    {
        if (ok) { Passed++; Console.WriteLine($"  pass  {name}"); }
        else { Failed++; Failures.Add(name); Console.WriteLine($"  FAIL  {name}"); }
    }

    public static void Near(double a, double b, double tol, string name) =>
        Check(Math.Abs(a - b) <= tol, $"{name} (got {a:F4}, want {b:F4} ± {tol})");

    public static void Section(string title) => Console.WriteLine($"\n{title}");

    public static void Fail(string name, Exception ex)
    {
        Failed++;
        Failures.Add(name + " (exception)");
        Console.WriteLine($"  FAIL  {name}: {ex.Message}");
    }

    // dpi 200 -> 1 px = 0.127 mm; layer px y-down, world mm y-up.
    public const double MM_PER_PX = 25.4 / 200.0;

    public static string Px(double mm) => ((long)Math.Round(mm / MM_PER_PX)).ToString();
    public static string Py(double mmUp) => ((long)Math.Round(-mmUp / MM_PER_PX)).ToString();

    // Writes a complete synthetic board dataset under <root>/boards/<id>.
    public static string WriteBoard(string root, string id, string layerDeclJson,
        string compJson, Dictionary<string, string> layerJson)
    {
        var dir = Path.Combine(root, "boards", id);
        Directory.CreateDirectory(Path.Combine(dir, "layers"));
        File.WriteAllText(Path.Combine(root, "index.json"),
            "{\"code\":\"0\",\"message\":\"\",\"data\":{\"boards\":[{\"id\":\"" + id +
            "\",\"name\":\"" + id + "\",\"info\":\"synthetic\"}]}}");
        File.WriteAllText(Path.Combine(dir, "pcb-info.json"),
            "{\"code\":\"0\",\"message\":\"\",\"data\":{\"pcb_width\":\"2000\",\"pcb_height\":\"2000\"," +
            "\"pcb_top\":\"0\",\"pcb_left\":\"0\",\"board_height\":\"10\",\"dpi\":200," +
            "\"layers\":" + layerDeclJson + "}}");
        File.WriteAllText(Path.Combine(dir, "parts.json"),
            "{\"code\":\"0\",\"message\":\"\",\"data\":{\"comp\":" + compJson + "}}");
        foreach (var (name, json) in layerJson)
            File.WriteAllText(Path.Combine(dir, "layers", name + ".json"), json);
        return root;
    }

    public static Board Load(string root, string id) =>
        BoardLoader.Load(root, new BoardSummary { Id = id, Name = id, Info = "synthetic" });

    public static string Layer(string name, string paths, string flashes) =>
        "{\"code\":\"0\",\"message\":\"\",\"data\":{\"layer\":{\"name\":\"" + name +
        "\",\"paths\":[" + paths + "],\"flashes\":[" + flashes + "]}}}";

    public static string Flash(double xmm, double ymm, double ap = 20) =>
        "{\"ap_w\":\"" + ap + "\",\"ap_h\":\"" + ap + "\",\"ftype\":\"P\",\"x\":\"" + Px(xmm) + "\",\"y\":\"" + Py(ymm) + "\"}";

    public static string Trace(double x0, double y0, double x1, double y1, double ap = 8) =>
        "{\"ap_w\":\"" + ap + "\",\"ap_h\":\"0\",\"start\":{\"x\":\"" + Px(x0) + "\",\"y\":\"" + Py(y0) +
        "\"},\"points\":[{\"x\":\"" + Px(x1) + "\",\"y\":\"" + Py(y1) + "\"}]}";

    public static string Pin(string node, string netname, double xmm, double ymm) =>
        "{\"pin\":\"1\",\"node\":\"" + node + "\",\"netname\":\"" + netname +
        "\",\"x\":\"" + (xmm / 25.4).ToString(System.Globalization.CultureInfo.InvariantCulture) +
        "\",\"y\":\"" + (ymm / 25.4).ToString(System.Globalization.CultureInfo.InvariantCulture) + "\"}";

    public static string TopDecl => "[{\"layer\":\"TOP\",\"orientation\":\"0\"}," +
        "{\"layer\":\"BOT\",\"orientation\":\"180\"},{\"layer\":\"DRL\",\"orientation\":\"0\"}]";

    public static string TempRoot(string tag)
    {
        var dir = Path.Combine(Path.GetTempPath(), "napcb-tests-" + tag + "-" +
            Guid.NewGuid().ToString("N").Substring(0, 8));
        Directory.CreateDirectory(dir);
        return dir;
    }

    public static void SetCanvas(BoardCanvas canvas, string field, double value)
    {
        typeof(BoardCanvas).GetField(field, BindingFlags.NonPublic | BindingFlags.Instance)
            .SetValue(canvas, value);
    }
}