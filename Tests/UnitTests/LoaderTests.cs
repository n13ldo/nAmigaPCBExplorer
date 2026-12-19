using System.IO;
using AmigaPcbExplorer;

namespace AmigaPcbExplorer.Tests;

// Tests for the board loader: coordinate mapping, alignment, through-hole and
// on-copper detection, net mapping, board extent, pin hit testing, layer order.
public static class LoaderTests
{
    public static void Run()
    {
        Run("coord-mapping", CoordMappingAndStringNumbers);
        Run("align-vote", AlignmentVote);
        Run("through", ThroughHoleDetection);
        Run("on-copper", OnCopperPercent);
        Run("assign-nets", AssignNetsSeedAndPropagation);
        Run("world-box", WorldBoxDropsStrayFlashes);
        Run("hit-pin", HitPinBehaviour);
        Run("layer-order", LayerOrderAndColors);
        Run("pinless", LoadRejectsPinlessBoard);
    }

    static void Run(string name, Action test)
    {
        try { test(); } catch (Exception ex) { T.Fail(name, ex); }
    }

    static void CoordMappingAndStringNumbers()
    {
        T.Section("coordinate mapping (px->mm, inches->mm, string numbers)");
        var root = T.TempRoot("coord");
        T.WriteBoard(root, "c1", T.TopDecl,
            "{\"U1\":{\"x\":\"2\",\"y\":\"2\",\"rotation\":\"0\",\"pins\":{\"1\":" +
            T.Pin("0", "", 50.8, 50.8) + "}}}",
            new Dictionary<string, string>
            {
                ["TOP"] = T.Layer("TOP",
                    T.Trace(50.8, 50.8, 101.6, 50.8, 10),
                    T.Flash(50.8, 50.8)),
            });

        var b = T.Load(root, "c1");
        T.Near(b.Ox, 0, 0.001, "align x is zero when pin sits on flash");
        T.Near(b.Oy, 0, 0.001, "align y is zero when pin sits on flash");
        T.Near(b.Pins[0].Xm, 50.8, 0.001, "pin inch x -> mm");
        T.Near(b.Pins[0].Ym, 50.8, 0.001, "pin inch y -> mm (y up)");

        var top = b.Layers.First(l => l.Name == "TOP");
        T.Near(top.Traces[0].PenMm, 10 * T.MM_PER_PX, 0.001, "trace pen mm = aperture * mm/px");
        T.Near(top.Traces[0].Pts[0].X, 50.8, 0.001, "trace point x mm");
        T.Near(top.Traces[0].Pts[0].Y, 50.8, 0.001, "trace point y mm (y up)");
        T.Near(top.Traces[0].Pts[1].X, 101.6, 0.001, "trace second point x mm");
        T.Check(b.AllFlashes.Count == 1, "flash registered in AllFlashes");
    }

    static void AlignmentVote()
    {
        T.Section("alignment vote (pin -> flash offset)");
        var root = T.TempRoot("align");
        // Pin at inch (2,2) = mm (50.8,50.8); flash placed 2.54 / -1.27 mm away.
        var comp = "{\"U1\":{\"x\":\"2\",\"y\":\"2\",\"rotation\":\"0\",\"pins\":{\"1\":" +
            T.Pin("0", "", 50.8, 50.8) + "}}}";
        T.WriteBoard(root, "a1", T.TopDecl, comp,
            new Dictionary<string, string> { ["TOP"] = T.Layer("TOP", "", T.Flash(53.34, 49.53)) });

        var b = T.Load(root, "a1");
        T.Near(b.Ox, 2.54, 0.13, "align votes flash-minus-pin x");
        T.Near(b.Oy, -1.27, 0.13, "align votes flash-minus-pin y");
        T.Near(b.Pins[0].Xm, 53.34, 0.13, "offset applied to pin x");
        T.Near(b.Pins[0].Ym, 49.53, 0.13, "offset applied to pin y");
    }

    static void ThroughHoleDetection()
    {
        T.Section("through-hole detection from DRL flashes");
        var root = T.TempRoot("thru");
        var comp = "{\"U1\":{\"x\":\"2\",\"y\":\"2\",\"rotation\":\"0\",\"pins\":{\"1\":" +
            T.Pin("0", "", 50.8, 50.8) + "}}," +
            "\"U2\":{\"x\":\"3\",\"y\":\"2\",\"rotation\":\"0\",\"pins\":{\"1\":" +
            T.Pin("0", "", 76.2, 50.8) + "}}}";
        T.WriteBoard(root, "t1", T.TopDecl, comp,
            new Dictionary<string, string>
            {
                ["TOP"] = T.Layer("TOP", "", T.Flash(53.34, 49.53) + "," + T.Flash(78.74, 49.53)),
                ["DRL"] = T.Layer("DRL", "", T.Flash(53.34, 49.53)),
            });

        var b = T.Load(root, "t1");
        var u1 = b.Pins.First(p => p.Ref == "U1");
        var u2 = b.Pins.First(p => p.Ref == "U2");
        T.Check(u1.Through, "pin on a drill flash is through-hole");
        T.Check(!u2.Through, "pin without a drill flash is not through-hole");
    }

