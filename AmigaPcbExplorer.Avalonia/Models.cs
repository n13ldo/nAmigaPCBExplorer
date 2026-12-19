using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using Avalonia;
using Avalonia.Media;

namespace AmigaPcbExplorer;

// ---------------------------------------------------------------- JSON DTOs

public class ApiResponse<T>
{
    [JsonPropertyName("code")] public string Code { get; set; }
    [JsonPropertyName("message")] public string Message { get; set; }
    [JsonPropertyName("data")] public T Data { get; set; }
}

public class BoardSummary
{
    [JsonPropertyName("id")] public string Id { get; set; }
    [JsonPropertyName("name")] public string Name { get; set; }
    [JsonPropertyName("experimental")] public string Experimental { get; set; }
    [JsonPropertyName("group")] public string Group { get; set; }
    [JsonPropertyName("info")] public string Info { get; set; }
    [JsonPropertyName("has_layout")] public string HasLayout { get; set; }
    [JsonPropertyName("has_netlist")] public string HasNetlist { get; set; }
    [JsonPropertyName("has_parts")] public string HasParts { get; set; }
}

public class IndexData
{
    [JsonPropertyName("boards")] public List<BoardSummary> Boards { get; set; }
}

public class PcbInfoData
{
    [JsonPropertyName("pcb_width")]
    [JsonNumberHandling(JsonNumberHandling.AllowReadingFromString)] public double PcbWidth { get; set; }
    [JsonPropertyName("pcb_height")]
    [JsonNumberHandling(JsonNumberHandling.AllowReadingFromString)] public double PcbHeight { get; set; }
    [JsonPropertyName("pcb_top")]
    [JsonNumberHandling(JsonNumberHandling.AllowReadingFromString)] public double PcbTop { get; set; }
    [JsonPropertyName("pcb_left")]
    [JsonNumberHandling(JsonNumberHandling.AllowReadingFromString)] public double PcbLeft { get; set; }
    [JsonPropertyName("board_height")]
    [JsonNumberHandling(JsonNumberHandling.AllowReadingFromString)] public double BoardHeight { get; set; }
    [JsonPropertyName("dpi")] public int Dpi { get; set; }
    [JsonPropertyName("layers")] public List<LayerDecl> Layers { get; set; }
}

public class LayerDecl
{
    [JsonPropertyName("layer")] public string Name { get; set; }
    [JsonPropertyName("orientation")] public string Orientation { get; set; }
}

public class Pt
{
    [JsonPropertyName("x")]
    [JsonNumberHandling(JsonNumberHandling.AllowReadingFromString)] public double X { get; set; }
    [JsonPropertyName("y")]
    [JsonNumberHandling(JsonNumberHandling.AllowReadingFromString)] public double Y { get; set; }
}

public class LayerPath
{
    [JsonPropertyName("ap_w")]
    [JsonNumberHandling(JsonNumberHandling.AllowReadingFromString)] public double ApW { get; set; }
    [JsonPropertyName("ap_h")]
    [JsonNumberHandling(JsonNumberHandling.AllowReadingFromString)] public double ApH { get; set; }
    [JsonPropertyName("start")] public Pt Start { get; set; }
    [JsonPropertyName("points")] public List<Pt> Points { get; set; }
}

public class Flash
{
    [JsonPropertyName("ap_w")]
    [JsonNumberHandling(JsonNumberHandling.AllowReadingFromString)] public double ApW { get; set; }
    [JsonPropertyName("ap_h")]
    [JsonNumberHandling(JsonNumberHandling.AllowReadingFromString)] public double ApH { get; set; }
    [JsonPropertyName("ftype")] public string Ftype { get; set; }
    [JsonPropertyName("x")]
    [JsonNumberHandling(JsonNumberHandling.AllowReadingFromString)] public double X { get; set; }
    [JsonPropertyName("y")]
    [JsonNumberHandling(JsonNumberHandling.AllowReadingFromString)] public double Y { get; set; }
}

