using Godot;

[Tool]
public partial class ReloadPlugin : EditorPlugin
{
    public int Notifications { get; set; }

    public override void _EnterTree() => EditorInterface.Singleton.GetSelection().SelectionChanged += OnSelection;
    public override void _ExitTree() => EditorInterface.Singleton.GetSelection().SelectionChanged -= OnSelection;
    private void OnSelection() => Notifications++;
}