    static void OnCopperPercent()
    {
        T.Section("on-copper percentage");
        // Both pins on TOP flashes -> 100%.
        var root = T.TempRoot("oc1");
        var comp = "{\"U1\":{\"x\":\"2\",\"y\":\"2\",\"rotation\":\"0\",\"pins\":{\"1\":" +
            T.Pin("0", "", 50.8, 50.8) + "}}," +
            "\"U2\":{\"x\":\"3\",\"y\":\"2\",\"rotation\":\"0\",\"pins\":{\"1\":" +
            T.Pin("0", "", 76.2, 50.8) + "}}}";
        T.WriteBoard(root, "o1", T.TopDecl, comp,
            new Dictionary<string, string>
            { ["TOP"] = T.Layer("TOP", "", T.Flash(50.8, 50.8) + "," + T.Flash(76.2, 50.8)) });
        T.Near(T.Load(root, "o1").OnPadPercent, 100, 0.01, "all pins on copper -> 100%");

        // Only the first pin has copper on its side -> 50%.
        var root2 = T.TempRoot("oc2");
        T.WriteBoard(root2, "o2", T.TopDecl, comp,
            new Dictionary<string, string> { ["TOP"] = T.Layer("TOP", "", T.Flash(50.8, 50.8)) });
        T.Near(T.Load(root2, "o2").OnPadPercent, 50, 0.01, "half the pins on copper -> 50%");

        // A bottom-side pin counts against the BOT grid, not TOP.
        var root3 = T.TempRoot("oc3");
        var compBot = "{\"U1\":{\"layer\":\"BOT\",\"x\":\"2\",\"y\":\"2\",\"rotation\":\"0\",\"pins\":{\"1\":" +
            T.Pin("0", "", 50.8, 50.8) + "}}}";
        T.WriteBoard(root3, "o3", T.TopDecl, compBot,
            new Dictionary<string, string>
            {
                ["BOT"] = T.Layer("BOT", "", T.Flash(50.8, 50.8)),
            });
        T.Near(T.Load(root3, "o3").OnPadPercent, 100, 0.01, "BOT pin on BOT copper counts as on-copper");
    }

    static void AssignNetsSeedAndPropagation()
    {
        T.Section("net mapping: pin seeding, endpoint inheritance, propagation");
        var root = T.TempRoot("nets");
        // Flashes A(0,0) B(10.16,0) C(20.32,0); traces A-B and B-C.
        // Pin on A carries node N1; the chain must reach C through B.
        var comp = "{\"U1\":{\"x\":\"0\",\"y\":\"0\",\"rotation\":\"0\",\"pins\":{\"1\":" +
            T.Pin("N1", "", 0, 0) + "}}}";
        T.WriteBoard(root, "n1", T.TopDecl, comp,
            new Dictionary<string, string>
            {
                ["TOP"] = T.Layer("TOP",
                    T.Trace(0, 0, 10.16, 0) + "," + T.Trace(10.16, 0, 20.32, 0),
                    T.Flash(0, 0) + "," + T.Flash(10.16, 0) + "," + T.Flash(20.32, 0)),
            });

        var b = T.Load(root, "n1");
        var top = b.Layers.First(l => l.Name == "TOP");
        T.Check(top.Traces[0].Net == "N1", "trace touching a pinned flash inherits the pin node");
        T.Check(top.Traces[1].Net == "N1", "net propagates through a shared flash to the next trace");
        T.Check(b.NetTraceCount == 2, "NetTraceCount counts mapped traces");
        T.Check(b.PinsByNode.ContainsKey("N1"), "pin index keyed by node");

        // node "0" falls back to netname.
        var root2 = T.TempRoot("nets2");
        var comp2 = "{\"U1\":{\"x\":\"0\",\"y\":\"0\",\"rotation\":\"0\",\"pins\":{\"1\":" +
            T.Pin("0", "GND", 0, 0) + "}}}";
        T.WriteBoard(root2, "n2", T.TopDecl, comp2,
            new Dictionary<string, string> { ["TOP"] = T.Layer("TOP", T.Trace(0, 0, 10.16, 0), T.Flash(0, 0) + "," + T.Flash(10.16, 0)) });
        var b2 = T.Load(root2, "n2");
        T.Check(b2.Layers.First(l => l.Name == "TOP").Traces[0].Net == "GND",
            "pin with node 0 seeds its netname instead");
    }

