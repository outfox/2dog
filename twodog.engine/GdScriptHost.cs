using System;
using System.Runtime.CompilerServices;
using Godot;

namespace twodog;

// Linked into both packages. Each copy of GodotSharp owns a different native callback table.
internal static class GdScriptHost
{
    internal static readonly StrongBox<nint> GetProcAddress = Slot<nint>("2dog.gdscript.proc");
    internal static readonly StrongBox<Action> Cancel = Slot<Action>("2dog.gdscript.cancel");
    internal static readonly StrongBox<Action> Reset = Slot<Action>("2dog.gdscript.reset");

    private static StrongBox<T> Slot<T>(string key)
    {
        lock (AppDomain.CurrentDomain)
        {
            if (AppContext.GetData(key) is not ConditionalWeakTable<Type, StrongBox<T>> slots)
                AppContext.SetData(key, slots = new());
            return slots.GetOrCreateValue(typeof(GodotObject));
        }
    }
}
