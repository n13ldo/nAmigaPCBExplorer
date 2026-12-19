using System.Collections.ObjectModel;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace AmigaPcbExplorer.ViewModels;

// All application logic lives here: board loading, selection, highlight groups,
// search, theme and rotation. The window code-behind keeps only window chrome
// and wires the view-model's events to the canvas; XAML binds the controls.
public class MainWindowViewModel : ObservableObject
{
    public ObservableCollection<BoardSummary> Boards { get; } = new();

    BoardSummary _selectedBoard;
    public BoardSummary SelectedBoard
    {
        get => _selectedBoard;
        set { if (Set(ref _selectedBoard, value)) _ = LoadBoardAsync(value); }
    }

    Board _board;
    public Board Board { get => _board; private set => Set(ref _board, value); }

    bool _showLabels = Theme.Labels;
    public bool ShowLabels
    {
        get => _showLabels;
        set { if (Set(ref _showLabels, value)) { Theme.Labels = value; Theme.Save(); } }
    }

    bool _showBoxes = Theme.Boxes;
    public bool ShowBoxes
    {
        get => _showBoxes;
        set { if (Set(ref _showBoxes, value)) { Theme.Boxes = value; Theme.Save(); } }
    }

    List<string> _visibleLayers = new();
    public List<string> VisibleLayers { get => _visibleLayers; set => Set(ref _visibleLayers, value); }

    List<HighlightGroup> _highlightGroups = new();
    public List<HighlightGroup> HighlightGroups { get => _highlightGroups; set => Set(ref _highlightGroups, value); }

    public ObservableCollection<LayerVm> Layers { get; } = new();

    string _statusText = "Loading board index…";
    public string StatusText { get => _statusText; set => Set(ref _statusText, value); }

    string _boardInfoText = "(select a board)";
    public string BoardInfoText { get => _boardInfoText; set => Set(ref _boardInfoText, value); }

    string _selectionText = "(none)";
    public string SelectionText { get => _selectionText; set => Set(ref _selectionText, value); }

    string _searchQuery = "";
    public string SearchQuery { get => _searchQuery; set => Set(ref _searchQuery, value); }

    public string ThemeGlyph => Theme.Dark ? "☀" : "☾";
    public string ThemeToolTip => Theme.Dark ? "Switch to light theme" : "Switch to dark theme";

    public string VersionText
    {
        get
        {
            var v = Assembly.GetExecutingAssembly().GetName().Version;
            return v != null ? v.ToString(3) : "";
        }
    }

    // View hooks: the window owns the canvas and chrome, the view model stays
    // free of UI types it cannot bind to. The view subscribes and applies.
    public event Action BoardLoaded;               // fit the freshly loaded board
    public event Action ThemeChanged;              // repaint the canvas in the new theme
    public event Action<int> RotateRequested;      // degrees, positive clockwise on screen
    public event Action FitRequested;
    public event Action ClearSelectionRequested;
    public event Action<Rect> FocusRequested;      // world mm rect to centre on
    public event Action<PartPin> SearchSelectedPin;

    string _dataDir;
    public void SetDataDir(string dir) => _dataDir = dir;

    int _paletteIndex;
    int _rotationDeg;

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

    public ICommand ToggleThemeCommand { get; }
    public ICommand FitCommand { get; }
    public ICommand RotateLeftCommand { get; }
    public ICommand RotateRightCommand { get; }
    public ICommand ClearCommand { get; }
    public ICommand SearchCommand { get; }

    public MainWindowViewModel()
    {
        ToggleThemeCommand = new RelayCommand(_ => ToggleTheme());
        FitCommand = new RelayCommand(_ => FitRequested?.Invoke());
        RotateLeftCommand = new RelayCommand(_ => Rotate(-90));
        RotateRightCommand = new RelayCommand(_ => Rotate(90));
        ClearCommand = new RelayCommand(_ => Clear());
        SearchCommand = new RelayCommand(_ => Search());
    }

    // ------------------------------------------------------------ loading

    public async Task InitializeAsync(string dataDir)
    {
        _dataDir = dataDir;
        StatusText = "Loading board index…";
        try
        {
            var boards = await Task.Run(() => BoardLoader.LoadIndex(dataDir));
            Boards.Clear();
            foreach (var b in boards
                .OrderBy(b => b.Group, StringComparer.OrdinalIgnoreCase)
                .ThenBy(b => b.Name, StringComparer.OrdinalIgnoreCase))
                Boards.Add(b);
            StatusText = $"{boards.Count} boards from {(dataDir ?? "embedded data")} — local only, no network.";
        }
        catch (Exception ex)
        {
            StatusText = "Error loading index: " + ex.Message;
        }
    }

