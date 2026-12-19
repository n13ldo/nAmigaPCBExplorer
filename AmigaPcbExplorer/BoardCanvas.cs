using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace AmigaPcbExplorer;

public class BoardCanvas : FrameworkElement
{
    public Board Board;
    public bool ShowLabels = true;
    public bool ShowBoxes;
    public readonly HashSet<string> VisibleLayers = new(StringComparer.OrdinalIgnoreCase);
    public PartPin SelectedPin;
    public string HighlightNode;

    // Highlighted trace groups: one contrasting colour per selected net.
    public List<(string Net, Color Color)> HighlightGroups = new();

    public event Action<PartPin> PinClicked;
    public event Action<PartPin> PinHovered;

    double _zoom = 3;
    double _cx, _cy;      // world centre (mm, y up)
    double _panX, _panY;  // pan in screen px
    bool _panning;
    Point _panStart;

    static readonly Typeface LabelTypeface = new(
        new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);

    static readonly Brush HighlightBrush = Freeze(new SolidColorBrush(Color.FromRgb(0xFF, 0xD5, 0x4F)));

    static Brush Freeze(Brush b) { b.Freeze(); return b; }

    public BoardCanvas()
    {
        Focusable = true;
        ClipToBounds = true;
    }

    // ------------------------------------------------------------ navigation

    public void Fit()
    {
        if (Board == null || ActualWidth <= 0 || ActualHeight <= 0) return;
        var b = Board.WorldBox;
        if (b.Width <= 0 || b.Height <= 0) return;
        _cx = b.X + b.Width / 2;
        _cy = b.Y + b.Height / 2;
        _panX = _panY = 0;
        _zoom = Math.Min(ActualWidth / b.Width, ActualHeight / b.Height) * 0.94;
        InvalidateVisual();
    }

    public void FocusRect(Rect world)
    {
        if (ActualWidth <= 0 || ActualHeight <= 0) return;
        _cx = world.X + world.Width / 2;
        _cy = world.Y + world.Height / 2;
        _panX = _panY = 0;
        _zoom = Math.Min(
            ActualWidth / Math.Max(world.Width, 6),
            ActualHeight / Math.Max(world.Height, 6)) * 0.8;
        _zoom = Math.Clamp(_zoom, 2, 200);
        InvalidateVisual();
    }

    Matrix WorldMatrix()
    {
        var m = Matrix.Identity;
        m.Translate(-_cx, -_cy);
        m.Scale(_zoom, -_zoom);                       // y flip: world y up -> screen y down
        m.Translate(ActualWidth / 2 + _panX, ActualHeight / 2 + _panY);
        return m;
    }

    Point WorldFromScreen(Point p) => new(
        (p.X - ActualWidth / 2 - _panX) / _zoom + _cx,
        -(p.Y - ActualHeight / 2 - _panY) / _zoom + _cy);

    Point ScreenFromWorld(double wx, double wy) => new(
        (wx - _cx) * _zoom + ActualWidth / 2 + _panX,
        -(wy - _cy) * _zoom + ActualHeight / 2 + _panY);

    // ------------------------------------------------------------ rendering

    public void RenderFrame(DrawingContext dc) => OnRender(dc);

