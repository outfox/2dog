using Godot;

namespace twodog.Repl;

/// <summary>A session's named scratch worlds. Access on Godot's owner thread.</summary>
public sealed class ReplWorlds(Engine owner) : IDisposable
{
    private readonly Dictionary<string, ReplWorld> named = new(StringComparer.Ordinal);
    internal string? Session { get; init; }
    /// <summary>Names of this session's worlds.</summary>
    public string[] Names { get { _ = owner.Tree; return named.Keys.ToArray(); } }
    /// <summary>Gets an existing named world.</summary>
    public ReplWorld this[string name] { get { _ = owner.Tree; return named[name]; } }
    /// <summary>Creates a named world, optionally loading a scene. Names are unique within the session.</summary>
    public ReplWorld Add(string name, string? path = null)
    {
        _ = owner.Tree;
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (named.ContainsKey(name)) throw new ArgumentException($"World '{name}' already exists.", nameof(name));
        var world = new ReplWorld(owner, name) { Session = Session };
        try
        {
            if (path is null) world.Clear(); else world.Open(path);
            named.Add(name, world);
            return world;
        }
        catch { world.Dispose(); throw; }
    }
    internal ReplWorld Default()
    {
        var world = new ReplWorld(owner) { Session = Session };
        named.Add("default", world);
        return world;
    }

    /// <summary>Opens two instances beside each other on the game window's screen.</summary>
    public void Compare(string path, string left = "left", string right = "right")
    {
        var first = Add(left, path);
        ReplWorld second;
        try { second = Add(right, path); }
        catch { Remove(left); throw; }
        if (DisplayServer.GetName() == "headless") return;
        var screen = DisplayServer.ScreenGetUsableRect(owner.Tree.Root.CurrentScreen);
        var a = first.Viewport!;
        var b = second.Viewport!;
        var half = new Vector2I(screen.Size.X / 2, screen.Size.Y);
        var border = a.GetSizeWithDecorations() - a.Size;
        var size = (half - border).Min(new Vector2I(960, 640)).Max(Vector2I.One);
        a.Size = b.Size = size;
        var origin = screen.GetCenter() - new Vector2I(size.X + border.X, (size.Y + border.Y) / 2);
        a.Position = origin + (a.Position - a.GetPositionWithDecorations());
        b.Position = origin + new Vector2I(size.X + border.X, 0) + (b.Position - b.GetPositionWithDecorations());
    }
    /// <summary>Closes and removes a named world. The default world remains available through world.</summary>
    public bool Remove(string name)
    {
        _ = owner.Tree;
        if (name == "default") throw new ArgumentException("Close or clear the default world with world.Close() or world.Clear().", nameof(name));
        if (!named.Remove(name, out var world)) return false;
        world.Dispose();
        return true;
    }
    public void Dispose()
    {
        foreach (var world in named.Values) world.Dispose();
        named.Clear();
    }
}