public class LayerData
{
    [JsonPropertyName("name")] public string Name { get; set; }
    [JsonPropertyName("paths")] public List<LayerPath> Paths { get; set; }
    [JsonPropertyName("flashes")] public List<Flash> Flashes { get; set; }
    [JsonPropertyName("orientation")] public string Orientation { get; set; }
    [JsonPropertyName("type")] public string Type { get; set; }
}

public class LayerWrapper
{
    [JsonPropertyName("layer")] public LayerData Layer { get; set; }
}

public class PartPinJson
{
    [JsonPropertyName("id")] public string Id { get; set; }
    [JsonPropertyName("comp")] public string Comp { get; set; }
    [JsonPropertyName("pin")] public string Pin { get; set; }
    [JsonPropertyName("node")] public string Node { get; set; }
    [JsonPropertyName("netname")] public string Netname { get; set; }
    [JsonPropertyName("x")]
    [JsonNumberHandling(JsonNumberHandling.AllowReadingFromString)] public double X { get; set; }
    [JsonPropertyName("y")]
    [JsonNumberHandling(JsonNumberHandling.AllowReadingFromString)] public double Y { get; set; }
}

public class PartJson
{
    [JsonPropertyName("comp")] public string Comp { get; set; }
    [JsonPropertyName("x")]
    [JsonNumberHandling(JsonNumberHandling.AllowReadingFromString)] public double X { get; set; }
    [JsonPropertyName("y")]
    [JsonNumberHandling(JsonNumberHandling.AllowReadingFromString)] public double Y { get; set; }
    [JsonPropertyName("rotation")] public string Rotation { get; set; }
    [JsonPropertyName("layer")] public string Layer { get; set; }
    [JsonPropertyName("status")] public string Status { get; set; }
    [JsonPropertyName("part_no")] public string PartNo { get; set; }
    [JsonPropertyName("pins")] public Dictionary<string, PartPinJson> Pins { get; set; }
}

public class PartsData
{
    [JsonPropertyName("comp")] public Dictionary<string, PartJson> Comp { get; set; }
}

// ---------------------------------------------------------------- runtime model

public class PartPin
{
    public string Ref;
    public string PinNo;
    public string Node;
    public string Netname;
    public string Id;
    public double Xm;      // world mm, y up
    public double Ym;
    public bool Through;
    public bool OffBoard;  // placed outside the board extent (a slip in the data)
    public string Side = "TOP";
}

public class Part
{
    public string Comp;
    public double Xm, Ym;
    public string Side = "TOP";
    public string PartNo;
    public string Status;
    public List<PartPin> Pins = new();
}

public class RenderedLayer
{
    public string Name;
    public Color Color;
    public bool IsMask;
    public List<(Geometry Geometry, double PenMm)> Strokes = new();
    public List<NetPath> Traces = new();
    public Geometry Fill;
}

// One copper trace: world-mm polyline plus the net it belongs to (filled by
// BoardLoader.AssignNets; null when the data does not place it on a net).
public class NetPath
{
    public List<Pt> Pts = new();
    public double PenMm;
    public int E0 = -1, E1 = -1;   // indices into Board.AllFlashes
    public string Net;
}

public class Board
{
    public string Id, Name, Info;
    public int Dpi = 200;
    public List<RenderedLayer> Layers = new();
    public List<Part> Parts = new();
    public List<PartPin> Pins = new();
    public Dictionary<string, List<PartPin>> PinsByNode = new();
    public Dictionary<(int, int), List<PartPin>> PinGrid = new();
    public Dictionary<(int, int), List<(double, double)>> HoleGrid = new();
    public double Ox, Oy;          // alignment offset, mm
    public double OnPadPercent;
    public int NetTraceCount;      // traces assigned to a net
    public List<(double X, double Y)> AllFlashes = new(); // every flash, mm y up
    public Rect WorldBox;          // mm, y up
}

