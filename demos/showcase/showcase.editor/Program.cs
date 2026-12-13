using Godot;
using Engine = twodog.Engine;

namespace showcase;

// Opens the Godot editor on the showcase with the annotated Beacon selected: hover its properties in the inspector,
// or press F1 and search for "Beacon", to read the docs 2dog generated from annotations/Beacon.cs.
internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        // The console event runs on another thread; only signal the owner thread.
        var quitRequested = 0;
        ConsoleCancelEventHandler requestQuit = (_, e) =>
        {
            e.Cancel = true;
            Interlocked.Exchange(ref quitRequested, 1);
        };
        Console.CancelKeyPress += requestQuit;
        try
        {
            // Always the editor, unless Godot's arguments (those before "--") pick a mode themselves.
            // --editor-pid marks the relaunch behind the editor's Play button, which runs the game.
            string[] godotArgs = args.TakeWhile(a => a != "--")
                .Any(a => a is "-e" or "--editor" or "-p" or "--project-manager" or "--editor-pid")
                ? args
                : ["--editor", .. args];
            using var engine = new Engine("showcase", args: godotArgs)
            {
                // Where the editor's Build button writes the game, so rebuilds reload changed scripts and docs.
                ProjectAssemblyDir = Path.Combine(Engine.ResolveProjectDir(), ".godot", "mono", "temp", "bin", "Debug"),
            };
            engine.Start();
            // The project manager has no editor to tour (and no editor hint, so EditorInterface is out of reach).
            var tour = Godot.Engine.IsEditorHint()
                ? new AnnotationsTour(OS.GetCmdlineUserArgs().Contains("--2dog-smoke-markers"))
                : null;
            int? exitCode = null;
            while (engine.Update())
            {
                if (exitCode is null && tour?.Step() is { } finished)
                {
                    exitCode = finished;
                    engine.Tree.Quit(finished);
                }
                else if (Volatile.Read(ref quitRequested) != 0)
                {
                    engine.Tree.Quit();
                }
            }
            return exitCode ?? 0;
        }
        finally
        {
            Console.CancelKeyPress -= requestQuit;
        }
    }
}
