using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;

namespace AmigaPcbExplorer;

public class BoardCanvas : Control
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
    double _rotationDeg;  // view rotation about the canvas centre, degrees
    bool _panning;
    Point _panStart;

    public double RotationDeg => _rotationDeg;

    // Turn the view by delta degrees (positive = clockwise on screen).
    public void RotateView(double deltaDeg)
    {
        _rotationDeg = ((_rotationDeg + deltaDeg) % 360 + 360) % 360;
        InvalidateVisual();
    }

    public void ResetRotation()
    {
        _rotationDeg = 0;
        InvalidateVisual();
    }

    static readonly Typeface LabelTypeface = new(
        FontFamily.Default, FontStyle.Normal, FontWeight.SemiBold, FontStretch.Normal);

    public BoardCanvas()
    {
        Focusable = true;
        ClipToBounds = true;
    }

    // ------------------------------------------------------------ navigation

    public void Fit()
    {
        if (Board == null || Bounds.Width <= 0 || Bounds.Height <= 0) return;
        var b = Board.WorldBox;
        if (b.Width <= 0 || b.Height <= 0) return;
        _cx = b.X + b.Width / 2;
        _cy = b.Y + b.Height / 2;
        _panX = _panY = 0;
        // At 90/270 degrees the board's long axis becomes the screen's vertical
        // axis, so fit against the swapped extents.
        bool swap = _rotationDeg == 90 || _rotationDeg == 270;
        double bw = swap ? b.Height : b.Width;
        double bh = swap ? b.Width : b.Height;
        _zoom = Math.Min(Bounds.Width / bw, Bounds.Height / bh) * 0.94;
        InvalidateVisual();
    }

    public void FocusRect(Rect world)
    {
        if (Bounds.Width <= 0 || Bounds.Height <= 0) return;
        _cx = world.X + world.Width / 2;
        _cy = world.Y + world.Height / 2;
        _panX = _panY = 0;
        _zoom = Math.Min(
            Bounds.Width / Math.Max(world.Width, 6),
            Bounds.Height / Math.Max(world.Height, 6)) * 0.8;
        _zoom = Math.Clamp(_zoom, 2, 200);
        InvalidateVisual();
    }

    Matrix WorldMatrix()
    {
        // Row-vector convention: in M = A * B the point is transformed by A
        // first. World-to-screen is the affine base above; the optional view
        // rotation then wraps the result about the canvas centre.
        var m = new Matrix(_zoom, 0, 0, -_zoom,
            Bounds.Width / 2 + _panX - _cx * _zoom,
            Bounds.Height / 2 + _panY + _cy * _zoom);
        if (_rotationDeg != 0)
        {
            double hw = Bounds.Width / 2, hh = Bounds.Height / 2;
            // Avalonia's Matrix.CreateRotation takes radians.
            var r = Matrix.CreateTranslation(-hw, -hh)
                    * Matrix.CreateRotation(_rotationDeg * Math.PI / 180)
                    * Matrix.CreateTranslation(hw, hh);
            m = m * r;
        }
        return m;
    }

    // Positive degrees rotate clockwise on screen (y-down), matching the
    // rotation matrix applied by Matrix.CreateRotation.
    static void Rotate(double dx, double dy, double deg, out double rx, out double ry)
    {
        if (deg == 0) { rx = dx; ry = dy; return; }
        double rad = deg * Math.PI / 180;
        double c = Math.Cos(rad), s = Math.Sin(rad);
        rx = dx * c - dy * s;
        ry = dx * s + dy * c;
    }

    static void Unrotate(double dx, double dy, double deg, out double rx, out double ry)
    {
        if (deg == 0) { rx = dx; ry = dy; return; }
        double rad = deg * Math.PI / 180;
        double c = Math.Cos(rad), s = Math.Sin(rad);
        rx = dx * c + dy * s;
        ry = -dx * s + dy * c;
    }

    Point WorldFromScreen(Point p)
    {
        double dx = p.X - Bounds.Width / 2;
        double dy = p.Y - Bounds.Height / 2;
        Unrotate(dx, dy, _rotationDeg, out dx, out dy);
        dx -= _panX;
        dy -= _panY;
        return new Point(dx / _zoom + _cx, -dy / _zoom + _cy);
    }

    Point ScreenFromWorld(double wx, double wy)
    {
        double dx = (wx - _cx) * _zoom + _panX;
        double dy = -(wy - _cy) * _zoom + _panY;
        Rotate(dx, dy, _rotationDeg, out dx, out dy);
        return new Point(dx + Bounds.Width / 2, dy + Bounds.Height / 2);
    }

    // ------------------------------------------------------------ rendering

    public void RenderFrame(DrawingContext dc) => Render(dc);

    public override void Render(DrawingContext dc)
    {
        dc.DrawRectangle(new SolidColorBrush(AmigaPcbExplorer.Theme.CanvasBg), null,
            new Rect(0, 0, Bounds.Width, Bounds.Height));

        var b = Board;
        if (b == null || Bounds.Width <= 0 || Bounds.Height <= 0) return;

        using (dc.PushTransform(WorldMatrix()))
        {

        foreach (var layer in b.Layers)
        {
            if (!VisibleLayers.Contains(layer.Name)) continue;

            var brush = new SolidColorBrush(layer.Color);
            if (layer.IsMask) brush = new SolidColorBrush(Color.FromArgb(190, layer.Color.R, layer.Color.G, layer.Color.B));
            

            foreach (var (geometry, penMm) in layer.Strokes)
            {
                var pen = new Pen(brush, Math.Max(penMm, 0.75 / _zoom));
                
                dc.DrawGeometry(null, pen, geometry);
            }
            if (layer.Fill != null)
                dc.DrawGeometry(brush, null, layer.Fill);
        }

        // Highlighted trace groups, drawn over the copper in their own colour.
        foreach (var (net, color) in HighlightGroups)
        {
            var brush = new SolidColorBrush(color);
            var pen = new Pen(brush, Math.Max(1.2 / _zoom, 0.4));
            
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
                        ctx.BeginFigure(new Point(t.Pts[0].X, t.Pts[0].Y), false);
                        for (int i = 1; i < t.Pts.Count; i++)
                            ctx.LineTo(new Point(t.Pts[i].X, t.Pts[i].Y));
                        any = true;
                    }
                }
                if (!any) continue;
                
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
            
            double r = Math.Max(1.0, 4.0 / _zoom);
            var c = new Point(SelectedPin.Xm, SelectedPin.Ym);
            dc.DrawEllipse(null, pen, c, r, r);
            dc.DrawLine(pen, new Point(c.X - r * 2, c.Y), new Point(c.X + r * 2, c.Y));
            dc.DrawLine(pen, new Point(c.X, c.Y - r * 2), new Point(c.X, c.Y + r * 2));
        }

        // Part boxes.
        if (ShowBoxes)
        {
            var pen = new Pen(new SolidColorBrush(AmigaPcbExplorer.Theme.BoxFg), Math.Max(0.15, 0.8 / _zoom));
            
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

        }

        // Labels in screen space (never mirrored).
        if (ShowLabels && b.Parts.Count <= 800)
        {
            foreach (var part in b.Parts)
            {
                var sp = ScreenFromWorld(part.Xm, part.Ym);
                if (sp.X < -80 || sp.Y < -30 || sp.X > Bounds.Width + 80 || sp.Y > Bounds.Height + 30) continue;

                var shadowBrush = new SolidColorBrush(AmigaPcbExplorer.Theme.LabelShadow);
                var fillBrush = new SolidColorBrush(AmigaPcbExplorer.Theme.LabelFg);
                var ftShadow = new FormattedText(part.Comp,
                    System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                    LabelTypeface, 10, shadowBrush);
                var ft = new FormattedText(part.Comp,
                    System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                    LabelTypeface, 10, fillBrush);
                var pos = new Point(sp.X - ft.Width / 2, sp.Y - ft.Height - 3);
                dc.DrawText(ftShadow, new Point(pos.X + 1, pos.Y + 1));   // shadow
                dc.DrawText(ft, pos);
            }
        }
    }

    // ------------------------------------------------------------ interaction

    protected override void OnPointerWheelChanged(PointerWheelEventArgs e)
    {
        base.OnPointerWheelChanged(e);
        if (Board == null) return;

        // Keep the world point under the cursor pinned there while zooming,
        // solving the pan exactly so it stays correct under view rotation.
        var pos = e.GetPosition(this);
        var before = WorldFromScreen(pos);
        double factor = e.Delta.Y > 0 ? 1.2 : 1.0 / 1.2;
        _zoom = Math.Clamp(_zoom * factor, 0.05, 400);

        double rx = pos.X - Bounds.Width / 2;
        double ry = pos.Y - Bounds.Height / 2;
        Unrotate(rx, ry, _rotationDeg, out rx, out ry);
        _panX = rx - (before.X - _cx) * _zoom;
        _panY = ry + (before.Y - _cy) * _zoom;

        InvalidateVisual();
        e.Handled = true;
    }

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        base.OnPointerPressed(e);
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed || Board == null) return;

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
        e.Pointer.Capture(this);
        e.Handled = true;
    }

    protected override void OnPointerMoved(PointerEventArgs e)
    {
        base.OnPointerMoved(e);

        if (_panning)
        {
            var p = e.GetPosition(this);
            // Pan offsets are applied before the view rotation, so a screen-space
            // drag must be un-rotated to move the board under the cursor.
            Unrotate(p.X - _panStart.X, p.Y - _panStart.Y, _rotationDeg,
                     out var dx, out var dy);
            _panX += dx;
            _panY += dy;
            _panStart = p;
            InvalidateVisual();
            return;
        }

        if (Board == null) return;
        var w = WorldFromScreen(e.GetPosition(this));
        var pin = BoardLoader.HitPin(Board, w.X, w.Y, 10.0 / _zoom);
        Cursor = pin != null ? new Cursor(StandardCursorType.Hand) : new Cursor(StandardCursorType.Arrow);
        PinHovered?.Invoke(pin);
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        base.OnPointerReleased(e);
        if (_panning && e.InitialPressMouseButton == MouseButton.Left)
        {
            _panning = false;
            e.Pointer.Capture(null);
            e.Handled = true;
        }
    }
}