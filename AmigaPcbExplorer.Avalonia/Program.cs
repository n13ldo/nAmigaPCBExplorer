using Avalonia;
using Avalonia.Headless;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Themes.Fluent;

namespace AmigaPcbExplorer;

internal static class Program
{
    public static string DataArgument;
    public static bool Testing;

    [STAThread]
    public static int Main(string[] args)
    {
        try
        {
            if (args.Length > 0 && (args[0] == "--selftest" || args[0] == "--render"))
            {
                Testing = true;
                AppBuilder.Configure<App>().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false }).UseSkia()
                    .SetupWithoutStarting();
                var dir = DataDirs.Resolve(args.Length > 1 ? args[1] : null);
                if (args[0] == "--render")
                {
                    var outPath = args.Length > 2 ? args[2] : "amigapcb-render.png";
                    var rot = args.Length > 3 ? double.Parse(args[3]) : 0;
                    RenderCheck.Run(dir, outPath, rot);
                }
                else SelfTest.Run(dir);
                return 0;
            }
            DataArgument = args.FirstOrDefault();
            return BuildApp().StartWithClassicDesktopLifetime(args);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex);
            return 1;
        }
    }

    static AppBuilder BuildApp() => AppBuilder.Configure<App>()
        .UsePlatformDetect().WithInterFont().LogToTrace();
}

public class App : Application
{
    public override void Initialize()
    {
        Styles.Add(new FluentTheme());
        Theme.Load();
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            desktop.MainWindow = new MainWindow();
        base.OnFrameworkInitializationCompleted();
    }
}
