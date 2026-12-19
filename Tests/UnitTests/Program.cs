using AmigaPcbExplorer.Tests;

// Test runner. The tests themselves live in LoaderTests, ViewTests and
// SettingsTests; this file only runs them and reports the result.
namespace AmigaPcbExplorer.Tests;

public static class Program
{
    [System.STAThread] // WPF types (BoardCanvas) require an STA thread.
    public static int Main()
    {
        LoaderTests.Run();
        ViewTests.Run();
        SettingsTests.Run();

        Console.WriteLine($"\n{T.Passed} passed, {T.Failed} failed.");
        if (T.Failed > 0)
        {
            Console.WriteLine("Failing tests: " + string.Join(", ", T.Failures));
            return 1;
        }
        Console.WriteLine("All unit tests passed.");
        return 0;
    }
}