// ---------------------------------------------------------------- data dirs

public static class DataDirs
{
    public static string ConfigPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "AmigaPcbExplorer", "config.json");

    static bool LooksValid(string dir) =>
        dir != null && Directory.Exists(dir) && File.Exists(Path.Combine(dir, "index.json"));

    public static string Resolve(string cliArg)
    {
        if (LooksValid(cliArg)) return cliArg;

        var env = Environment.GetEnvironmentVariable("AMIGAPCB_DATA");
        if (LooksValid(env)) return env;

        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        for (int i = 0; i < 8 && dir != null; i++, dir = dir.Parent)
        {
            var resources = Path.Combine(dir.FullName, "Resources", "amigapcb-data");
            if (LooksValid(resources)) return resources;
            var cand = Path.Combine(dir.FullName, "amigapcb-data");
            if (LooksValid(cand)) return cand;
        }

        try
        {
            if (File.Exists(ConfigPath))
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(ConfigPath));
                if (doc.RootElement.TryGetProperty("dataDir", out var v))
                {
                    var s = v.GetString();
                    if (LooksValid(s)) return s;
                }
            }
        }
        catch { /* ignore bad config */ }

        // Single-file releases carry the dataset inside the exe; unpack it once
        // into a per-user cache so the folder-based loader finds it.
        if (EmbeddedData.Available)
        {
            var embedded = EmbeddedData.ExtractTo(Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "AmigaPcbExplorer", "embedded-data"));
            if (LooksValid(embedded)) return embedded;
        }

        return null;
    }

    public static void Save(string dir)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ConfigPath));
            File.WriteAllText(ConfigPath, JsonSerializer.Serialize(new { dataDir = dir }));
        }
        catch { /* best effort */ }
    }
}

// ---------------------------------------------------------------- self test

public static class SelfTest
{
    public static void Run(string dir)
    {
        if (dir == null) throw new DirectoryNotFoundException("Board data folder not found.");
        int failures = 0;
        var boards = BoardLoader.LoadIndex(dir);
        Console.WriteLine($"boards: {boards.Count}");

        foreach (var b in boards)
        {
            try
            {
                var board = BoardLoader.Load(dir, b);
                if (board.Parts.Count == 0 || board.Pins.Count == 0 ||
                    board.Layers.Count == 0 || board.WorldBox.Width <= 0 || board.WorldBox.Height <= 0)
                    throw new Exception("Board data or geometry is empty.");
                Console.WriteLine(
                    $"{b.Id,-10} parts={board.Parts.Count,4} pins={board.Pins.Count,5} " +
                    $"align=({board.Ox,7:F2},{board.Oy,7:F2})mm onPad={board.OnPadPercent,5:F1}% " +
                    $"netTraces={board.NetTraceCount,6} flashes={board.AllFlashes.Count,6} " +
                    $"layers=[{string.Join(",", board.Layers.Select(l => l.Name))}] " +
                    $"box={board.WorldBox.Width,6:F0}x{board.WorldBox.Height,5:F0}mm");
                Console.WriteLine(
                    $"    geometry: " + string.Join("  ", board.Layers.Select(l =>
                        $"{l.Name}: strokes={l.Strokes.Count}, fills={(l.Fill as GeometryGroup)?.Children.Count ?? 0}")));
                if (b.Id == "a1200r1d1")
                    foreach (var l in board.Layers)
                        foreach (var (geo, penMm) in l.Strokes)
                            Console.WriteLine(
                                $"      {l.Name,-4} pen={penMm,7:F3}mm bounds={geo.Bounds}");
            }
            catch (Exception ex)
            {
                failures++;
                Console.WriteLine($"{b.Id,-10} FAILED: {ex.Message}");
            }
        }
        if (failures > 0) throw new Exception($"{failures} boards failed to load.");
    }
}