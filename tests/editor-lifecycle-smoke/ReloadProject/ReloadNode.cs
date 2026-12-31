using Godot;

[Tool]
public partial class ReloadNode : Node2D, ISerializationListener
{
    [Export] public int Value { get; set; }
    [Export] public Resource Payload { get; set; }
    [Export] public Node Target { get; set; }

    public int Revision() => 1;
#nullable enable
    private int DrawRevision(string? label, bool enabled = false) => 1;
#nullable restore
    public int LastDrawn { get; private set; }
    public override void _Draw() => LastDrawn = DrawRevision(null);
    public void Increment() => Value++;
    public int Stored() => StoredLambda.Call();

    public void OnBeforeSerialize() => Name = "Serialized";

    public void OnAfterDeserialize()
    {
        if (Name == "Serialized")
            Name = "Restored";
    }
}

public partial class ReloadRef : RefCounted { }

public static class StoredLambda
{
    private static System.Func<int> _stored;
    public static int Call() => (_stored ??= () => 41)();
    public static int Replacement() => 42;
}

// A plain target cannot be serialized. Its native callable survives reload without a delegate.
public sealed class ReloadCallback
{
    private System.Threading.ManualResetEventSlim _entered;
    private System.Threading.ManualResetEventSlim _resume;

    public Variant Create(System.Threading.ManualResetEventSlim entered, System.Threading.ManualResetEventSlim resume)
    {
        _entered = entered;
        _resume = resume;
        return Variant.From(Callable.From<int, int>(Invoke));
    }

    private int Invoke(int value)
    {
        _entered.Set();
        return _resume.Wait(System.TimeSpan.FromSeconds(15)) ? value : -1;
    }
}
