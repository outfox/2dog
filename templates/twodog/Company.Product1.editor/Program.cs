using Engine = twodog.Engine;

internal static class Program
{
    // STA matches how godot.exe runs its main thread on Windows: OLE (drag & drop,
    // IME, native dialogs) fails to initialize on the MTA thread .NET uses by default.
    // No effect on Linux/macOS.
    [STAThread]
    private static int Main(string[] args)
    {
        // Use --build-on-save for assembly reloads only, or --no-hot-reload for manual builds.
        var project = Path.Combine(Engine.ResolveProjectDir(), "TPLRAWNAME.editor");
        return twodog.EditorHotReload.Run(args, project, RunEditor, watchByDefault: true);
    }

    private static void RunEditor(string[] args)
    {
        // Always the editor, unless Godot's arguments (those before "--") pick a mode themselves.
        // --editor-pid marks the relaunch behind the editor's Play button, which runs the game.
        if (!args.TakeWhile(a => a != "--")
                .Any(a => a is "-e" or "--editor" or "-p" or "--project-manager" or "--editor-pid"))
            args = ["--editor", .. args];

        using var engine = new Engine("TPLRAWNAME", args: args)
        {
            // Where the editor's Build button writes the game, so rebuilds reload changed scripts.
            ProjectAssemblyDir = Path.Combine(Engine.ResolveProjectDir(), ".godot", "mono", "temp", "bin", "Debug"),
        };
        engine.Start();

        // Update() returns false when the editor closes.
        while (engine.Update())
        {
        }
    }
}
