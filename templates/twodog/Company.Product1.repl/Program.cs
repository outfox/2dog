using twodog.Repl;

internal static class Program
{
    // Godot owns the process main thread (STA on Windows), also while the prompt is reading.
    [STAThread]
    private static int Main(string[] args)
    {
        twodog.Engine.UriOpened += uri => Console.WriteLine(uri.OriginalString);
        if (!twodog.Engine.PrepareUriStartup("twodog-TPLURINAME-repl", ref args, registerOnStartup: true))
            return 0;

        return ReplHost.Run(args,
            godotArgs => new twodog.Engine("TPLRAWNAME", args: godotArgs), System.Reflection.Assembly.Load("TPLRAWNAME"));
    }
}
