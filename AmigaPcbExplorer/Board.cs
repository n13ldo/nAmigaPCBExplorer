using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows;
using System.Windows.Media;

namespace AmigaPcbExplorer;

public static class BoardLoader
{
    static readonly JsonSerializerOptions Opts = new()
    {
        NumberHandling = JsonNumberHandling.AllowReadingFromString
    };

    // Filesystem data dir when one was resolved; null means read the data
    // embedded in the exe instead.
    static string _root;

    static void SetRoot(string dataDir) => _root = dataDir;

    static bool Exists(string rel)
    {
        if (_root != null && File.Exists(Path.Combine(_root, rel))) return true;
        return EmbeddedData.Has(rel);
    }

    static Stream Open(string rel)
    {
        if (_root != null)
        {
            var p = Path.Combine(_root, rel);
            if (File.Exists(p)) return File.OpenRead(p);
        }
        return EmbeddedData.Open(rel);
    }

    static T Read<T>(string rel)
    {
        using var fs = Open(rel);
        return JsonSerializer.Deserialize<T>(fs, Opts);
    }

    public static List<BoardSummary> LoadIndex(string dataDir)
    {
        SetRoot(dataDir);
        var resp = Read<ApiResponse<IndexData>>("index.json");
        if (resp?.Data?.Boards == null)
            throw new IOException("index.json has no boards");
        return resp.Data.Boards;
    }

    static Color LayerColor(string name) => (name ?? "").ToUpperInvariant() switch
    {
        "TOP" => Color.FromRgb(0xC8, 0x71, 0x37),   // copper
        "BOT" => Color.FromRgb(0x4A, 0x86, 0xB8),
        "IN1" => Color.FromRgb(0xE0, 0x7B, 0x39),
        "IN2" => Color.FromRgb(0x9C, 0x5A, 0x28),
        "VCC" => Color.FromRgb(0xD4, 0xAF, 0x37),
        "GND" => Color.FromRgb(0x8A, 0x9A, 0xA8),
        "SST" => Color.FromRgb(0xF2, 0xF2, 0xEC),   // silkscreen
        "SSB" => Color.FromRgb(0xF2, 0xF2, 0xEC),
        "SMT" => Color.FromRgb(0x2E, 0x7D, 0x32),   // solder mask
        "SMB" => Color.FromRgb(0x2E, 0x7D, 0x32),
        "DRL" => Color.FromRgb(0x30, 0x30, 0x30),   // drill
        _ => Colors.Gray
    };

    static bool IsMaskLike(string name) => (name ?? "").ToUpperInvariant() is "SMT" or "SMB" or "VCC" or "GND";

    // Draw order, bottom to top (planes first, then copper, mask, silk; drills last).
    static int DrawOrder(string name) => (name ?? "").ToUpperInvariant() switch
    {
        "GND" => 0,
        "VCC" => 1,
        "IN1" => 2,
        "IN2" => 3,
        "BOT" => 4,
        "SMB" => 5,
        "TOP" => 6,
        "SMT" => 7,
        "SST" => 8,
        "SSB" => 9,
        "DRL" => 10,
        _ => 11
    };

