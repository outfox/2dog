using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using Godot;

namespace twodog.GdScript;

/// <summary>Recreate interned names disposed at native engine shutdown on first use.</summary>
public sealed class GdCachedName(string name)
{
    private volatile StringName? _value;
    public StringName Value => _value is { IsEmpty: false } value ? value : _value = new StringName(name);
}

/// <summary>
/// Marker interface implemented by generated M1 contracts and compiled M2 script classes.
/// </summary>
public interface IGdScriptContract
{
    GodotObject GdTarget { get; }
}

/// <summary>
/// Base class for generated M1 contract proxies wrapping interpreted or MIR-JIT GDScript instances.
/// </summary>
public abstract class GdContractProxy : IGdScriptContract
{
    public GodotObject GdTarget { get; }

    protected GdContractProxy(GodotObject target)
    {
        GdTarget = target ?? throw new ArgumentNullException(nameof(target));
    }
}

/// <summary>
/// Connects and disconnects typed C# delegates to Godot signals on behalf of M1 contract proxies
/// and M2 compiled classes.
/// </summary>
public static class GdSignalEvents
{
    private static readonly ConditionalWeakTable<GodotObject, Dictionary<(string Signal, Delegate Handler), Callable>> Table = new();

    // Passing a Func<Callable> here crashes Android Mono during Debug signal subscription.
    public static void Add(GodotObject target, StringName signalName, Delegate? handler, Callable callable)
    {
        if (handler is null) return;
        var map = Table.GetOrCreateValue(target);
        var key = (signalName.ToString(), handler);
        lock (map)
        {
            if (map.ContainsKey(key)) return;
            target.Connect(signalName, callable);
            map[key] = callable;
        }
    }

    public static void Remove(GodotObject target, StringName signalName, Delegate? handler)
    {
        if (handler is null) return;
        if (!Table.TryGetValue(target, out var map)) return;
        var key = (signalName.ToString(), handler);
        lock (map)
        {
            if (!map.Remove(key, out var callable)) return;
            if (GodotObject.IsInstanceValid(target) && target.IsConnected(signalName, callable))
                target.Disconnect(signalName, callable);
        }
    }
}

/// <summary>
/// Registry mapping M1 contract interfaces to generated proxy factories and compiled static reset hooks.
/// </summary>
public static class GdScriptRuntime
{
    private static readonly ConditionalWeakTable<Type, Func<GodotObject, object>> ProxyFactories = new();
    private static readonly List<Action> StaticResets = new();

    public static void RegisterProxy<TContract>(Func<GodotObject, TContract> factory) where TContract : class, IGdScriptContract
    {
        ProxyFactories.AddOrUpdate(typeof(TContract), obj => factory(obj));
    }

    public static TContract Wrap<TContract>(GodotObject obj) where TContract : class, IGdScriptContract
    {
        if (obj is TContract direct)
            return direct;
        if (ProxyFactories.TryGetValue(typeof(TContract), out var factory))
            return (TContract)factory(obj);
        throw new InvalidOperationException(
            $"No GDScript contract proxy registered for '{typeof(TContract).FullName}'.");
    }

    public static void RegisterStaticReset(Action reset)
    {
        lock (StaticResets)
        {
            if (StaticResets.Count == 0)
                GdScriptHost.Reset.Value = ResetAllStatics;
            StaticResets.Add(reset);
            if (reset.Method.Module.Assembly is { IsCollectible: true } assembly &&
                System.Runtime.Loader.AssemblyLoadContext.GetLoadContext(assembly) is { } context)
                context.Unloading += _ => { lock (StaticResets) StaticResets.Remove(reset); };
        }
    }

    public static void ResetAllStatics()
    {
        Action[] hooks;
        lock (StaticResets)
            hooks = StaticResets.ToArray();
        foreach (var hook in hooks)
            hook();
    }
}

public static class GdContractExtensions
{
    /// <summary>
    /// Returns a typed contract view over a GodotObject backed by either a compiled GDScript class
    /// (zero-wrapper direct cast) or an interpreted/JIT GDScript instance (generated proxy).
    /// </summary>
    public static TContract As<TContract>(this GodotObject obj) where TContract : class, IGdScriptContract
    {
        ArgumentNullException.ThrowIfNull(obj);
        return GdScriptRuntime.Wrap<TContract>(obj);
    }
}
