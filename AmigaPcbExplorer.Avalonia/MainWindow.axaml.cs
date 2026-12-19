using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Input;
using Avalonia.Markup.Xaml;
using Avalonia.Platform.Storage;
using Avalonia.Media;
using System.Runtime.InteropServices;
using System.Reflection;

namespace AmigaPcbExplorer;

public partial class MainWindow : Window
{
    string _dataDir;
    List<BoardSummary> _boards;
    Board _board;
    bool _loading;

    // Contrasting colours for highlighted trace groups; each new net gets the
    // next one in turn so overlapping selections stay distinguishable.
    static readonly Color[] Palette =
    {
        Color.FromRgb(0xFF, 0xD5, 0x4F),
        Color.FromRgb(0x00, 0xE5, 0xFF),
        Color.FromRgb(0xFF, 0x40, 0x81),
        Color.FromRgb(0x76, 0xFF, 0x03),
        Color.FromRgb(0xE0, 0x40, 0xFB),
        Color.FromRgb(0xFF, 0x6E, 0x40)
    };
    int _paletteIndex;

    public MainWindow()
    {
        InitializeComponent();
        var v = typeof(MainWindow).Assembly.GetName().Version;
        Title = $"nAmigaPCBExplorer {v?.ToString(3)}";
        canvas.PinClicked += pin => ShowSelection(pin);
        canvas.PinHovered += pin => ToolTip.SetTip(canvas, pin == null ? null :
            $"{pin.Ref} pin {pin.PinNo} — {pin.Netname}");
        if (!Program.Testing) Opened += Window_Loaded;
    }

    void InitializeComponent()
    {
        AvaloniaXamlLoader.Load(this);
        canvas = this.FindControl<BoardCanvas>("canvas");
        lstBoards = this.FindControl<ListBox>("lstBoards");
        pnlLayers = this.FindControl<StackPanel>("pnlLayers");
        chkLabels = this.FindControl<CheckBox>("chkLabels");
        chkBoxes = this.FindControl<CheckBox>("chkBoxes");
        txtSearch = this.FindControl<TextBox>("txtSearch");
        txtStatus = this.FindControl<TextBlock>("txtStatus");
        txtBoardInfo = this.FindControl<TextBlock>("txtBoardInfo");
        txtSel = this.FindControl<TextBlock>("txtSel");
    }
    BoardCanvas canvas;
    ListBox lstBoards;
    StackPanel pnlLayers;
    CheckBox chkLabels, chkBoxes;
    TextBox txtSearch;
    TextBlock txtStatus, txtBoardInfo, txtSel;
    void BtnTheme_Click(object sender, RoutedEventArgs e) { AmigaPcbExplorer.Theme.Toggle(); canvas.InvalidateVisual(); }

    async void Window_Loaded(object sender, EventArgs e)
    {
        var dir = DataDirs.Resolve(Program.DataArgument);
        if (dir == null)
        {
            var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
            { Title = "Choose the amigapcb-data folder", AllowMultiple = false });
            if (folders.Count > 0 && folders[0].TryGetLocalPath() is string chosen)
            {
                dir = chosen;
                DataDirs.Save(dir);
            }
            else
            {
                txtStatus.Text = "No data folder found — start with a folder path as argument, or pick one.";
                return;
            }
        }

        _dataDir = dir;
        txtStatus.Text = "Loading board index…";
        try
        {
            var boards = await System.Threading.Tasks.Task.Run(() => BoardLoader.LoadIndex(dir));
            _boards = boards;
            lstBoards.ItemsSource = boards
                .OrderBy(b => b.Group, StringComparer.OrdinalIgnoreCase)
                .ThenBy(b => b.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();
            txtStatus.Text = $"{boards.Count} boards from {dir} — local only, no network.";
        }
        catch (Exception ex)
        {
            txtStatus.Text = "Error loading index: " + ex.Message;
        }
    }

