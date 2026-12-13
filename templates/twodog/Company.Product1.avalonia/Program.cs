using Avalonia;

internal static class Program
{
    // Godot's display server needs the same STA main thread godot.exe uses; Avalonia's
    // Win32 backend expects STA as well.
    [STAThread]
    private static void Main(string[] args)
    {
        twodog.Engine.UriOpened += uri => Console.WriteLine(uri.OriginalString);
        if (!twodog.Engine.PrepareUriStartup("twodog-TPLURINAME-avalonia", ref args, registerOnStartup: true))
            return;

        AppBuilder.Configure<App>()
            .UsePlatformDetect()
            // Native Wayland backend (experimental, not part of UsePlatformDetect); falls
            // back to X11 where Wayland is unavailable. No effect on Windows/macOS.
            .UseWaylandWithFallback()
            .StartWithClassicDesktopLifetime(args);
    }
}