    public static Board Load(string dataDir, BoardSummary s)
    {
        SetRoot(dataDir);
        var dir = "boards/" + s.Id;
        var info = Read<ApiResponse<PcbInfoData>>(dir + "/pcb-info.json")?.Data
                   ?? throw new IOException("pcb-info.json missing or invalid");
        var partsResp = Read<ApiResponse<PartsData>>(dir + "/parts.json")?.Data;

        int dpi = info.Dpi > 0 ? info.Dpi : 200;
        double mmPerPx = 25.4 / dpi;

        var board = new Board { Id = s.Id, Name = s.Name, Info = s.Info, Dpi = dpi };

        double aMinX = double.MaxValue, aMinY = double.MaxValue, aMaxX = double.MinValue, aMaxY = double.MinValue;
        void Track(double x, double y)
        {
            if (x < aMinX) aMinX = x;
            if (y < aMinY) aMinY = y;
            if (x > aMaxX) aMaxX = x;
            if (y > aMaxY) aMaxY = y;
        }

        var alignFlashes = new List<(double X, double Y)>();  // TOP+BOT flashes (mm, y up)
        var topFlashes = new List<(double X, double Y)>();    // all TOP flashes
        var botFlashes = new List<(double X, double Y)>();    // all BOT flashes
        var holeFlashes = new List<(double X, double Y)>();   // DRL flashes

        foreach (var decl in info.Layers ?? new List<LayerDecl>())
        {
            var file = dir + "/layers/" + decl.Name + ".json";
            if (!Exists(file)) continue;

            var ld = Read<ApiResponse<LayerWrapper>>(file)?.Data?.Layer;
            if (ld == null) continue;

            var rl = new RenderedLayer { Name = decl.Name, Color = LayerColor(decl.Name), IsMask = IsMaskLike(decl.Name) };

            // Stroked paths, grouped by aperture so each group draws with one pen.
            // One Open() context per group: repeated Open()/Close() cycles on the
            // same StreamGeometry do NOT accumulate figures (each open replaces it).
            var strokePaths = new Dictionary<(double, double), List<List<Pt>>>();
            foreach (var p in ld.Paths ?? new List<LayerPath>())
            {
                if (p.ApW <= 0 || p.Start == null) continue;
                var pts = new List<Pt> { p.Start };
                if (p.Points != null) pts.AddRange(p.Points);
                if (pts.Count == 0) continue;

                var key = (Math.Round(p.ApW, 3), Math.Round(p.ApH, 3));
                if (!strokePaths.TryGetValue(key, out var list))
                {
                    list = new List<List<Pt>>();
                    strokePaths[key] = list;
                }
                list.Add(pts);

                // Per-trace record for net highlighting (world mm, y up).
                var mpts = new List<Pt>(pts.Count);
                foreach (var pt in pts) mpts.Add(new Pt { X = pt.X * mmPerPx, Y = -pt.Y * mmPerPx });
                rl.Traces.Add(new NetPath { Pts = mpts, PenMm = Math.Max(p.ApW, p.ApH) * mmPerPx });
            }
            foreach (var kv in strokePaths)
            {
                var geo = new StreamGeometry();
                using (var ctx = geo.Open())
                {
                    foreach (var pts in kv.Value)
                    {
                        ctx.BeginFigure(new Point(pts[0].X * mmPerPx, -pts[0].Y * mmPerPx), false, false);
                        for (int i = 1; i < pts.Count; i++)
                            ctx.LineTo(new Point(pts[i].X * mmPerPx, -pts[i].Y * mmPerPx), true, true);
                    }
                }
                geo.Freeze();
                foreach (var pts in kv.Value)
                    foreach (var pt in pts) Track(pt.X * mmPerPx, -pt.Y * mmPerPx);
                rl.Strokes.Add((geo, Math.Max(kv.Key.Item1, kv.Key.Item2) * mmPerPx));
            }

            // Flashes: one geometry group of ellipses, filled with the layer colour.
            var fill = new GeometryGroup();
            foreach (var f in ld.Flashes ?? new List<Flash>())
            {
                if (f.ApW <= 0) continue;
                double rx = f.ApW / 2.0 * mmPerPx;
                double ry = (f.ApH > 0 ? f.ApH : f.ApW) / 2.0 * mmPerPx;
                var c = new Point(f.X * mmPerPx, -f.Y * mmPerPx);
                fill.Children.Add(new EllipseGeometry(c, rx, ry));
                Track(c.X, c.Y);
                board.AllFlashes.Add((c.X, c.Y));

                var upper = (decl.Name ?? "").ToUpperInvariant();
                if (upper == "TOP")
                {
                    alignFlashes.Add((c.X, c.Y));
                    topFlashes.Add((c.X, c.Y));
                }
                else if (upper == "BOT")
                {
                    alignFlashes.Add((c.X, c.Y));
                    botFlashes.Add((c.X, c.Y));
                }
                else if (upper == "DRL")
                {
                    holeFlashes.Add((c.X, c.Y));
                }
            }
            fill.Freeze();
            rl.Fill = fill;

            board.Layers.Add(rl);
        }

        board.Layers = board.Layers.OrderBy(l => DrawOrder(l.Name)).ToList();

        // Parts (inches -> mm, y up; offset added after alignment).
        foreach (var kv in partsResp?.Comp ?? new Dictionary<string, PartJson>())
        {
            var c = kv.Value;
            if (c == null) continue;
            var part = new Part
            {
                Comp = string.IsNullOrEmpty(c.Comp) ? kv.Key : c.Comp,
                Xm = c.X * 25.4,
                Ym = c.Y * 25.4,
                Side = string.Equals(c.Layer, "BOT", StringComparison.OrdinalIgnoreCase) ? "BOT" : "TOP",
                PartNo = c.PartNo,
                Status = c.Status
            };
            foreach (var pkv in c.Pins ?? new Dictionary<string, PartPinJson>())
            {
                var p = pkv.Value;
                if (p == null) continue;
                var pin = new PartPin
                {
                    Ref = part.Comp,
                    PinNo = string.IsNullOrEmpty(p.Pin) ? pkv.Key : p.Pin,
                    Node = (p.Node ?? "").Trim(),
                    Netname = (p.Netname ?? "").Trim(),
                    Id = p.Id,
                    Xm = p.X * 25.4,
                    Ym = p.Y * 25.4,
                    Side = part.Side
                };
                part.Pins.Add(pin);
                board.Pins.Add(pin);
            }
            if (part.Pins.Count > 0) board.Parts.Add(part);
        }

        if (board.Pins.Count == 0)
            throw new IOException("parts.json lists no pins");

        // Alignment: vote for the offset that puts pins on flashed pads (0.005 in steps).
        var (ox, oy) = Align(board.Pins.Select(p => (p.Xm, p.Ym)).ToList(), alignFlashes);
        board.Ox = ox;
        board.Oy = oy;
        foreach (var part in board.Parts) { part.Xm += ox; part.Ym += oy; }
        foreach (var pin in board.Pins) { pin.Xm += ox; pin.Ym += oy; }

        // Through-hole: pin sitting on a drill flash.
        var holeGrid = BuildGrid(holeFlashes, 1.0);
        board.HoleGrid = holeGrid;
        foreach (var pin in board.Pins)
            pin.Through = NearInGrid(holeGrid, pin.Xm, pin.Ym, 0.2) != null;

        // Sanity: fraction of pins lying on copper — any flashed pad or via on their own
        // side (a bottom pin that is not through-hole counts against BOT, everything else TOP).
        board.OnPadPercent = OnCopperPercent(board.Pins, topFlashes, botFlashes);

        // Map every copper trace to its net so clicking a pin can highlight it.
        AssignNets(board);

        // Node index.
        foreach (var pin in board.Pins)
        {
            if (string.IsNullOrEmpty(pin.Node) || pin.Node == "0") continue;
            if (!board.PinsByNode.TryGetValue(pin.Node, out var list))
            {
                list = new List<PartPin>();
                board.PinsByNode[pin.Node] = list;
            }
            list.Add(pin);
        }

        // Pin grid for hit testing (1 mm cells).
        board.PinGrid = BuildPinGrid2(board.Pins, 1.0);

        // Board extent: the group of TOP/BOT flashes that holds the board. Registration
        // marks and stray artwork lie apart from it; pins off the extent are set aside.
        var extent = FlashExtent(alignFlashes);
        if (extent != null)
        {
            var (el, eb, er, et) = extent.Value;
            foreach (var pin in board.Pins)
                pin.OffBoard = pin.Xm < el || pin.Xm > er || pin.Ym < eb || pin.Ym > et;

            // Parts whose pins all lie off the board are left out.
            board.Parts.RemoveAll(part => part.Pins.All(p => p.OffBoard));

            // World box: extent, grown to hold every pin still on the board.
            double minX = el, minY = eb, maxX = er, maxY = et;
            foreach (var pin in board.Pins)
            {
                if (pin.OffBoard) continue;
                if (pin.Xm < minX) minX = pin.Xm;
                if (pin.Ym < minY) minY = pin.Ym;
                if (pin.Xm > maxX) maxX = pin.Xm;
                if (pin.Ym > maxY) maxY = pin.Ym;
            }
            board.WorldBox = new Rect(minX, minY, maxX - minX, maxY - minY);
        }
        else
        {
            // No usable flash group: fall back to the artwork and pin boxes.
            double pMinX = double.MaxValue, pMinY = double.MaxValue, pMaxX = double.MinValue, pMaxY = double.MinValue;
            foreach (var pin in board.Pins)
            {
                if (pin.Xm < pMinX) pMinX = pin.Xm;
                if (pin.Ym < pMinY) pMinY = pin.Ym;
                if (pin.Xm > pMaxX) pMaxX = pin.Xm;
                if (pin.Ym > pMaxY) pMaxY = pin.Ym;
            }
            double minX = Math.Min(aMinX, pMinX) - 1, minY = Math.Min(aMinY, pMinY) - 1;
            double maxX = Math.Max(aMaxX, pMaxX) + 1, maxY = Math.Max(aMaxY, pMaxY) + 1;
            board.WorldBox = new Rect(minX, minY, maxX - minX, maxY - minY);
        }

        return board;
    }

