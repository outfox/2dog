using System;
using System.ComponentModel;
using Godot;

namespace showcase;

/// <summary>A light that pulses or blinks; a tour of editor docs for C# exports.</summary>
/// <remarks>
/// Run <c>showcase.editor</c> and hover this node's properties in the inspector. Their tooltips come from XML docs,
/// <see cref="DescriptionAttribute"/> and the project's own <see cref="TooltipAttribute"/>.
/// <para>Press <b>F1</b> and search for <c>Beacon</c> to read this page in the editor's class reference.</para>
/// </remarks>
/// <seealso href="https://docs.godotengine.org/en/stable/tutorials/scripting/c_sharp/c_sharp_exports.html">C# exported properties</seealso>
[Tool]
public partial class Beacon : OmniLight3D
{
    /// <summary>Emitted each time a <see cref="Pulse.Blink"/> beacon turns on.</summary>
    /// <param name="count">Blinks since the beacon entered the tree.</param>
    [Signal] public delegate void BlinkedEventHandler(int count);

    /// <summary>How the light changes over one period.</summary>
    public enum Pulse
    {
        /// <summary>Constant brightness.</summary>
        Steady,
        /// <summary>A smooth wave between <see cref="MinEnergy"/> and full energy.</summary>
        Breathe,
        /// <summary>Hard on/off steps, emitting <see cref="Blinked"/> each time the light turns on.</summary>
        Blink,
    }

    /// <summary>Where blinks are reported.</summary>
    [Flags]
    public enum Reports
    {
        /// <summary>Print each blink to the output log.</summary>
        Log = 1,
        /// <summary>Emit <see cref="Blinked"/>.</summary>
        Signal = 2,
    }

    /// <summary>The pulse shape. <see cref="Pulse.Steady"/> ignores <see cref="Frequency"/>.</summary>
    [Export] public Pulse Mode { get; set; } = Pulse.Breathe;

    [Export, Description("Pulses per second.")]
    public float Frequency { get; set; } = 1.5f;

    /// <summary>Not shown: an attribute's description wins over the XML summary.</summary>
    /// <remarks>XML remarks are still appended, as here.</remarks>
    [Export(PropertyHint.Range, "0,1,0.05"), Tooltip("Lowest energy of a pulse, as a fraction of full energy.")]
    public float MinEnergy { get; set; } = 0.2f;

    /// <summary>Which outputs report a blink. The inspector shows one checkbox per flag.</summary>
    [Export] public Reports ReportTo { get; set; } = Reports.Signal;

    /// <summary>Color and energy, shared through a <see cref="BeaconStyle"/> resource.</summary>
    [ExportGroup("Style")]
    [Export] public BeaconStyle Style { get; set; }

    /// <summary>Seconds between blinks.</summary>
    /// <deprecated>Set <see cref="Frequency"/> instead.</deprecated>
    [ExportGroup("Legacy")]
    [Export] public float Interval { get; set; }

    /// <summary>Another beacon whose phase this one follows.</summary>
    /// <experimental>Phase sync may move to a shared clock node.</experimental>
    [Export] public NodePath SyncWith { get; set; } = new();

    /// <summary>Blinks once, in the editor too.</summary>
    [ExportToolButton("Blink now")]
    public Callable BlinkNow => Callable.From(Blink);

    private double _phase;
    private int _blinks;
    private bool _lit;

    public override void _Process(double delta)
    {
        // The editor shows the configured light; leave the scene file's values untouched there.
        if (Godot.Engine.IsEditorHint())
            return;
        if (Style is not null)
            LightColor = Style.Tint;
        _phase = (_phase + delta * Frequency) % 1.0;
        var energy = Mode switch
        {
            Pulse.Breathe => MinEnergy + (1 - MinEnergy) * (0.5 + 0.5 * Math.Sin(_phase * Math.Tau)),
            Pulse.Blink => _phase < 0.5 ? 1.0 : MinEnergy,
            _ => 1.0,
        };
        if (Mode == Pulse.Blink && (_phase < 0.5) != _lit)
        {
            _lit = !_lit;
            if (_lit) Blink();
        }
        LightEnergy = (float)energy * (Style?.Energy ?? 1f);
    }

    private void Blink()
    {
        _blinks++;
        if (ReportTo.HasFlag(Reports.Log))
            GD.Print($"Beacon {Name}: blink {_blinks}");
        if (ReportTo.HasFlag(Reports.Signal))
            EmitSignal(SignalName.Blinked, _blinks);
    }
}
