using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace AmigaPcbExplorer.Views;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        Theme.Load();

        DispatcherUnhandledException += (s, args) =>
        {
            Log(args.Exception);
            args.Handled = true;
        };
        AppDomain.CurrentDomain.UnhandledException += (s, args) => Log(args.ExceptionObject as Exception);

        var args2 = e.Args;
        if (args2.Length > 0 && args2[0] == "--render")
        {
            var dir = args2.Length > 1 ? args2[1] : DataDirs.Resolve(null);
            var boardId = args2.Length > 2 ? args2[2] : "a1200r1d1";
            var outPath = args2.Length > 3 ? args2[3]
                : System.IO.Path.Combine(System.IO.Path.GetTempPath(), "amigapcb-render.png");
            double focusMm = args2.Length > 4 ? double.Parse(args2[4], System.Globalization.CultureInfo.InvariantCulture) : 0;
            var net = args2.Length > 5 ? args2[5] : null;
            try
            {
                RenderBoard(dir, boardId, outPath, focusMm, net);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("render failed: " + ex);
            }
            Shutdown();
            return;
        }

        if (args2.Length > 0 && args2[0] == "--selftest")
        {
            var dir = args2.Length > 1 ? args2[1] : DataDirs.Resolve(null);
            try
            {
                SelfTest.Run(dir);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("selftest failed: " + ex);
            }
            Shutdown();
            return;
        }

        var window = new MainWindow();
        window.Show();

        // First run on this PC: show the attribution popup once.
        if (!Theme.Seen)
        {
            var welcome = new WelcomeWindow();
            welcome.ShowDialog();
            Theme.MarkSeen();
        }
    }

    static void RenderBoard(string dir, string boardId, string outPath, double focusMm, string net = null)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var boards = BoardLoader.LoadIndex(dir);
        var summary = boards.FirstOrDefault(b => b.Id.Equals(boardId, StringComparison.OrdinalIgnoreCase));
        if (summary == null) throw new System.IO.IOException("no board named " + boardId);
        var board = BoardLoader.Load(dir, summary);
        sw.Stop();
        var loadMs = sw.ElapsedMilliseconds;

        var canvas = new BoardCanvas
        {
            Board = board,
            ShowLabels = true
        };
        canvas.VisibleLayers = new List<string> { "TOP", "BOT", "SST", "DRL" };
        if (!string.IsNullOrEmpty(net))
            canvas.HighlightGroups = new List<HighlightGroup>
            {
                new HighlightGroup(net, Color.FromRgb(0xFF, 0xD5, 0x4F))
            };
        canvas.Measure(new Size(1400, 800));
        canvas.Arrange(new Rect(0, 0, 1400, 800));
        canvas.UpdateLayout();
        canvas.Fit();
        if (focusMm > 0)
        {
            var wb = board.WorldBox;
            double h = focusMm * 800.0 / 1400.0;
            canvas.FocusRect(new Rect(
                wb.X + wb.Width / 2 - focusMm / 2,
                wb.Y + wb.Height / 2 - h / 2,
                focusMm, h));
        }

        var rtb = new RenderTargetBitmap(1400, 800, 96, 96, PixelFormats.Pbgra32);
        var dv = new DrawingVisual();
        sw.Restart();
        using (var dc = dv.RenderOpen())
            canvas.RenderFrame(dc);
        rtb.Render(dv);
        sw.Stop();

        Console.WriteLine($"timing: load {loadMs} ms, first frame {sw.ElapsedMilliseconds} ms");
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(rtb));
        using (var fs = System.IO.File.Create(outPath))
            encoder.Save(fs);
        Console.WriteLine($"wrote {outPath} ({board.Name})");
    }

    static void Log(Exception ex)
    {
        try
        {
            var path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "amigapcb-explorer-error.log");
            System.IO.File.AppendAllText(path, DateTime.Now + "\n" + ex + "\n\n");
        }
        catch { }
    }
}