    protected override void OnRender(DrawingContext dc)
    {
        dc.DrawRectangle(new SolidColorBrush(Theme.CanvasBg), null,
            new Rect(0, 0, ActualWidth, ActualHeight));

        var b = Board;
        if (b == null || ActualWidth <= 0 || ActualHeight <= 0) return;

        dc.PushTransform(new MatrixTransform(WorldMatrix()));

        foreach (var layer in b.Layers)
        {
            if (!VisibleLayers.Contains(layer.Name)) continue;

            var brush = new SolidColorBrush(layer.Color);
            if (layer.IsMask) brush = new SolidColorBrush(Color.FromArgb(190, layer.Color.R, layer.Color.G, layer.Color.B));
            brush.Freeze();

            foreach (var (geometry, penMm) in layer.Strokes)
            {
                var pen = new Pen(brush, Math.Max(penMm, 0.75 / _zoom));
                pen.Freeze();
                dc.DrawGeometry(null, pen, geometry);
            }
            if (layer.Fill != null)
                dc.DrawGeometry(brush, null, layer.Fill);
        }

        // Highlighted trace groups, drawn over the copper in their own colour.
        foreach (var (net, color) in HighlightGroups)
        {
            var brush = Freeze(new SolidColorBrush(color));
            var pen = new Pen(brush, Math.Max(1.2 / _zoom, 0.4));
            pen.Freeze();
            foreach (var layer in b.Layers)
            {
                if (!VisibleLayers.Contains(layer.Name)) continue;
                var geo = new StreamGeometry();
                bool any = false;
                using (var ctx = geo.Open())
                {
                    foreach (var t in layer.Traces)
                    {
                        if (t.Net != net) continue;
                        ctx.BeginFigure(new Point(t.Pts[0].X, t.Pts[0].Y), false, false);
                        for (int i = 1; i < t.Pts.Count; i++)
                            ctx.LineTo(new Point(t.Pts[i].X, t.Pts[i].Y), true, true);
                        any = true;
                    }
                }
                if (!any) continue;
                geo.Freeze();
                dc.DrawGeometry(null, pen, geo);
            }
        }

        // Highlight all pins of the selected net, in that net's group colour.
        if (!string.IsNullOrEmpty(HighlightNode) && b.PinsByNode.TryGetValue(HighlightNode, out var group))
        {
            Color ringColor = Color.FromRgb(0xFF, 0xD5, 0x4F);
            foreach (var g in HighlightGroups)
                if (g.Net == HighlightNode) ringColor = g.Color;
            var pen = new Pen(new SolidColorBrush(ringColor), Math.Max(0.25, 1.2 / _zoom));
            pen.Freeze();
            double r = Math.Max(0.8, 3.0 / _zoom);
            foreach (var pin in group)
            {
                if (pin.OffBoard) continue;
                dc.DrawEllipse(null, pen, new Point(pin.Xm, pin.Ym), r, r);
            }
        }

        // Selected pin marker.
        if (SelectedPin != null)
        {
            var pen = new Pen(Brushes.Red, Math.Max(0.3, 1.6 / _zoom));
            pen.Freeze();
            double r = Math.Max(1.0, 4.0 / _zoom);
            var c = new Point(SelectedPin.Xm, SelectedPin.Ym);
            dc.DrawEllipse(null, pen, c, r, r);
            dc.DrawLine(pen, new Point(c.X - r * 2, c.Y), new Point(c.X + r * 2, c.Y));
            dc.DrawLine(pen, new Point(c.X, c.Y - r * 2), new Point(c.X, c.Y + r * 2));
        }

        // Part boxes.
        if (ShowBoxes)
        {
            var pen = new Pen(Freeze(new SolidColorBrush(Theme.BoxFg)), Math.Max(0.15, 0.8 / _zoom));
            pen.Freeze();
            foreach (var part in b.Parts)
            {
                if (part.Pins.Count == 0) continue;
                double minX = double.MaxValue, minY = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;
                foreach (var pin in part.Pins)
                {
                    if (pin.Xm < minX) minX = pin.Xm;
                    if (pin.Ym < minY) minY = pin.Ym;
                    if (pin.Xm > maxX) maxX = pin.Xm;
                    if (pin.Ym > maxY) maxY = pin.Ym;
                }
                dc.DrawRectangle(null, pen, new Rect(minX - 0.3, minY - 0.3, maxX - minX + 0.6, maxY - minY + 0.6));
            }
        }

        dc.Pop();

        // Labels in screen space (never mirrored).
        if (ShowLabels && b.Parts.Count <= 800)
        {
            foreach (var part in b.Parts)
            {
                var sp = ScreenFromWorld(part.Xm, part.Ym);
                if (sp.X < -80 || sp.Y < -30 || sp.X > ActualWidth + 80 || sp.Y > ActualHeight + 30) continue;

                var shadowBrush = Freeze(new SolidColorBrush(Theme.LabelShadow));
                var fillBrush = Freeze(new SolidColorBrush(Theme.LabelFg));
                var ftShadow = new FormattedText(part.Comp,
                    System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                    LabelTypeface, 10, shadowBrush, 1.0);
                var ft = new FormattedText(part.Comp,
                    System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                    LabelTypeface, 10, fillBrush, 1.0);
                var pos = new Point(sp.X - ft.Width / 2, sp.Y - ft.Height - 3);
                dc.DrawText(ftShadow, new Point(pos.X + 1, pos.Y + 1));   // shadow
                dc.DrawText(ft, pos);
            }
        }
    }

    // ------------------------------------------------------------ interaction

    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        base.OnMouseWheel(e);
        if (Board == null) return;

        var before = WorldFromScreen(e.GetPosition(this));
        double factor = e.Delta > 0 ? 1.2 : 1.0 / 1.2;
        _zoom = Math.Clamp(_zoom * factor, 0.05, 400);
        var after = WorldFromScreen(e.GetPosition(this));
        _panX += (after.X - before.X) * _zoom;
        _panY += (after.Y - before.Y) * _zoom;

        InvalidateVisual();
        e.Handled = true;
    }

    protected override void OnMouseDown(MouseButtonEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.ChangedButton != MouseButton.Left || Board == null) return;

        var pin = BoardLoader.HitPin(Board, WorldFromScreen(e.GetPosition(this)).X,
                                    WorldFromScreen(e.GetPosition(this)).Y, 10.0 / _zoom);
        if (pin != null)
        {
            SelectedPin = pin;
            HighlightNode = string.IsNullOrEmpty(pin.Node) || pin.Node == "0" ? null : pin.Node;
            InvalidateVisual();
            PinClicked?.Invoke(pin);
            e.Handled = true;
            return;
        }

        _panning = true;
        _panStart = e.GetPosition(this);
        CaptureMouse();
        e.Handled = true;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);

        if (_panning)
        {
            var p = e.GetPosition(this);
            _panX += p.X - _panStart.X;
            _panY += p.Y - _panStart.Y;
            _panStart = p;
            InvalidateVisual();
            return;
        }

        if (Board == null) return;
        var w = WorldFromScreen(e.GetPosition(this));
        var pin = BoardLoader.HitPin(Board, w.X, w.Y, 10.0 / _zoom);
        Cursor = pin != null ? Cursors.Hand : Cursors.Arrow;
        PinHovered?.Invoke(pin);
    }

    protected override void OnMouseUp(MouseButtonEventArgs e)
    {
        base.OnMouseUp(e);
        if (_panning && e.ChangedButton == MouseButton.Left)
        {
            _panning = false;
            ReleaseMouseCapture();
            e.Handled = true;
        }
    }
}