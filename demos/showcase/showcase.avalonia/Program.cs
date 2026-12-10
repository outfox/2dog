using Avalonia;

namespace showcase;

internal static class Program
{
    // Godot's display server expects the same STA main thread godot.exe uses;
    // Avalonia's Win32 backend wants STA as well.
    [STAThread]
    public static void Main(string[] args)
    {
        const string scheme = "twodog-showcase-avalonia";
        if (args is ["--register-uri"] && OperatingSystem.IsWindows())
        {
            twodog.Engine.RegisterUriScheme(scheme, Environment.ProcessPath!);
            return;
        }
        twodog.Engine.UriOpened += uri => Console.WriteLine(uri.OriginalString);
        if (args is ["--open-uri", ..])
        {
            if (args.Length != 2 || !twodog.Engine.DispatchUri(scheme, args[1]))
                return;
            args = [];
        }

        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
    }

    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>()
        .UsePlatformDetect()
        .UseWaylandWithFallback()
        .WithInterFont()
        .LogToTrace();
}