    static void WorldBoxDropsStrayFlashes()
    {
        T.Section("world box drops stray registration flashes");
        var root = T.TempRoot("box");
        var flashes = T.Flash(0, 0) + "," + T.Flash(101.6, 0) + "," + T.Flash(0, 50.8) +
            "," + T.Flash(101.6, 50.8) + "," + T.Flash(508, 508);
        var comp = "{\"U1\":{\"x\":\"0\",\"y\":\"0\",\"rotation\":\"0\",\"pins\":{\"1\":" +
            T.Pin("0", "", 0, 0) + "}}}";
        T.WriteBoard(root, "b1", T.TopDecl, comp,
            new Dictionary<string, string> { ["TOP"] = T.Layer("TOP", "", flashes) });

        var b = T.Load(root, "b1");
        T.Near(b.WorldBox.X, -2, 0.01, "box left = extent - 2mm margin");
        T.Near(b.WorldBox.Y, -2, 0.01, "box bottom = extent - 2mm margin");
        T.Near(b.WorldBox.Width, 105.6, 0.02, "stray flash excluded from width");
        T.Near(b.WorldBox.Height, 54.8, 0.02, "stray flash excluded from height");
        var offPin = b.Pins.First(p => p.Ref == "U1");
        T.Check(!offPin.OffBoard, "pin inside the extent stays on-board");
    }

    static void HitPinBehaviour()
    {
        T.Section("pin hit testing");
        var root = T.TempRoot("hit");
        var comp = "{\"U1\":{\"x\":\"2\",\"y\":\"2\",\"rotation\":\"0\",\"pins\":{\"1\":" +
            T.Pin("0", "", 50.8, 50.8) + "}}}";
        T.WriteBoard(root, "h1", T.TopDecl, comp,
            new Dictionary<string, string> { ["TOP"] = T.Layer("TOP", "", T.Flash(50.8, 50.8)) });
        var b = T.Load(root, "h1");

        var hit = BoardLoader.HitPin(b, 50.8, 50.8, 0.4);
        T.Check(hit != null && hit.Ref == "U1", "hit at the pin returns it");
        T.Check(BoardLoader.HitPin(b, 60, 60, 5) == null, "hit far from any pin misses");
        T.Check(BoardLoader.HitPin(b, 51.5, 50.8, 1.0) != null, "hit within radius finds the pin");
        T.Check(BoardLoader.HitPin(b, 51.5, 50.8, 0.4) == null, "hit outside a tight radius misses");
    }

    static void LayerOrderAndColors()
    {
        T.Section("layer draw order and colours");
        var root = T.TempRoot("ord");
        var decls = "[{\"layer\":\"DRL\",\"orientation\":\"0\"}," +
            "{\"layer\":\"TOP\",\"orientation\":\"0\"}," +
            "{\"layer\":\"GND\",\"orientation\":\"0\"}]";
        var empty = "{\"code\":\"0\",\"message\":\"\",\"data\":{\"layer\":{\"name\":\"X\",\"paths\":[],\"flashes\":[]}}}";
        T.WriteBoard(root, "l1", decls,
            "{\"U1\":{\"x\":\"2\",\"y\":\"2\",\"rotation\":\"0\",\"pins\":{\"1\":" + T.Pin("0", "", 50.8, 50.8) + "}}}",
            new Dictionary<string, string> { ["DRL"] = empty, ["TOP"] = empty, ["GND"] = empty });

        var b = T.Load(root, "l1");
        T.Check(string.Join(",", b.Layers.Select(l => l.Name)) == "GND,TOP,DRL",
            "planes draw first, copper above, drills last");
        var top = b.Layers.First(l => l.Name == "TOP");
        T.Check(top.Color == System.Windows.Media.Color.FromRgb(0xC8, 0x71, 0x37), "TOP is copper orange");
        T.Check(b.Layers.First(l => l.Name == "GND").IsMask, "GND plane is mask-like");
    }

    static void LoadRejectsPinlessBoard()
    {
        T.Section("loader rejects boards without pins");
        var root = T.TempRoot("nopin");
        T.WriteBoard(root, "p0", T.TopDecl, "{}",
            new Dictionary<string, string> { ["TOP"] = T.Layer("TOP", "", T.Flash(0, 0)) });
        try
        {
            T.Load(root, "p0");
            T.Check(false, "pinless board throws");
        }
        catch (IOException)
        {
            T.Check(true, "pinless board throws IOException");
        }
    }
}