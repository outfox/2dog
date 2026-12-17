using Godot;

namespace twodog.Repl;

/// <summary>A scratch viewport with its own 2D and 3D worlds, beside the running game.</summary>
public sealed class ReplWorld(Engine owner, string name) : IDisposable
{
    /// <summary>Creates a lazy default scratch world.</summary>
    public ReplWorld(Engine owner) : this(owner, "default") { }
    /// <summary>The world name within its session.</summary>
    public string Name { get; } = name;
    internal string? Session { get; init; }
    private Window? window;
    private Node? current;

    /// <summary>The scratch window/viewport, or null before it is opened.</summary>
    public Window? Viewport { get { _ = owner.Tree; return GodotObject.IsInstanceValid(window) ? window : null; } }
    /// <summary>The scratch scene root. The game's SceneTree.CurrentScene is unchanged.</summary>
    public Node? Scene { get { _ = owner.Tree; return GodotObject.IsInstanceValid(current) ? current : null; } }

    /// <summary>Loads a scene in the scratch viewport. Calls and scene code run on Godot's owner thread.</summary>
    public Node Open(string path) => Load(path, ResourceLoader.CacheMode.Reuse);

    /// <summary>Reads this scene again from disk and replaces only this instance, keeping its window.</summary>
    public Node Reload() => Scene?.SceneFilePath is { Length: > 0 } path
        ? Load(path, ResourceLoader.CacheMode.Ignore)
        : throw new InvalidOperationException("Open a scene file in this world before reloading it.");

    private Node Load(string path, ResourceLoader.CacheMode cache)
    {
        _ = owner.Tree;
        if (!ResourceLoader.Exists(path, "PackedScene"))
            throw new ArgumentException($"No PackedScene exists at '{path}'.", nameof(path));
        var packed = ResourceLoader.Load<PackedScene>(path, cacheMode: cache)
            ?? throw new ArgumentException($"Could not load a PackedScene from '{path}'.", nameof(path));
        var instance = packed.Instantiate() ?? throw new InvalidOperationException($"Could not instantiate '{path}'.");
        instance.SceneFilePath = path;
        return Replace(instance);
    }

    /// <summary>Opens an empty scratch scene, replacing any previous scratch scene.</summary>
    public Node Clear()
    {
        _ = owner.Tree;
        return Replace(new Node { Name = "Scratch" });
    }

    private Node Replace(Node scene)
    {
        var tree = owner.Tree;
        if (Viewport is null)
        {
            window = new Window
            {
                Visible = false, Name = Name == "default" ? "ReplWorld" : "ReplWorld_" + Name.ValidateNodeName(),
                Title = "2dog REPL - " + (Session is null ? Name : $"{Session} / {Name}"), Size = new Vector2I(960, 640),
                ForceNative = true, World2D = new World2D(), World3D = new World3D(),
            };
            window.CloseRequested += Close;
            tree.Root.AddChild(window, forceReadableName: true);
            // Headless fixtures still exercise the independent viewport and physics worlds.
            if (DisplayServer.GetName() != "headless") window.PopupCentered();
        }
        if (Scene is { } previous)
        {
            previous.GetParent()?.RemoveChild(previous);
            previous.QueueFree();
        }
        current = scene;
        window!.AddChild(scene);
        return scene;
    }

    /// <summary>Closes only the scratch window, leaving the game and REPL running.</summary>
    public void Close()
    {
        if (Viewport is not { } viewport) return;
        viewport.CloseRequested -= Close;
        viewport.GetParent()?.RemoveChild(viewport);
        viewport.QueueFree();
        window = null;
        current = null;
    }

    public void Dispose() => Close();
}