    // The board edge: the group of TOP/BOT flashes that holds the board, with a 2 mm margin.
    // Lone flashes (>10 mm from any other) are dropped; a sorted axis is split wherever no
    // flash lies within 15 mm and the largest group wins (ported from the viewer converter).
    static (double L, double B, double R, double T)? FlashExtent(List<(double X, double Y)> flashes)
    {
        var seen = new HashSet<(long, long)>();
        var pts = new List<(double X, double Y)>();
        foreach (var f in flashes)
            if (seen.Add(((long)Math.Round(f.X * 100), (long)Math.Round(f.Y * 100))))
                pts.Add(f);
        if (pts.Count < 4) return null;

        var grid = new Dictionary<(int, int), List<(double, double)>>();
        foreach (var p in pts)
        {
            var key = ((int)Math.Floor(p.X / 10), (int)Math.Floor(p.Y / 10));
            if (!grid.TryGetValue(key, out var list)) { list = new List<(double, double)>(); grid[key] = list; }
            list.Add(p);
        }

        bool Alone((double X, double Y) p)
        {
            int cx = (int)Math.Floor(p.X / 10), cy = (int)Math.Floor(p.Y / 10);
            for (int i = -1; i <= 1; i++)
                for (int j = -1; j <= 1; j++)
                    if (grid.TryGetValue((cx + i, cy + j), out var list))
                        foreach (var q in list)
                            if (q != p && Math.Sqrt((q.Item1 - p.X) * (q.Item1 - p.X) + (q.Item2 - p.Y) * (q.Item2 - p.Y)) <= 10)
                                return false;
            return true;
        }

        var kept = pts.Where(p => !Alone(p)).ToList();
        if (kept.Count < 0.9 * pts.Count) kept = pts;

        var xs = kept.Select(p => p.X).OrderBy(v => v).ToList();
        var ys = kept.Select(p => p.Y).OrderBy(v => v).ToList();
        var (l, r) = Span(xs);
        var (b, t) = Span(ys);
        return (l - 2, b - 2, r + 2, t + 2);
    }

