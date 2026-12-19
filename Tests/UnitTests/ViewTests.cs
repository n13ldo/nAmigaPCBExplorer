using System.Windows;
using System.Windows.Media;
using AmigaPcbExplorer;

namespace AmigaPcbExplorer.Tests;

// Tests for the view layer: rotation maths and the StreamGeometry
// accumulation lesson that the canvas renderer depends on.
public static class ViewTests
{
    public static void Run()
    {
        try { ViewRotationMath(); } catch (Exception ex) { T.Fail("rotation", ex); }
        try { StreamGeometryOpenReplaces(); } catch (Exception ex) { T.Fail("stream-geometry", ex); }
    }

    static void ViewRotationMath()
    {
        T.Section("view rotation: round trip, direction, wrap");
        var canvas = new BoardCanvas();
        T.SetCanvas(canvas, "_zoom", 2.0);
        T.SetCanvas(canvas, "_cx", 0.0);
        T.SetCanvas(canvas, "_cy", 0.0);
        T.SetCanvas(canvas, "_panX", 0.0);
        T.SetCanvas(canvas, "_panY", 0.0);
        T.SetCanvas(canvas, "_rotationDeg", 0.0);

        for (int quarter = 0; quarter < 4; quarter++)
        {
            var w = new Point(10, 20);
            var s = canvas.ScreenFromWorld(w.X, w.Y);
            var back = canvas.WorldFromScreen(s);
            T.Near(back.X, w.X, 1e-9, $"screen->world round trip at {quarter * 90}°");
            T.Near(back.Y, w.Y, 1e-9, $"world->screen->world round trip at {quarter * 90}°");
            canvas.RotateView(90);
        }
        T.Near(canvas.RotationDeg, 0, 1e-9, "four right turns wrap to 0°");

        canvas.RotateView(-90); // 270°
        T.Near(canvas.RotationDeg, 270, 1e-9, "left turn wraps to 270°");

        // Direction: at 0° an east point maps to +screen-x; a right turn (+90,
        // clockwise on a y-down screen) must map it to +screen-y.
        canvas.RotateView(90);
        var east0 = canvas.ScreenFromWorld(1, 0);
        T.Near(east0.X, 2, 1e-9, "unrotated: east is +x");
        T.Near(east0.Y, 0, 1e-9, "unrotated: east has no y");
        canvas.RotateView(90);
        var east90 = canvas.ScreenFromWorld(1, 0);
        T.Near(east90.X, 0, 1e-9, "rotated 90° right: east moves to +y");
        T.Near(east90.Y, 2, 1e-9, "rotated 90° right: east lands 2px down");
    }

    static void StreamGeometryOpenReplaces()
    {
        T.Section("StreamGeometry: one open context per geometry");
        var replaced = new StreamGeometry();
        using (var c1 = replaced.Open())
        {
            c1.BeginFigure(new Point(0, 0), false, false);
            c1.LineTo(new Point(10, 0), true, true);
        }
        using (var c2 = replaced.Open())
        {
            c2.BeginFigure(new Point(20, 20), false, false);
            c2.LineTo(new Point(30, 30), true, true);
        }
        T.Near(replaced.Bounds.X, 20, 0.01, "second Open() replaces the first figure");
        T.Near(replaced.Bounds.Width, 10, 0.01, "replacement keeps only the second extent");

        var kept = new StreamGeometry();
        using (var c = kept.Open())
        {
            c.BeginFigure(new Point(0, 0), false, false);
            c.LineTo(new Point(10, 0), true, true);
            c.BeginFigure(new Point(20, 20), false, false);
            c.LineTo(new Point(30, 30), true, true);
        }
        T.Near(kept.Bounds.X, 0, 0.01, "one open context accumulates both figures");
        T.Near(kept.Bounds.Width, 30, 0.01, "accumulated extent spans both figures");
    }
}