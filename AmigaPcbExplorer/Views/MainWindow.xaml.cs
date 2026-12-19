using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using AmigaPcbExplorer.ViewModels;

// Thin code-behind: window chrome (borderless title bar, min/max/close,
// maximise clamping) plus the glue that connects the view model's events to
// the canvas. All application logic lives in MainWindowViewModel.
namespace AmigaPcbExplorer.Views;

public partial class MainWindow : Window
{
    MainWindowViewModel Vm => (MainWindowViewModel)DataContext;

    public MainWindow()
    {
        InitializeComponent();

        // Canvas interaction -> view model.
        canvas.PinClicked += pin => Vm.OnPinClicked(pin);
        canvas.PinHovered += pin =>
            canvas.ToolTip = pin == null ? null :
                $"{pin.Ref} pin {pin.PinNo}{(string.IsNullOrEmpty(pin.Netname) ? "" : " — " + pin.Netname)}";

        // View model -> canvas / view.
        Vm.BoardLoaded += () => canvas.Fit();
        Vm.ThemeChanged += () => canvas.InvalidateVisual();
        Vm.RotateRequested += delta => canvas.RotateView(delta);
        Vm.FitRequested += () => canvas.Fit();
        Vm.ClearSelectionRequested += () =>
        {
            canvas.SelectedPin = null;
            canvas.HighlightNode = null;
            canvas.InvalidateVisual();
        };
        Vm.FocusRequested += rect => canvas.FocusRect(rect);
        Vm.SearchSelectedPin += pin =>
        {
            canvas.SelectedPin = pin;
            canvas.HighlightNode = MainWindowViewModel.NodeOf(pin);
            canvas.InvalidateVisual();
        };
    }

    // ------------------------------------------------------------ title bar / window chrome

    void BtnMin_Click(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    void BtnMax_Click(object sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    void BtnClose_Click(object sender, RoutedEventArgs e) => Close();

    void TitleBar_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2) BtnMax_Click(sender, e);
    }

    protected override void OnStateChanged(EventArgs e)
    {
        base.OnStateChanged(e);
        btnMax.Content = WindowState == WindowState.Maximized ? "\uE923" : "\uE922";
    }

    // Keep a maximised borderless window off the taskbar.
    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var source = HwndSource.FromHwnd(new WindowInteropHelper(this).Handle);
        source?.AddHook(WndProc);
    }

    static IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        const int WM_GETMINMAXINFO = 0x0024;
        if (msg == WM_GETMINMAXINFO)
        {
            var info = Marshal.PtrToStructure<MINMAXINFO>(lParam);
            IntPtr monitor = MonitorFromWindow(hwnd, 2 /* nearest monitor */);
            if (monitor != IntPtr.Zero)
            {
                var rc = new RECT();
                GetMonitorInfo(monitor, ref rc);
                info.PtMaxTrackSize.X = rc.Right - rc.Left;
                info.PtMaxTrackSize.Y = rc.Bottom - rc.Top;
                Marshal.StructureToPtr(info, lParam, false);
            }
            handled = true;
        }
        return IntPtr.Zero;
    }

    [StructLayout(LayoutKind.Sequential)]
    struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)]
    struct POINTL { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)]
    struct MINMAXINFO
    {
        public POINTL PtReserved;
        public POINTL PtMaxSize;
        public POINTL PtMaxTrackSize;
        public POINTL PtMinTrackSize;
        public POINTL PtMinSize;
    }

    [DllImport("user32.dll")]
    static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);
    [DllImport("user32.dll")]
    static extern bool GetMonitorInfo(IntPtr hMonitor, ref RECT info);

    // ------------------------------------------------------------ startup

    async void Window_Loaded(object sender, RoutedEventArgs e)
    {
        var dir = DataDirs.Resolve(null);
        if (dir == null && !EmbeddedData.Available)
        {
            var dlg = new Microsoft.Win32.OpenFolderDialog
            {
                Title = "Choose the amigapcb-data folder (the forked copy)"
            };
            if (dlg.ShowDialog() == true)
            {
                dir = dlg.FolderName;
                DataDirs.Save(dir);
            }
            else
            {
                Vm.StatusText = "No data folder found — start with a folder path as argument, or pick one.";
                return;
            }
        }

        // dir == null means the data embedded in the exe is used.
        await Vm.InitializeAsync(dir);
    }
}