    async Task LoadBoardAsync(BoardSummary summary)
    {
        if (summary == null) return;

        StatusText = $"Loading {summary.Name}…";
        try
        {
            var dir = _dataDir;
            var board = await Task.Run(() => BoardLoader.Load(dir, summary));
            Board = board;

            _paletteIndex = 0;
            _rotationDeg = 0;
            HighlightGroups = new List<HighlightGroup>();
            SelectionText = "(none)";

            Layers.Clear();
            foreach (var layer in board.Layers)
            {
                var vm = new LayerVm
                {
                    Name = layer.Name,
                    Color = layer.Color,
                    Brush = new SolidColorBrush(layer.Color),
                    // Default-visible layers match the viewer the app replaces.
                    IsVisible = layer.Name is "TOP" or "BOT" or "SST" or "DRL"
                };
                vm.PropertyChanged += (_, e) =>
                {
                    if (e.PropertyName == nameof(LayerVm.IsVisible)) SyncVisibleLayers();
                };
                Layers.Add(vm);
            }
            SyncVisibleLayers();

            BoardInfoText =
                $"{board.Name}\n\n{board.Info}\n\n" +
                $"Parts: {board.Parts.Count} · Pins: {board.Pins.Count}\n" +
                $"Alignment offset: ({board.Ox:F2}, {board.Oy:F2}) mm\n" +
                $"Pins on copper: {board.OnPadPercent:F1}%\n\n" +
                "Board data: Chris (Scrat), Amiga PCB Explorer — CC BY-SA 4.0.";

            StatusText = $"Loaded {board.Name} from {(dir ?? "embedded data")} — offline.";
            BoardLoaded?.Invoke();
        }
        catch (Exception ex)
        {
            StatusText = "Error loading board: " + ex.Message;
        }
    }

    void SyncVisibleLayers() =>
        VisibleLayers = Layers.Where(l => l.IsVisible).Select(l => l.Name).ToList();

    // ------------------------------------------------------------ selection

    public void OnPinClicked(PartPin pin) => ShowSelection(pin);

    void ShowSelection(PartPin pin)
    {
        if (pin == null) { SelectionText = "(none)"; return; }

        string net = string.IsNullOrEmpty(pin.Netname) ? "(unnamed)" : pin.Netname;
        string node = NodeOf(pin) ?? "—";
        int count = NodeOf(pin) != null && _board.PinsByNode.TryGetValue(pin.Node, out var g)
            ? g.Count : 1;

        // Toggle the trace highlight for this pin's net: clicking the same net
        // again removes its group; a different net joins with the next colour.
        // The list is replaced so the canvas dependency property notifies.
        string highlightNote = "";
        string groupKey = NodeOf(pin);
        if (groupKey != null)
        {
            var groups = HighlightGroups.ToList();
            var existing = groups.Find(gr => gr.Net == groupKey);
            if (existing != null)
            {
                groups.Remove(existing);
                highlightNote = " (highlight off)";
            }
            else
            {
                groups.Add(new HighlightGroup(groupKey, Palette[_paletteIndex % Palette.Length]));
                _paletteIndex++;
                highlightNote = $" (traces highlighted, {groups.Count} group(s))";
            }
            HighlightGroups = groups;
        }

        SelectionText =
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

    void Clear()
    {
        HighlightGroups = new List<HighlightGroup>();
        SelectionText = "(none)";
        StatusText = "Highlights cleared.";
        ClearSelectionRequested?.Invoke();
    }

    // ------------------------------------------------------------ commands

    void Rotate(int deltaDeg)
    {
        _rotationDeg = ((_rotationDeg + deltaDeg) % 360 + 360) % 360;
        RotateRequested?.Invoke(deltaDeg);
        StatusText = $"View rotated {Math.Abs(deltaDeg)}° {(deltaDeg < 0 ? "left" : "right")} ({_rotationDeg:F0}°).";
    }

    void ToggleTheme()
    {
        Theme.Toggle();
        Raise(nameof(ThemeGlyph));
        Raise(nameof(ThemeToolTip));
        ThemeChanged?.Invoke();
        StatusText = Theme.Dark ? "Dark theme." : "Light theme.";
    }

    void Search()
    {
        if (Board == null) return;
        var q = (SearchQuery ?? "").Trim();
        if (q.Length == 0) return;

        static string Norm(string s) =>
            (s ?? "").Trim().TrimStart('X', 'x').ToUpperInvariant();

        var part = Board.Parts.FirstOrDefault(p =>
            Norm(p.Comp) == Norm(q) || p.Comp.Equals(q, StringComparison.OrdinalIgnoreCase));

        if (part != null && part.Pins.Count > 0)
        {
            var rect = PinsRect(part.Pins);
            FocusRequested?.Invoke(rect);
            SearchSelectedPin?.Invoke(part.Pins[0]);
            ShowSelection(part.Pins[0]);
            StatusText = $"Found part {part.Comp} ({part.Pins.Count} pins).";
            return;
        }

        var matches = Board.Pins.Where(p =>
            (!string.IsNullOrEmpty(p.Netname) && p.Netname.Contains(q, StringComparison.OrdinalIgnoreCase)) ||
            (!string.IsNullOrEmpty(p.Node) && p.Node == q)).ToList();

        if (matches.Count > 0)
        {
            FocusRequested?.Invoke(PinsRect(matches));
            SearchSelectedPin?.Invoke(matches[0]);
            ShowSelection(matches[0]);
            StatusText = $"Found {matches.Count} pins for “{q}”.";
        }
        else
        {
            StatusText = $"No part or net matches “{q}”.";
        }
    }

    // ------------------------------------------------------------ helpers

    public static string NodeOf(PartPin pin) =>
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
}