    async void Boards_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        var s = lstBoards.SelectedItem as BoardSummary;
        if (s == null || _loading || _dataDir == null) return;
        lstBoards.IsEnabled = false;

        _loading = true;
        txtStatus.Text = $"Loading {s.Name}…";
        try
        {
            var dir = _dataDir;
            var board = await Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(
                () => BoardLoader.Load(dir, s), Avalonia.Threading.DispatcherPriority.Background);
            _board = board;

            canvas.Board = board;
            canvas.SelectedPin = null;
            canvas.HighlightNode = null;
            canvas.HighlightGroups.Clear();
            canvas.ResetRotation();
            _paletteIndex = 0;
            canvas.VisibleLayers.Clear();
            BuildLayerPanel(board);
            canvas.ShowLabels = chkLabels.IsChecked == true;
            canvas.ShowBoxes = chkBoxes.IsChecked == true;
            canvas.Fit();

            txtBoardInfo.Text =
                $"{board.Name}\n\n{board.Info}\n\n" +
                $"Parts: {board.Parts.Count} · Pins: {board.Pins.Count}\n" +
                $"Alignment offset: ({board.Ox:F2}, {board.Oy:F2}) mm\n" +
                $"Pins on copper: {board.OnPadPercent:F1}%\n\n" +
                "Board data: Chris (Scrat), Amiga PCB Explorer — CC BY-SA 4.0.";

            txtSel.Text = "(none)";
            txtStatus.Text = $"Loaded {board.Name} from {_dataDir} — offline.";
        }
        catch (Exception ex)
        {
            txtStatus.Text = "Error loading board: " + ex.Message;
        }
        finally
        {
            _loading = false;
            lstBoards.IsEnabled = true;
        }
    }

    void BuildLayerPanel(Board board)
    {
        pnlLayers.Children.Clear();
        foreach (var layer in board.Layers)
        {
            var cb = new CheckBox
            {
                Content = layer.Name,
                Foreground = new SolidColorBrush(layer.Color),
                Margin = new Thickness(0, 2, 0, 2)
            };
            // Attach handlers BEFORE IsChecked so the default-checked layers
            // seed canvas.VisibleLayers (setting IsChecked in the initializer
            // fires Checked before the handlers exist).
            cb.IsCheckedChanged += (s, e) => { if (cb.IsChecked == true) canvas.VisibleLayers.Add(layer.Name); else canvas.VisibleLayers.Remove(layer.Name); canvas.InvalidateVisual(); };
            
            cb.IsChecked = layer.Name is "TOP" or "BOT" or "SST" or "DRL";
            pnlLayers.Children.Add(cb);
        }
    }

    void Options_Changed(object sender, RoutedEventArgs e)
    {
        if (canvas == null) return;
        canvas.ShowLabels = chkLabels.IsChecked == true;
        canvas.ShowBoxes = chkBoxes.IsChecked == true;
        canvas.InvalidateVisual();
    }

    void Fit_Click(object sender, RoutedEventArgs e) => canvas.Fit();

    void RotateLeft_Click(object sender, RoutedEventArgs e) => canvas.RotateView(-90);

    void RotateRight_Click(object sender, RoutedEventArgs e) => canvas.RotateView(90);

    void Clear_Click(object sender, RoutedEventArgs e)
    {
        canvas.SelectedPin = null;
        canvas.HighlightNode = null;
        canvas.HighlightGroups.Clear();
        canvas.InvalidateVisual();
        txtSel.Text = "(none)";
        txtStatus.Text = "Highlights cleared.";
    }

    void Search_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) DoSearch();
    }

    void Search_Click(object sender, RoutedEventArgs e) => DoSearch();

    void DoSearch()
    {
        if (_board == null) return;
        var q = (txtSearch.Text ?? "").Trim();
        if (q.Length == 0) return;

        static string Norm(string s) =>
            (s ?? "").Trim().TrimStart('X', 'x').ToUpperInvariant();

        var part = _board.Parts.FirstOrDefault(p =>
            Norm(p.Comp) == Norm(q) || p.Comp.Equals(q, StringComparison.OrdinalIgnoreCase));

        if (part != null && part.Pins.Count > 0)
        {
            var rect = PinsRect(part.Pins);
            canvas.SelectedPin = part.Pins[0];
            canvas.HighlightNode = NodeOf(part.Pins[0]);
            canvas.FocusRect(rect);
            ShowSelection(part.Pins[0]);
            txtStatus.Text = $"Found part {part.Comp} ({part.Pins.Count} pins).";
            return;
        }

        var matches = _board.Pins.Where(p =>
            (!string.IsNullOrEmpty(p.Netname) && p.Netname.Contains(q, StringComparison.OrdinalIgnoreCase)) ||
            (!string.IsNullOrEmpty(p.Node) && p.Node == q)).ToList();

        if (matches.Count > 0)
        {
            canvas.SelectedPin = matches[0];
            canvas.HighlightNode = NodeOf(matches[0]);
            canvas.FocusRect(PinsRect(matches));
            ShowSelection(matches[0]);
            txtStatus.Text = $"Found {matches.Count} pins for “{q}”.";
        }
        else
        {
            txtStatus.Text = $"No part or net matches “{q}”.";
        }
    }

    static string NodeOf(PartPin pin) =>
        string.IsNullOrEmpty(pin.Node) || pin.Node == "0" ? null : pin.Node;

    static Rect PinsRect(IEnumerable<PartPin> pins)
    {
        double minX = double.MaxValue, minY = double.MaxValue, maxX = double.MinValue, maxY = double.MinValue;
        foreach (var p in pins)
        {
            if (p.Xm < minX) minX = p.Xm;
            if (p.Ym < minY) minY = p.Ym;
            if (p.Xm > maxX) maxX = p.Xm;
            if (p.Ym > maxY) maxY = p.Ym;
        }
        return new Rect(new Point(minX - 2, minY - 2), new Point(maxX + 2, maxY + 2));
    }

    void Canvas_PinClicked(PartPin pin) => ShowSelection(pin);

    void ShowSelection(PartPin pin)
    {
        if (pin == null) { txtSel.Text = "(none)"; return; }

        string net = string.IsNullOrEmpty(pin.Netname) ? "(unnamed)" : pin.Netname;
        string node = NodeOf(pin) ?? "—";
        int count = NodeOf(pin) != null && _board.PinsByNode.TryGetValue(pin.Node, out var g)
            ? g.Count : 1;

        // Toggle the trace highlight for this pin's net: clicking the same net
        // again removes its group; a different net joins with the next colour.
        string groupKey = NodeOf(pin);
        string highlightNote = "";
        if (groupKey != null)
        {
            var existing = canvas.HighlightGroups.Find(gr => gr.Net == groupKey);
            if (existing.Net != null)
            {
                canvas.HighlightGroups.Remove(existing);
                highlightNote = " (highlight off)";
            }
            else
            {
                canvas.HighlightGroups.Add((groupKey, Palette[_paletteIndex % Palette.Length]));
                _paletteIndex++;
                highlightNote = $" (traces highlighted, {canvas.HighlightGroups.Count} group(s))";
            }
            canvas.InvalidateVisual();
        }

        txtSel.Text =
            $"Ref:        {pin.Ref}\n" +
            $"Pin:        {pin.PinNo}\n" +
            $"Net:        {net}\n" +
            $"Node:       {node}\n" +
            $"Pins on net: {count}\n" +
            $"Through:    {(pin.Through ? "yes" : "no")}\n" +
            $"Side:       {pin.Side}\n" +
            $"Position:   {pin.Xm / 25.4:F4}, {pin.Ym / 25.4:F4} in" +
            highlightNote;
    }
}