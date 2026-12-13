using Godot;

namespace showcase;

/// <summary>The look of a <see cref="Beacon"/>, shareable between beacons as a resource.</summary>
/// <remarks>
/// A <c>[GlobalClass]</c>, so Godot names its class reference page and inspector tooltips after the class. The
/// <see cref="Beacon"/> script has no class name, so its page is named after its path.
/// </remarks>
// A tool script like Beacon: the editor otherwise loads it as a plain Resource, which Beacon.Style cannot hold.
[Tool]
[GlobalClass]
public partial class BeaconStyle : Resource
{
    /// <summary>Light color at full energy.</summary>
    [Export] public Color Tint { get; set; } = new(1f, 0.6f, 0.2f);

    /// <summary>Energy multiplier, applied on top of the pulse.</summary>
    /// <value><c>1</c> keeps the light's own energy.</value>
    [Export(PropertyHint.Range, "0,4,0.05")] public float Energy { get; set; } = 1f;
}
