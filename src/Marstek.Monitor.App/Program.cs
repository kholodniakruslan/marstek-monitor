using Avalonia;
using Velopack;

namespace Marstek.Monitor.App;

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        // Must run first: handles the installer and updater hooks of Velopack and exits early when needed.
        VelopackApp.Build().Run();

        if (args.Contains("--version"))
        {
            Console.WriteLine(Services.AppVersion.Current);
            return 0;
        }
        if (args.Contains("--console")) return ConsoleRunner.RunAsync(args).GetAwaiter().GetResult();
        return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<App>().UsePlatformDetect().LogToTrace();
}
