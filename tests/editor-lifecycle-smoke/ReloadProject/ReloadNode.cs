using Godot;

[Tool]
public partial class ReloadNode : Node2D, ISerializationListener
{
    [Export] public int Value { get; set; }
    [Export] public Resource Payload { get; set; }
    [Export] public Node Target { get; set; }

    public int Revision() => 1;
    public int LastDrawn { get; private set; }
    public override void _Draw() => LastDrawn = Revision();
    public void Increment() => Value++;

    public void OnBeforeSerialize() => Name = "Serialized";

    public void OnAfterDeserialize()
    {
        if (Name == "Serialized")
            Name = "Restored";
    }
}

public partial class ReloadRef : RefCounted { }