    static (double Lo, double Hi) Span(List<double> v)
    {
        var groups = new List<List<double>> { new() { v[0] } };
        for (int i = 1; i < v.Count; i++)
        {
            if (v[i] - groups[groups.Count - 1].Last() > 15) groups.Add(new List<double> { v[i] });
            else groups[groups.Count - 1].Add(v[i]);
        }
        var g = groups.OrderByDescending(gr => gr.Count).First();
        if (g.Count >= 0.8 * v.Count) return (g[0], g[g.Count - 1]);
        int a = 0, b = v.Count - 1;
        while (b - a > 1 && v[a + 1] - v[a] > 10) a++;
        while (b - a > 1 && v[b] - v[b - 1] > 10) b--;
        return (v[a], v[b]);
    }

    static (double Ox, double Oy) Align(List<(double X, double Y)> pinsMm, List<(double X, double Y)> flashMm)
    {
        // Deduplicate flashes.
        var seen = new HashSet<(long, long)>();
        var fl = new List<(double X, double Y)>(flashMm.Count);
        foreach (var f in flashMm)
        {
            if (seen.Add(((long)Math.Round(f.X * 100), (long)Math.Round(f.Y * 100))))
                fl.Add(f);
        }
        if (fl.Count == 0) return (0, 0);

        // Sample pins (deterministic), up to 400.
        List<(double X, double Y)> sample = pinsMm;
        if (sample.Count > 400)
        {
            sample = new List<(double X, double Y)>(400);
            double step = (double)pinsMm.Count / 400;
            for (int i = 0; i < 400; i++) sample.Add(pinsMm[(int)(i * step)]);
        }

        const double q = 0.005 * 25.4; // 0.127 mm
        var counts = new Dictionary<(long, long), int>();
        foreach (var p in sample)
            foreach (var f in fl)
            {
                var key = ((long)Math.Round((f.X - p.X) / q), (long)Math.Round((f.Y - p.Y) / q));
                counts.TryGetValue(key, out int c);
                counts[key] = c + 1;
            }

        (long, long) best = default;
        int bestCount = -1;
        foreach (var kv in counts)
            if (kv.Value > bestCount) { bestCount = kv.Value; best = kv.Key; }

        return (best.Item1 * q, best.Item2 * q);
    }

