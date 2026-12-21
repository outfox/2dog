using Godot;

[Tool]
public partial class ReloadNode : Node, ISerializationListener
{
    public void OnBeforeSerialize() => Name = "Serialized";

    public void OnAfterDeserialize()
    {
        if (Name == "Serialized")
            Name = "Restored";
    }
}

public partial class ReloadRef : RefCounted { }
