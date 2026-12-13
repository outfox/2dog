using System;

namespace showcase;

/// <summary>
/// A project's own description attribute. 2dog's editor docs read any attribute argument named <c>tooltip</c> or
/// <c>description</c>, so attributes like this one need no registration.
/// </summary>
[AttributeUsage(AttributeTargets.Field | AttributeTargets.Property | AttributeTargets.Class | AttributeTargets.Enum
                | AttributeTargets.Delegate)]
public sealed class TooltipAttribute(string tooltip) : Attribute
{
    /// <summary>The text the editor shows.</summary>
    public string Tooltip { get; } = tooltip;
}