    static Dictionary<(int, int), List<(double, double)>> BuildGrid(List<(double, double)> items, double cell)
    {
        var grid = new Dictionary<(int, int), List<(double, double)>>();
        foreach (var it in items)
        {
            var key = ((int)Math.Floor(it.Item1 / cell), (int)Math.Floor(it.Item2 / cell));
            if (!grid.TryGetValue(key, out var list))
            {
                list = new List<(double, double)>();
                grid[key] = list;
            }
            list.Add(it);
        }
        return grid;
    }

    static (double, double)? NearInGrid(Dictionary<(int, int), List<(double, double)>> grid, double x, double y, double r)
    {
        int cx = (int)Math.Floor(x), cy = (int)Math.Floor(y);
        int n = (int)Math.Ceiling(r) + 1;
        (double, double)? best = null;
        double bd = r;
        for (int ix = cx - n; ix <= cx + n; ix++)
            for (int iy = cy - n; iy <= cy + n; iy++)
                if (grid.TryGetValue((ix, iy), out var list))
                    foreach (var it in list)
                    {
                        double dx = it.Item1 - x, dy = it.Item2 - y;
                        double d = Math.Sqrt(dx * dx + dy * dy);
                        if (d <= bd) { bd = d; best = it; }
                    }
        return best;
    }

    static Dictionary<(int, int), List<PartPin>> BuildPinGrid2(List<PartPin> pins, double cell)
    {
        var grid = new Dictionary<(int, int), List<PartPin>>();
        foreach (var p in pins)
        {
            var key = ((int)Math.Floor(p.Xm / cell), (int)Math.Floor(p.Ym / cell));
            if (!grid.TryGetValue(key, out var list))
            {
                list = new List<PartPin>();
                grid[key] = list;
            }
            list.Add(p);
        }
        return grid;
    }

    static PartPin NearPin(Dictionary<(int, int), List<PartPin>> grid, double x, double y, double r)
    {
        int cx = (int)Math.Floor(x), cy = (int)Math.Floor(y);
        int n = (int)Math.Ceiling(r) + 1;
        PartPin best = null;
        double bd = r;
        for (int ix = cx - n; ix <= cx + n; ix++)
            for (int iy = cy - n; iy <= cy + n; iy++)
                if (grid.TryGetValue((ix, iy), out var list))
                    foreach (var pin in list)
                    {
                        if (pin.OffBoard) continue;
                        double dx = pin.Xm - x, dy = pin.Ym - y;
                        double d = Math.Sqrt(dx * dx + dy * dy);
                        if (d < bd) { bd = d; best = pin; }
                    }
        return best;
    }

