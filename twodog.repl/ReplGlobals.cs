using Godot;

namespace twodog.Repl;

/// <summary>Live objects available by name in every submission. Access them on the Godot thread.</summary>
public sealed class ReplGlobals
{
    private readonly Engine owner;
    public ReplGlobals(Engine owner) : this(owner, null) { }
    internal ReplGlobals(Engine owner, string? session)
    {
        this.owner = owner;
        worlds = new ReplWorlds(owner) { Session = session };
        world = worlds.Default();
    }
    /// <summary>The engine owned by this host.</summary>
    public Engine engine => owner;
    /// <summary>The running scene tree.</summary>
    public SceneTree tree => owner.Tree;
    /// <summary>The root viewport.</summary>
    public Window root => tree.Root;
    /// <summary>The current scene, if one is loaded.</summary>
    public Node? scene => tree.CurrentScene;
    private Node? currentNode;
    /// <summary>The selected node (cd), falling back to root if it leaves the tree. Access on the Godot thread.</summary>
    public Node here
    {
        get
        {
            if (currentNode is { } node && GodotObject.IsInstanceValid(node) && !node.IsQueuedForDeletion() && node.IsInsideTree() && node.GetTree() == tree)
                return node;
            currentNode = null;
            return root;
        }
    }
    internal void SelectNode(Node node) => currentNode = node;
    /// <summary>An isolated scratch viewport beside the game. All calls belong on Godot's thread.</summary>
    public ReplWorld world { get; }
    /// <summary>This session's named scratch viewports, including its default world.</summary>
    public ReplWorlds worlds { get; }
    /// <summary>Cooperative cancellation for the current submission (Ctrl+C).</summary>
    public CancellationToken ct { get; internal set; }

    /// <summary>Refreshes a cached resource in place. GDScript reloads keep existing instances' state.</summary>
    public Resource reload(string path)
    {
        _ = tree;
        if (path.EndsWith(".cs", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Run the REPL under dotnet watch for C# hot reload.", nameof(path));
        if (!ResourceLoader.Exists(path)) throw new ArgumentException($"No resource exists at '{path}'.", nameof(path));
        if (path.EndsWith(".gd", StringComparison.OrdinalIgnoreCase))
        {
            var script = ResourceLoader.Load<GDScript>(path) ?? throw new IOException($"Could not load '{path}'.");
            using var file = Godot.FileAccess.Open(path, Godot.FileAccess.ModeFlags.Read)
                ?? throw new IOException($"Could not read '{path}'.");
            var previous = script.SourceCode;
            script.SourceCode = file.GetAsText();
            var error = script.Reload(keepState: true);
            if (error == Error.Ok) return script;
            script.SourceCode = previous;
            script.Reload(keepState: true);
            throw new InvalidOperationException($"Could not reload '{path}': {error}.");
        }
        return ResourceLoader.Load(path, cacheMode: ResourceLoader.CacheMode.ReplaceDeep)
            ?? throw new IOException($"Could not reload '{path}'.");
    }

    /// <summary>Saves the next rendered frame as a PNG, or a sequence of numbered PNGs in a directory.</summary>
    public async Task<string> capture(Viewport viewport, string path, int frames = 1)
    {
        _ = tree;
        ArgumentOutOfRangeException.ThrowIfLessThan(frames, 1);
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        if (DisplayServer.GetName() == "headless") throw new InvalidOperationException("Capture needs a windowed host.");
        var token = ct;
        var destination = Path.GetFullPath(ProjectSettings.GlobalizePath(path));
        Directory.CreateDirectory(frames == 1 ? Path.GetDirectoryName(destination)! : destination);
        for (var i = 0; i < frames; i++)
        {
            token.ThrowIfCancellationRequested();
            var drawn = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            void Ready() => drawn.TrySetResult();
            RenderingServer.FramePostDraw += Ready;
            try { await drawn.Task.WaitAsync(token); }
            finally { RenderingServer.FramePostDraw -= Ready; }
            if (!GodotObject.IsInstanceValid(viewport) || !viewport.IsInsideTree())
                throw new InvalidOperationException("The capture viewport has closed.");
            using var image = viewport.GetTexture().GetImage();
            var file = frames == 1 ? destination : Path.Combine(destination, $"{i:D6}.png");
            var error = image.SavePng(file);
            if (error != Error.Ok) throw new IOException($"Could not save '{file}': {error}.");
        }
        return destination;
    }
}
