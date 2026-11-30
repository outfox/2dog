using Godot;

// Signal table source driven from outside Godot: the Blazor host relays every signal its ASP.NET Core server pushes to
// the page (showcase.blazor's SignalRelay). Its table row stays hidden until a host calls ShowRow, so hosts without a
// server do not list it.
namespace showcase;

[GlobalClass]
public partial class ServerSignal : Node
{
    /// <summary>The group of the table cells that belong to this source.</summary>
    public const string RowGroup = "server_signal_row";

    [Signal] public delegate void TickedEventHandler(int count);

    public void ShowRow() => GetTree().CallGroup(RowGroup, CanvasItem.MethodName.Show);

    public void Relay(int count) => EmitSignal(SignalName.Ticked, count);
}