    // Pins seed nets onto the pads/vias they sit on; traces inherit the net from
    // their endpoints and the label propagates along connected copper until stable.
    static void AssignNets(Board board)
    {
        var flashes = board.AllFlashes;
        var grid = new Dictionary<(int, int), List<int>>();
        for (int i = 0; i < flashes.Count; i++)
        {
            var key = ((int)Math.Floor(flashes[i].X), (int)Math.Floor(flashes[i].Y));
            if (!grid.TryGetValue(key, out var list)) { list = new List<int>(); grid[key] = list; }
            list.Add(i);
        }

        int NearIndex(double x, double y, double r)
        {
            int cx = (int)Math.Floor(x), cy = (int)Math.Floor(y);
            int n = (int)Math.Ceiling(r) + 1;
            int best = -1;
            double bd = r;
            for (int ix = cx - n; ix <= cx + n; ix++)
                for (int iy = cy - n; iy <= cy + n; iy++)
                    if (grid.TryGetValue((ix, iy), out var list))
                        foreach (var i in list)
                        {
                            double dx = flashes[i].X - x, dy = flashes[i].Y - y;
                            double d = Math.Sqrt(dx * dx + dy * dy);
                            if (d <= bd) { bd = d; best = i; }
                        }
            return best;
        }

        static string NetOf(PartPin pin) =>
            !string.IsNullOrEmpty(pin.Node) && pin.Node != "0" ? pin.Node :
            !string.IsNullOrEmpty(pin.Netname) ? pin.Netname : null;

        var flashNet = new string[flashes.Count];
        foreach (var pin in board.Pins)
        {
            var net = NetOf(pin);
            if (net == null) continue;
            int i = NearIndex(pin.Xm, pin.Ym, 0.5);
            if (i >= 0 && flashNet[i] == null) flashNet[i] = net;
        }

        var traces = board.Layers.SelectMany(l => l.Traces).ToList();
        foreach (var t in traces)
        {
            var a = t.Pts[0];
            var z = t.Pts[t.Pts.Count - 1];
            t.E0 = NearIndex(a.X, a.Y, 0.5);
            t.E1 = NearIndex(z.X, z.Y, 0.5);
        }

        bool changed = true;
        int passes = 0;
        while (changed && passes++ < 12)
        {
            changed = false;
            foreach (var t in traces)
            {
                var n0 = t.E0 >= 0 ? flashNet[t.E0] : null;
                var n1 = t.E1 >= 0 ? flashNet[t.E1] : null;
                if (n0 != null && n1 == null && t.E1 >= 0) { flashNet[t.E1] = n0; changed = true; }
                else if (n1 != null && n0 == null && t.E0 >= 0) { flashNet[t.E0] = n1; changed = true; }
            }
        }

        int counted = 0;
        foreach (var t in traces)
        {
            t.Net = (t.E0 >= 0 ? flashNet[t.E0] : null) ?? (t.E1 >= 0 ? flashNet[t.E1] : null);
            if (t.Net != null) counted++;
        }
        board.NetTraceCount = counted;
    }

    static double OnCopperPercent(List<PartPin> pins, List<(double X, double Y)> top, List<(double X, double Y)> bot)
    {
        var topGrid = BuildGrid(top, 1.0);
        var botGrid = BuildGrid(bot, 1.0);
        int on = 0;
        foreach (var pin in pins)
        {
            var grid = pin.Side == "BOT" && !pin.Through ? botGrid : topGrid;
            if (NearInGrid(grid, pin.Xm, pin.Ym, 0.15) != null) on++;
        }
        return pins.Count == 0 ? 0 : 100.0 * on / pins.Count;
    }

    // Expose for BoardCanvas hit testing.
    public static PartPin HitPin(Board board, double x, double y, double radiusMm) =>
        NearPin(board.PinGrid, x, y, Math.Max(radiusMm, 0.4));
}