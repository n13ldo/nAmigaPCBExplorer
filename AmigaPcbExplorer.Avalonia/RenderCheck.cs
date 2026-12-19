using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;

namespace AmigaPcbExplorer;

static class RenderCheck
{
    public static void Run(string dir, string output, double rotationDeg = 0)
    {
        if (dir == null) throw new DirectoryNotFoundException("Board data folder not found.");
        // Exercise compiled XAML and event wiring as well as vector rendering.
        var window = new MainWindow();
        window.Show();
        window.Measure(new Size(1350, 850));
        window.Arrange(new Rect(0, 0, 1350, 850));
        var board = BoardLoader.Load(dir, BoardLoader.LoadIndex(dir)[0]);
        if (board.Pins.Count == 0 || board.WorldBox.Width <= 0 || board.NetTraceCount <= 0)
            throw new Exception("Board geometry or netlist is empty.");
        var pin = board.Pins.First(p => !p.OffBoard);
        var hit = BoardLoader.HitPin(board, pin.Xm, pin.Ym, 0.01);
        if (hit == null) throw new Exception("Pin hit detection failed.");
        var canvas = window.FindControl<BoardCanvas>("canvas");
        canvas.Board = board;
        foreach (var layer in board.Layers.Where(l => l.Name is "TOP" or "BOT" or "SST" or "DRL"))
            canvas.VisibleLayers.Add(layer.Name);
        canvas.Fit();
        if (rotationDeg != 0) canvas.RotateView(rotationDeg);
        Avalonia.Threading.Dispatcher.UIThread.RunJobs();
        using var bitmap = new RenderTargetBitmap(new PixelSize(1350, 850), new Vector(96, 96));
        bitmap.Render(window);
        bitmap.Save(output);
        window.Close();
        Console.WriteLine($"Rendered {board.Name} to {output}; XAML and pin hit detection passed.");
    }
}
