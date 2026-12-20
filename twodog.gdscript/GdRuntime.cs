#if REAL_T_IS_DOUBLE
using GdReal = System.Double;
#else
using GdReal = System.Single;
#endif
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.CompilerServices;
using Godot;
using Godot.NativeInterop;
using System.Text;

namespace twodog.GdScript;

public delegate GdValue GdDispatchDelegate(GodotObject target, ReadOnlySpan<GdValue> args);

/// <summary>
/// Implemented by every compiled GDScript class for AOT-safe inline-cached dynamic dispatch.
/// </summary>
public interface IGdDynamicDispatch
{
    GdDispatchDelegate? ResolveGdMethod(StringName method);
    bool TryGdGet(StringName property, out GdValue result);
    bool TryGdSet(StringName property, in GdValue value);
}

public interface IGdClassRef
{
    string ClassName { get; }
    bool IsCompiledScript { get; }
    bool TryGetNamed(StringName name, out GdValue result);
    bool TrySetNamed(StringName name, in GdValue value);
    GdValue Invoke(StringName method, ReadOnlySpan<GdValue> args);
}

public sealed class GdNativeClassRef(string className) : IGdClassRef
{
    public string ClassName { get; } = className;
    public bool IsCompiledScript => false;

    public bool TryGetNamed(StringName name, out GdValue result)
    {
        if (ClassDB.ClassExists(ClassName) && ClassDB.ClassHasIntegerConstant(ClassName, name))
        {
            result = GdValue.From(ClassDB.ClassGetIntegerConstant(ClassName, name));
            return true;
        }
        result = GdValue.From(GdRuntime.MakeNativeStaticCallable(ClassName, name.ToString()));
        return true;
    }

    public bool TrySetNamed(StringName name, in GdValue value) => false;

    public GdValue Invoke(StringName method, ReadOnlySpan<GdValue> args)
        => GdRuntime.CallNativeStatic(ClassName, method.ToString(), args);
}

public sealed class GdCompiledClassRef(
    string className,
    Func<StringName, (bool Found, GdValue Value)> getter,
    Func<StringName, GdValue, bool> setter,
    Func<StringName, ReadOnlySpan<GdValue>, (bool Found, GdValue Value)> invoker, string path, string nativeBase, Func<GodotObject?> script) : IGdClassRef
{
    public string ClassName { get; } = className;
    public bool IsCompiledScript => true;
    public GodotObject? Script => script();

    public bool TryGetNamed(StringName name, out GdValue result)
    {
        var (ok, val) = getter(name);
        result = val;
        return ok;
    }

    public bool TrySetNamed(StringName name, in GdValue value) => setter(name, value);

    public GdValue Invoke(StringName method, ReadOnlySpan<GdValue> args)
    {
        if (method == "get_path") return GdValue.From(path);
        if (method == "get_class") return GdValue.From("GDScript");
        if (method == "call" && !args.IsEmpty)
        {
            using var name = new StringName(args[0].AsString());
            return Invoke(name, args[1..]);
        }
        var (ok, val) = invoker(method, args);
        if (ok) return val;
        return GdRuntime.CallNativeStatic(nativeBase, method.ToString(), args);
    }
}

/// <summary>
/// AOT-safe monomorphic inline cache for an untyped GDScript call site.
/// </summary>
public struct GdCallSite
{
    private readonly GdCachedName _name;
    private StringName _method => _name.Value;
    private sealed record Entry(Type Receiver, GdDispatchDelegate Invoke);
    private volatile Entry? _cached;

    public GdCallSite(string methodName)
    {
        _name = new GdCachedName(methodName);
        _cached = null;
    }

    public GdValue InvokeValue(in GdValue receiver, ReadOnlySpan<GdValue> args)
    {
        var result = Invoke(receiver, args);
        if (result.Kind != GdValueKind.Nil) return result;
        bool returnsVoid = receiver.Kind switch
        {
            GdValueKind.Array => _method.ToString() is "reverse" or "sort" or "clear" or "shuffle" or "append" or "push_back",
            GdValueKind.Dictionary => _method.ToString() is "clear" or "merge",
            GdValueKind.Object when _method == "free" => true,
            GdValueKind.Object when receiver.AsObject() is { } obj && GodotObject.IsInstanceValid(obj)
                => GdRuntime.NativeMethod(obj.GetClass(), _method).Void,
            _ => false,
        };
        if (returnsVoid) throw new InvalidOperationException("Trying to get a return value of a method that returns \"void\"");
        return result;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public GdValue Invoke(in GdValue receiver, ReadOnlySpan<GdValue> args)
    {
        if (receiver.Kind == GdValueKind.Object)
        {
            var obj = receiver.AsObject();
            if (obj is null)
                throw new InvalidOperationException($"Cannot call method '{_method}' on null.");

            var type = obj.GetType();
            var cached = _cached;
            if (ReferenceEquals(type, cached?.Receiver))
                return cached.Invoke(obj, args);

            return InvokeObjectSlow(obj, type, args);
        }

        if (receiver.Kind == GdValueKind.ClassRef && receiver.AsClassRef() is { } clsRef)
            return clsRef.Invoke(_method, args);

        return GdRuntime.CallBuiltinValue(receiver, _method, args);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private GdValue InvokeObjectSlow(GodotObject obj, Type type, ReadOnlySpan<GdValue> args)
    {
        if (obj is IGdDynamicDispatch dispatch)
        {
            var del = dispatch.ResolveGdMethod(_method);
            if (del is not null)
            {
                _cached = new Entry(type, del);
                return del(obj, args);
            }
        }

        if (args.Length == 0)
            return GdValue.FromVariant(obj.Call(_method));

        return GdRuntime.CallObject(obj, _method, args);
    }
}

public static class GdRuntime
{
    [InlineArray(4)]
    private struct ShortArgs { private Variant _first; }

    internal static GdValue CallObject(GodotObject obj, StringName method, ReadOnlySpan<GdValue> args)
    {
        ShortArgs local = default;
        Span<Variant> values = args.Length <= 4 ? local[..args.Length] : new Variant[args.Length];
        try
        {
            for (int i = 0; i < args.Length; i++) values[i] = args[i].ToVariant();
            using var result = obj.Call(method, values);
            return GdValue.FromVariant(result);
        }
        finally
        {
            foreach (var value in values) value.Dispose();
        }
    }

    private sealed record CallableInfo(string Name, int Count, string? Display);
    private static readonly ConditionalWeakTable<Delegate, CallableInfo> CallableNames = new();

    public static Callable Describe(Callable callable, string name, int count, string? display = null)
    {
        if (callable.Delegate is { } d) CallableNames.AddOrUpdate(d, new(name, count, display));
        return callable;
    }

    internal static string? Display(Callable callable) =>
        callable.Delegate is { } d && CallableNames.TryGetValue(d, out var info) ? info.Display : null;

    public static unsafe Callable Lambda(string name, int count, Func<ReadOnlySpan<GdValue>, GdValue> fn)
    {
        static void Invoke(object callback, NativeVariantPtrArgs args, out godot_variant result)
        {
            var call = (Func<ReadOnlySpan<GdValue>, GdValue>)callback;
            result = call(RestArgs(args, 0)).ToNativeVariant();
        }
        return Describe(Callable.CreateWithUnsafeTrampoline(fn, &Invoke), name, count);
    }

    public static GdValue[] RestArgs(NativeVariantPtrArgs args, int start)
    {
        if (start >= args.Count) return [];
        var rest = new GdValue[args.Count - start];
        for (int i = start; i < args.Count; i++) rest[i - start] = GdValue.FromNativeVariant(args[i]);
        return rest;
    }

    public static Godot.Collections.Array RestArray(ReadOnlySpan<GdValue> items)
    {
        var rest = new Godot.Collections.Array();
        foreach (var item in items) rest.Add(item.ToVariant());
        return rest;
    }

    public static long StringLength(string s)
    {
        int count = 0;
        foreach (var rune in s.EnumerateRunes()) count++;
        return count;
    }

    private static GdValue CallNativeUtility(string name, ReadOnlySpan<GdValue> args)
    {
        var callable = GdNativeBridge.UtilityCallable(name);
        using var call = new StringName("call");
        if (GdNativeBridge.TryVariantCall(ref callable, call, args, out var result)) return result;
        throw new InvalidOperationException($"Failed calling utility '{name}' with {args.Length} arguments.");
    }

    /// <summary>
    /// Optional sink for GDScript print/prints/printt/printraw output (used by test harnesses).
    /// When null, output goes to Godot's GD.Print / GD.PrintRaw.
    /// </summary>
    public static Action<string>? PrintSink { get; set; }
    public static Action<string, int, string, string>? ErrorSink { get; set; }

    public static GdValue ArrayGet(Godot.Collections.Array array, int index)
    {
        int i = index < 0 ? array.Count + index : index;
        if ((uint)i >= (uint)array.Count)
            throw new IndexOutOfRangeException($"Out of bounds get index '{index}' (on base: 'Array')");
        return GdValue.FromVariant(array[i]);
    }

    public static T? AssignObject<T>(in GdValue value) where T : GodotObject
    {
        if (value.Kind == GdValueKind.Nil) return null;
        var obj = value.AsObject();
        if (obj is not null && !GodotObject.IsInstanceValid(obj))
            throw new InvalidCastException("Trying to assign invalid previously freed instance.");
        if (obj is T instance) return instance;
        throw new InvalidCastException($"Trying to assign value of type '{ValueTypeName(value)}' to a variable of type '{typeof(T).Name}'.");
    }

    public static GodotObject? CastObject(in GdValue value)
    {
        if (value.Kind == GdValueKind.Nil) return null;
        if (value.Kind != GdValueKind.Object)
            throw new InvalidCastException("Invalid cast: can't convert a non-object value to an object type.");
        var obj = value.AsObject();
        if (!GodotObject.IsInstanceValid(obj)) throw new InvalidCastException("Trying to cast a freed object.");
        return obj;
    }

    private static string ValueTypeName(in GdValue value)
    {
        if (value.AsObject() is not { } obj) return GdNativeBridge.TypeName(value.GodotType);
        if (obj is not IGdDynamicDispatch) return obj.GetClass();
        return $"{obj.GetClass()} ({obj.GetType().Name.Split("__")[^1]})";
    }

    private static bool CanConvert(in GdValue value, string expected) =>
        GdNativeBridge.TypeName(value.GodotType) == expected ||
        expected is "int" or "float" && value.Kind is GdValueKind.Int or GdValueKind.Float ||
        expected is "String" or "StringName" && value.Kind is GdValueKind.String or GdValueKind.StringName ||
        expected is "Vector2" or "Vector2i" && value.Kind is GdValueKind.Vector2 or GdValueKind.Vector2I ||
        expected is "Vector3" or "Vector3i" && value.Kind is GdValueKind.Vector3 or GdValueKind.Vector3I;

    public static void CheckNumber(in GdValue value, string expected)
    {
        if (!CanConvert(value, expected))
            throw new InvalidCastException($"Trying to assign value of type '{ValueTypeName(value)}' to a variable of type '{expected}'.");
    }

    public static void CheckCast(in GdValue value, string expected)
    {
        if (!CanConvert(value, expected))
            throw new InvalidCastException($"Invalid cast: could not convert value to '{expected}'.");
    }

    public static void CheckReturn(in GdValue value, string expected, bool native)
    {
        if (expected.Contains('['))
        {
            var actual = ContainerName(value);
            if (actual == expected) return;
            throw new InvalidCastException($"Trying to return a value of type \"{actual}\" from a function whose return type is \"{expected}\".");
        }
        if (native ? value.Kind == GdValueKind.Nil || value.AsObject()?.IsClass(expected) == true : CanConvert(value, expected)) return;
        throw new InvalidCastException($"Trying to return a value of type \"{ValueTypeName(value)}\" from a function whose return type is \"{expected}\".");
    }

    private static string ContainerName(GdValue value)
    {
        string Element(string prefix)
        {
            var type = (Variant.Type)CallBuiltinValue(value, prefix + "builtin", []).AsLong();
            return type switch
            {
                Variant.Type.Nil => "Variant",
                Variant.Type.Object => CallBuiltinValue(value, prefix + "class_name", []).AsString(),
                _ => GdNativeBridge.TypeName(type),
            };
        }
        if (value.Kind is not (GdValueKind.Array or GdValueKind.Dictionary) || !CallBuiltinValue(value, "is_typed", []).IsTruthy())
            return ValueTypeName(value);
        return value.Kind == GdValueKind.Array ? $"Array[{Element("get_typed_")}]"
            : $"Dictionary[{Element("get_typed_key_")}, {Element("get_typed_value_")}]";
    }

    public static Exception AssertionFailed(string message) =>
        new InvalidOperationException(message.Length == 0 ? "Assertion failed." : $"Assertion failed: {message}");

    public static void ReportError(string path, int line, string method, Exception error)
    {
        var message = error is InsufficientExecutionStackException ? "Stack overflow. Check for infinite recursion in your script." : error.Message;
        if (ErrorSink is { } sink) sink(path, line, method, message);
        else GD.PushError($"{path}:{line} on {method}(): {message}");
    }

    private static void EmitPrint(string text, bool newline)
    {
        if (PrintSink is { } sink)
        {
            sink(newline ? text + "\n" : text);
            return;
        }
        if (newline) GD.Print(text);
        else GD.PrintRaw(text);
    }

    public static GdValue CallBuiltinValue(in GdValue receiver, StringName method, ReadOnlySpan<GdValue> args)
    {
        if (receiver.AsClassRef() is { } cls) return cls.Invoke(method, args);
        string m = method.ToString();
        switch (receiver.Kind)
        {
            case GdValueKind.Array:
            {
                var arr = receiver.AsArray();
                switch (m)
                {
                    case "append":
                    case "push_back":
                        arr.Add(args[0].ToVariant());
                        return GdValue.Nil;
                    case "size":
                        return GdValue.From((long)arr.Count);
                    case "is_empty":
                        return GdValue.From(arr.Count == 0);
                    case "clear":
                        arr.Clear();
                        return GdValue.Nil;
                    case "pop_back":
                    {
                        if (arr.Count == 0) return GdValue.Nil;
                        var last = arr[arr.Count - 1];
                        arr.RemoveAt(arr.Count - 1);
                        return GdValue.FromVariant(last);
                    }
                    case "has":
                        return GdValue.From(arr.Contains(args[0].ToVariant()));
                    case "duplicate":
                        return GdValue.From(arr.Duplicate(args.Length > 0 && args[0].IsTruthy()));
                }
                break;
            }
            case GdValueKind.Dictionary:
            {
                var dict = receiver.AsDictionary();
                switch (m)
                {
                    case "size":
                        return GdValue.From((long)dict.Count);
                    case "is_empty":
                        return GdValue.From(dict.Count == 0);
                    case "has":
                        return GdValue.From(dict.ContainsKey(args[0].ToVariant()));
                    case "clear":
                        dict.Clear();
                        return GdValue.Nil;
                    case "erase":
                        return GdValue.From(dict.Remove(args[0].ToVariant()));
                    case "get":
                    {
                        var key = args[0].ToVariant();
                        if (dict.TryGetValue(key, out var val))
                            return GdValue.FromVariant(val);
                        return args.Length > 1 ? args[1] : GdValue.Nil;
                    }
                    case "keys":
                    {
                        var res = new Godot.Collections.Array();
                        foreach (var k in dict.Keys) res.Add(k);
                        return GdValue.From(res);
                    }
                }
                break;
            }
            case GdValueKind.String:
            {
                var s = receiver.AsString();
                switch (m)
                {
                    case "length":
                        return GdValue.From(StringLength(s));
                    case "is_empty":
                        return GdValue.From(s.Length == 0);
                    case "to_upper":
                        return GdValue.From(s.ToUpperInvariant());
                    case "to_lower":
                        return GdValue.From(s.ToLowerInvariant());
                    case "begins_with":
                        return GdValue.From(s.StartsWith(args[0].AsString(), StringComparison.Ordinal));
                    case "ends_with":
                        return GdValue.From(s.EndsWith(args[0].AsString(), StringComparison.Ordinal));
                    case "contains":
                        return GdValue.From(s.Contains(args[0].AsString(), StringComparison.Ordinal));
                }
                break;
            }
            case GdValueKind.Vector2:
            {
                var v = receiver.AsVector2();
                switch (m)
                {
                    case "length":
                        return GdValue.From((double)v.Length());
                    case "length_squared":
                        return GdValue.From((double)v.LengthSquared());
                    case "normalized":
                        return GdValue.From(v.Normalized());
                    case "dot":
                        return GdValue.From((double)v.Dot(args[0].AsVector2()));
                    case "distance_to":
                        return GdValue.From((double)v.DistanceTo(args[0].AsVector2()));
                }
                break;
            }
            case GdValueKind.Signal:
            {
                var sig = receiver.AsSignal();
                if (m == "emit")
                {
                    if (args.Length == 0)
                        sig.Owner.EmitSignal(sig.Name);
                    else
                    {
                        var vargs = new Variant[args.Length];
                        for (int i = 0; i < args.Length; i++) vargs[i] = args[i].ToVariant();
                        sig.Owner.EmitSignal(sig.Name, vargs);
                    }
                    return GdValue.Nil;
                }
                if (m == "connect")
                {
                    var flags = args.Length > 1 ? (uint)args[1].AsLong() : 0u;
                    return GdValue.From((long)sig.Owner.Connect(sig.Name, args[0].AsCallable(), flags));
                }
                break;
            }
            case GdValueKind.Callable:
            {
                var cb = receiver.AsCallable();
                if (cb.Delegate is { } d && CallableNames.TryGetValue(d, out var info))
                {
                    if (m == "get_method") return GdValue.From(new StringName(info.Name));
                    if (m == "get_argument_count") return GdValue.From((long)info.Count);
                    if (m == "call" && d is Func<ReadOnlySpan<GdValue>, GdValue> invoke) return invoke(args);
                }
                if (m == "call")
                {
                    if (cb.Target is { } target && !GodotObject.IsInstanceValid(target))
                        throw new InvalidOperationException($"Attempt to call function 'null::{cb.Method} (Callable)' on a null instance.");
                    if (args.Length == 0)
                        return GdValue.FromVariant(cb.Call());
                    var vargs = new Variant[args.Length];
                    for (int i = 0; i < args.Length; i++) vargs[i] = args[i].ToVariant();
                    return GdValue.FromVariant(cb.Call(vargs));
                }
                break;
            }
        }

        // Cold path: forward to Godot's native Variant::call (covers all ~790 built-in Variant methods).
        var recvCopy = receiver;
        if (GdNativeBridge.TryVariantCall(ref recvCopy, method, args, out var nativeResult))
            return nativeResult;

        throw new NotSupportedException($"Builtin call '{receiver.Kind}.{m}' is not implemented yet.");
    }

    public static GdValue CallBuiltinValueMut(ref GdValue receiver, StringName method, ReadOnlySpan<GdValue> args)
    {
        if (GdNativeBridge.TryVariantCall(ref receiver, method, args, out var nativeResult))
            return nativeResult;
        return CallBuiltinValue(receiver, method, args);
    }

    public static GdValue GetNamed(in GdValue source, StringName name)
    {
        switch (source.Kind)
        {
            case GdValueKind.ClassRef:
                if (source.AsClassRef() is { } clsRef && clsRef.TryGetNamed(name, out var clsVal))
                    return clsVal;
                throw new InvalidOperationException($"Invalid access to property or key '{name}' on a base object of type 'GDScript'.");
            case GdValueKind.Object:
            {
                var obj = source.AsObject() ?? throw new InvalidOperationException($"Cannot get '{name}' on null.");
                if (obj is IGdDynamicDispatch disp && disp.TryGdGet(name, out var res))
                    return res;
                var v = obj.Get(name);
                if (v.VariantType != Variant.Type.Nil)
                    return GdValue.FromVariant(v);
                if (GdNativeBridge.TryVariantGetNamed(source, name, out var nativeObjProp))
                    return nativeObjProp;
                if (obj is IGdDynamicDispatch)
                    throw new InvalidOperationException($"Invalid access to property or key '{name}' on a base object of type '{ValueTypeName(source)}'.");
                return GdValue.Nil;
            }
            case GdValueKind.Vector2:
            {
                var v = source.AsVector2();
                string n = name.ToString();
                if (n == "x") return GdValue.From((double)v.X);
                if (n == "y") return GdValue.From((double)v.Y);
                break;
            }
            case GdValueKind.Vector2I:
            {
                var v = source.AsVector2I();
                string n = name.ToString();
                if (n == "x") return GdValue.From((long)v.X);
                if (n == "y") return GdValue.From((long)v.Y);
                break;
            }
            case GdValueKind.Vector3:
            {
                var v = source.AsVector3();
                string n = name.ToString();
                if (n == "x") return GdValue.From((double)v.X);
                if (n == "y") return GdValue.From((double)v.Y);
                if (n == "z") return GdValue.From((double)v.Z);
                break;
            }
            case GdValueKind.Dictionary:
                return source.AsDictionary().TryGetValue(Variant.From(name.ToString()), out var dv)
                    ? GdValue.FromVariant(dv)
                    : GdValue.Nil;
        }
        if (GdNativeBridge.TryVariantGetNamed(source, name, out var nativeProp))
            return nativeProp;
        throw new InvalidOperationException($"Cannot get property '{name}' on '{source.Kind}'.");
    }

    public static void SetNamed(ref GdValue target, StringName name, in GdValue value)
    {
        switch (target.Kind)
        {
            case GdValueKind.ClassRef:
                if (target.AsClassRef() is { } clsRef && clsRef.TrySetNamed(name, value))
                    return;
                throw new InvalidOperationException($"Cannot set property '{name}' on class '{target.AsClassRef()?.ClassName}'.");
            case GdValueKind.Object:
            {
                var obj = target.AsObject() ?? throw new InvalidOperationException($"Cannot set '{name}' on null.");
                if (obj is IGdDynamicDispatch disp)
                {
                    try { if (disp.TryGdSet(name, value)) return; }
                    catch (InvalidCastException)
                    {
                        throw new InvalidCastException($"Invalid assignment of property or key '{name}' with value of type '{ValueTypeName(value)}' on a base object of type '{ValueTypeName(target)}'.");
                    }
                }
                else if (ClassDB.ClassGetPropertyGetter(obj.GetClass(), name).ToString().Length != 0 &&
                         ClassDB.ClassGetPropertySetter(obj.GetClass(), name).ToString().Length == 0)
                    throw new InvalidOperationException($"Cannot set value into property \"{name}\" (on base \"{obj.GetClass()}\") because it is read-only.");
                obj.Set(name, value.ToVariant());
                return;
            }
            case GdValueKind.Vector2:
            {
                var v = target.AsVector2();
                string n = name.ToString();
                if (n == "x") { v.X = (GdReal)value.AsDouble(); target = GdValue.From(v); return; }
                if (n == "y") { v.Y = (GdReal)value.AsDouble(); target = GdValue.From(v); return; }
                break;
            }
            case GdValueKind.Vector3:
            {
                var v = target.AsVector3();
                string n = name.ToString();
                if (n == "x") { v.X = (GdReal)value.AsDouble(); target = GdValue.From(v); return; }
                if (n == "y") { v.Y = (GdReal)value.AsDouble(); target = GdValue.From(v); return; }
                if (n == "z") { v.Z = (GdReal)value.AsDouble(); target = GdValue.From(v); return; }
                break;
            }
            case GdValueKind.Dictionary:
                target.AsDictionary()[Variant.From(name.ToString())] = value.ToVariant();
                return;
        }
        if (GdNativeBridge.TryVariantSetNamed(ref target, name, value))
            return;
        throw new InvalidOperationException($"Cannot set property '{name}' on '{target.Kind}'.");
    }

    public static GdValue GetIndex(in GdValue source, in GdValue index)
    {
        switch (source.Kind)
        {
            case GdValueKind.Array:
            {
                return ArrayGet(source.AsArray(), (int)index.AsLong());
            }
            case GdValueKind.Dictionary:
            {
                var d = source.AsDictionary();
                return d.TryGetValue(index.ToVariant(), out var v) ? GdValue.FromVariant(v) : GdValue.Nil;
            }
            case GdValueKind.String:
            {
                if (GdNativeBridge.TryVariantGetIndexed(source, index.AsLong(), out var cp))
                    return cp;
                var s = source.AsString();
                int i = (int)index.AsLong();
                if (i < 0) i += (int)StringLength(s);
                foreach (var rune in s.EnumerateRunes())
                    if (i-- == 0) return GdValue.From(rune.ToString());
                throw new IndexOutOfRangeException();
            }
            case GdValueKind.Object:
                return GetNamed(source, new StringName(index.AsString()));
        }
        if (index.Kind == GdValueKind.Int && GdNativeBridge.TryVariantGetIndexed(source, index.AsLong(), out var idxVal))
            return idxVal;
        if (GdNativeBridge.TryVariantGetKeyed(source, index, out var keyVal))
            return keyVal;
        throw new InvalidOperationException($"Cannot index '{source.Kind}' with '{index.Kind}'.");
    }

    public static void SetIndex(in GdValue target, in GdValue index, in GdValue value)
    {
        switch (target.Kind)
        {
            case GdValueKind.Array:
            {
                var arr = target.AsArray();
                int i = (int)index.AsLong();
                if (i < 0) i += arr.Count;
                arr[i] = value.ToVariant();
                return;
            }
            case GdValueKind.Dictionary:
                target.AsDictionary()[index.ToVariant()] = value.ToVariant();
                return;
            case GdValueKind.Object:
            {
                var t = target;
                SetNamed(ref t, new StringName(index.AsString()), value);
                return;
            }
        }
        var copy = target;
        if (index.Kind == GdValueKind.Int && GdNativeBridge.TryVariantSetIndexed(ref copy, index.AsLong(), value))
            return;
        if (GdNativeBridge.TryVariantSetKeyed(ref copy, index, value))
            return;
        throw new InvalidOperationException($"Cannot index-assign '{target.Kind}'.");
    }

    public static GdValue CallUtility(string name, ReadOnlySpan<GdValue> args)
    {
        switch (name)
        {
            case "sqrt": return GdValue.From(Math.Sqrt(args[0].AsDouble()));
            case "sin": return GdValue.From(Math.Sin(args[0].AsDouble()));
            case "cos": return GdValue.From(Math.Cos(args[0].AsDouble()));
            case "tan": return GdValue.From(Math.Tan(args[0].AsDouble()));
            case "floor":
                if (args[0].Kind == GdValueKind.Float) return GdValue.From(Math.Floor(args[0].AsDouble()));
                if (args[0].Kind == GdValueKind.Int) return args[0];
                if (args[0].GodotType is Variant.Type.Vector2 or Variant.Type.Vector2I or Variant.Type.Vector3
                    or Variant.Type.Vector3I or Variant.Type.Vector4 or Variant.Type.Vector4I)
                    return CallBuiltinValue(GdNativeBridge.UtilityCallable(name), "call", args);
                throw new ArgumentException("Error calling utility function \"floor()\": Argument \"x\" must be \"int\", \"float\", \"Vector2\", \"Vector2i\", \"Vector3\", \"Vector3i\", \"Vector4\", or \"Vector4i\".");
            case "ceil": return GdValue.From(Math.Ceiling(args[0].AsDouble()));
            case "round": return GdValue.From(Math.Round(args[0].AsDouble(), MidpointRounding.AwayFromZero));
            case "pow": return GdValue.From(Math.Pow(args[0].AsDouble(), args[1].AsDouble()));
            case "abs":
                return args[0].Kind == GdValueKind.Int
                    ? GdValue.From(Math.Abs(args[0].AsLong()))
                    : GdValue.From(Math.Abs(args[0].AsDouble()));
            case "min":
                return args[0].Kind == GdValueKind.Int && args[1].Kind == GdValueKind.Int
                    ? GdValue.From(Math.Min(args[0].AsLong(), args[1].AsLong()))
                    : GdValue.From(Math.Min(args[0].AsDouble(), args[1].AsDouble()));
            case "max":
                return args[0].Kind == GdValueKind.Int && args[1].Kind == GdValueKind.Int
                    ? GdValue.From(Math.Max(args[0].AsLong(), args[1].AsLong()))
                    : GdValue.From(Math.Max(args[0].AsDouble(), args[1].AsDouble()));
            case "clamp":
                return GdValue.From(Math.Clamp(args[0].AsDouble(), args[1].AsDouble(), args[2].AsDouble()));
            case "lerp":
                return GdValue.From(args[0].AsDouble() + (args[1].AsDouble() - args[0].AsDouble()) * args[2].AsDouble());
            case "typeof":
                return GdValue.From((long)args[0].GodotType);
            case "str":
            {
                if (args.Length == 1) return GdValue.From(args[0].AsString());
                var sb = new System.Text.StringBuilder();
                for (int i = 0; i < args.Length; i++) sb.Append(args[i].AsString());
                return GdValue.From(sb.ToString());
            }
            case "print":
            {
                var sb = new System.Text.StringBuilder();
                for (int i = 0; i < args.Length; i++) sb.Append(args[i].AsString());
                EmitPrint(sb.ToString(), newline: true);
                return GdValue.Nil;
            }
            case "prints":
            {
                var sb = new System.Text.StringBuilder();
                for (int i = 0; i < args.Length; i++)
                {
                    if (i > 0) sb.Append(' ');
                    sb.Append(args[i].AsString());
                }
                EmitPrint(sb.ToString(), newline: true);
                return GdValue.Nil;
            }
            case "printt":
            {
                var sb = new System.Text.StringBuilder();
                for (int i = 0; i < args.Length; i++)
                {
                    if (i > 0) sb.Append('\t');
                    sb.Append(args[i].AsString());
                }
                EmitPrint(sb.ToString(), newline: true);
                return GdValue.Nil;
            }
            case "printraw":
            {
                var sb = new System.Text.StringBuilder();
                for (int i = 0; i < args.Length; i++) sb.Append(args[i].AsString());
                EmitPrint(sb.ToString(), newline: false);
                return GdValue.Nil;
            }
            case "push_error":
                GD.PushError(args.Length > 0 ? args[0].AsString() : string.Empty);
                return GdValue.Nil;
            case "push_warning":
                GD.PushWarning(args.Length > 0 ? args[0].AsString() : string.Empty);
                return GdValue.Nil;
            case "is_instance_valid":
                return GdValue.From(args[0].AsObject() is { } o && GodotObject.IsInstanceValid(o));
            case "randf":
                return GdValue.From((double)GD.Randf());
            case "randi":
                return GdValue.From((long)GD.Randi());
            case "var_to_str":
                return GdValue.From(GD.VarToStr(args[0].ToVariant()));
            case "str_to_var":
                return GdValue.FromVariant(GD.StrToVar(args[0].AsString()));
            case "var_to_bytes":
                return GdValue.FromVariant(Variant.From(GD.VarToBytes(args[0].ToVariant())));
            case "bytes_to_var":
                return GdValue.FromVariant(GD.BytesToVar(args[0].ToVariant().AsByteArray()));
            case "type_string":
                return GdValue.From(GdNativeBridge.TypeName((Variant.Type)args[0].AsLong()));
            case "hash":
                return GdValue.From((long)GD.Hash(args[0].ToVariant()));
            case "is_same":
                return GdValue.From(IsSameValue(args[0], args[1]));
            case "is_equal_approx":
                return GdValue.From(Mathf.IsEqualApprox(args[0].AsDouble(), args[1].AsDouble()));
            case "is_zero_approx":
                return GdValue.From(Mathf.IsZeroApprox(args[0].AsDouble()));
            case "sign":
                return args[0].Kind == GdValueKind.Int
                    ? GdValue.From((long)Math.Sign(args[0].AsLong()))
                    : GdValue.From((double)Math.Sign(args[0].AsDouble()));
            case "signi": return GdValue.From((long)Math.Sign(args[0].AsLong()));
            case "signf": return GdValue.From((double)Math.Sign(args[0].AsDouble()));
            case "absi": return GdValue.From(Math.Abs(args[0].AsLong()));
            case "absf": return GdValue.From(Math.Abs(args[0].AsDouble()));
            case "mini": return GdValue.From(Math.Min(args[0].AsLong(), args[1].AsLong()));
            case "maxi": return GdValue.From(Math.Max(args[0].AsLong(), args[1].AsLong()));
            case "minf": return GdValue.From(Math.Min(args[0].AsDouble(), args[1].AsDouble()));
            case "maxf": return GdValue.From(Math.Max(args[0].AsDouble(), args[1].AsDouble()));
            case "clampi": return GdValue.From(Math.Clamp(args[0].AsLong(), args[1].AsLong(), args[2].AsLong()));
            case "clampf": return GdValue.From(Math.Clamp(args[0].AsDouble(), args[1].AsDouble(), args[2].AsDouble()));
            case "floori": return GdValue.From((long)Math.Floor(args[0].AsDouble()));
            case "ceili": return GdValue.From((long)Math.Ceiling(args[0].AsDouble()));
            case "roundi": return GdValue.From((long)Math.Round(args[0].AsDouble(), MidpointRounding.AwayFromZero));
            case "deg_to_rad": return GdValue.From(Mathf.DegToRad(args[0].AsDouble()));
            case "rad_to_deg": return GdValue.From(Mathf.RadToDeg(args[0].AsDouble()));
            case "snapped": return GdValue.From(Mathf.Snapped(args[0].AsDouble(), args[1].AsDouble()));
            case "snappedi": return GdValue.From((long)Mathf.Snapped(args[0].AsDouble(), args[1].AsDouble()));
            case "snappedf": return GdValue.From(Mathf.Snapped(args[0].AsDouble(), args[1].AsDouble()));
            case "wrapi": return GdValue.From((long)Mathf.Wrap((int)args[0].AsLong(), (int)args[1].AsLong(), (int)args[2].AsLong()));
            case "wrapf": return GdValue.From(Mathf.Wrap(args[0].AsDouble(), args[1].AsDouble(), args[2].AsDouble()));
            case "fmod": return GdValue.From(args[0].AsDouble() % args[1].AsDouble());
            case "posmod": return GdValue.From((long)Mathf.PosMod((int)args[0].AsLong(), (int)args[1].AsLong()));
            case "fposmod": return GdValue.From(Mathf.PosMod(args[0].AsDouble(), args[1].AsDouble()));
            case "exp": return GdValue.From(Math.Exp(args[0].AsDouble()));
            case "log": return GdValue.From(Math.Log(args[0].AsDouble()));
            case "lerpf": return GdValue.From(Mathf.Lerp(args[0].AsDouble(), args[1].AsDouble(), args[2].AsDouble()));
            case "inverse_lerp": return GdValue.From(Mathf.InverseLerp(args[0].AsDouble(), args[1].AsDouble(), args[2].AsDouble()));
            case "remap": return GdValue.From(Mathf.Remap(args[0].AsDouble(), args[1].AsDouble(), args[2].AsDouble(), args[3].AsDouble(), args[4].AsDouble()));
            case "smoothstep": return GdValue.From(Mathf.SmoothStep(args[0].AsDouble(), args[1].AsDouble(), args[2].AsDouble()));
            case "move_toward": return GdValue.From(Mathf.MoveToward(args[0].AsDouble(), args[1].AsDouble(), args[2].AsDouble()));
            case "printerr":
            {
                var sb = new System.Text.StringBuilder();
                for (int i = 0; i < args.Length; i++) sb.Append(args[i].AsString());
                GD.PrintErr(sb.ToString());
                return GdValue.Nil;
            }
            case "instance_from_id":
                return GdValue.From(GodotObject.InstanceFromId((ulong)args[0].AsLong()));
            case "is_instance_id_valid":
                return GdValue.From(GodotObject.IsInstanceIdValid((ulong)args[0].AsLong()));
            case "weakref":
                return GdValue.From(GodotObject.WeakRef(args[0].AsObject()));
            case "error_string":
                return GdValue.From(((Error)args[0].AsLong()).ToString());
            default:
                return CallNativeUtility(name, args);
        }
    }

    private static bool IsSameValue(in GdValue a, in GdValue b)
    {
        if (a.GodotType != b.GodotType) return false;
        return a.Kind switch
        {
            GdValueKind.Nil => true,
            GdValueKind.Bool or GdValueKind.Int => a.AsLong() == b.AsLong(),
            GdValueKind.Float => BitConverter.DoubleToInt64Bits(a.AsDouble()) == BitConverter.DoubleToInt64Bits(b.AsDouble()),
            GdValueKind.Object => ReferenceEquals(a.AsObject(), b.AsObject()),
            GdValueKind.Array => ReferenceEquals(a.AsArray(), b.AsArray()),
            GdValueKind.Dictionary => ReferenceEquals(a.AsDictionary(), b.AsDictionary()),
            _ => GdValue.Eq(a, b),
        };
    }

    public static GdValue CallGdUtility(string name, ReadOnlySpan<GdValue> args)
    {
        switch (name)
        {
            case "len":
                return args[0].Kind switch
                {
                    GdValueKind.Array => GdValue.From((long)args[0].AsArray().Count),
                    GdValueKind.Dictionary => GdValue.From((long)args[0].AsDictionary().Count),
                    GdValueKind.String => GdValue.From(StringLength(args[0].AsString())),
                    GdValueKind.VariantBox when args[0].GodotType >= Variant.Type.PackedByteArray => CallBuiltinValue(args[0], "size", []),
                    _ => throw new ArgumentException($"Error calling GDScript utility function \"len()\": Value of type '{ValueTypeName(args[0])}' can't provide a length."),
                };
            case "load":
                return GdValue.From(ResourceLoader.Load(args[0].AsString()));
            case "range":
            {
                long start = 0, end = 0, step = 1;
                if (args.Length == 1) { end = args[0].AsLong(); }
                else if (args.Length == 2) { start = args[0].AsLong(); end = args[1].AsLong(); }
                else if (args.Length >= 3) { start = args[0].AsLong(); end = args[1].AsLong(); step = args[2].AsLong(); }
                var arr = new Godot.Collections.Array();
                if (step > 0) for (long i = start; i < end; i += step) arr.Add(i);
                else if (step < 0) for (long i = start; i > end; i += step) arr.Add(i);
                return GdValue.From(arr);
            }
            case "type_exists":
                return GdValue.From(ClassDB.ClassExists(args[0].AsString()));
            case "ord":
            {
                var s = args[0].AsString();
                return GdValue.From(s.Length > 0 ? (long)char.ConvertToUtf32(s, 0) : 0L);
            }
            case "char":
                return GdValue.From(char.ConvertFromUtf32((int)args[0].AsLong()));
            case "get_stack":
                return GdValue.From(new Godot.Collections.Array());
            default:
                return CallNativeUtility(name, args);
        }
    }

    public static Godot.Collections.Array MakeConstArray(Variant.Type elementType, string elementClass, params ReadOnlySpan<GdValue> items)
    {
        if (elementType != Variant.Type.Nil)
        {
            var typed = ConstructTypedArray(elementType, elementClass, items);
            typed.MakeReadOnly();
            return typed;
        }
        var arr = new Godot.Collections.Array();
        for (int i = 0; i < items.Length; i++)
            arr.Add(items[i].ToVariant());
        arr.MakeReadOnly();
        return arr;
    }

    public static Godot.Collections.Dictionary MakeConstDict(params GdValue[] kvPairs)
    {
        var d = new Godot.Collections.Dictionary();
        for (int i = 0; i + 1 < kvPairs.Length; i += 2)
            d[kvPairs[i].ToVariant()] = kvPairs[i + 1].ToVariant();
        d.MakeReadOnly();
        return d;
    }

    public static GdValue ParseConstVariant(string typeName, string? repr)
    {
        if (GdNativeBridge.TryParseVariantType(typeName, out var vtype))
        {
            if (!string.IsNullOrEmpty(repr))
            {
                if (repr.StartsWith(typeName + "(", StringComparison.Ordinal))
                {
                    var parsed = GD.StrToVar(repr);
                    if (parsed.VariantType == vtype)
                        return GdValue.FromVariant(parsed);
                }
                else if (repr.StartsWith('(') && repr.EndsWith(')'))
                {
                    var parsed = GD.StrToVar(typeName + repr);
                    if (parsed.VariantType == vtype)
                        return GdValue.FromVariant(parsed);
                }
            }
            if (GdNativeBridge.TryVariantConstruct(vtype, ReadOnlySpan<GdValue>.Empty, out var defVal))
                return defVal;
        }
        return GdValue.Nil;
    }

    public static GdValue ConstructBuiltin(string builtinName, ReadOnlySpan<GdValue> args)
    {
        switch (builtinName)
        {
            case "bool": return args.Length == 0 ? GdValue.From(false) : GdValue.From(args[0].IsTruthy());
            case "int": return args.Length == 0 ? GdValue.From(0L) : GdValue.From(args[0].AsLong());
            case "float": return args.Length == 0 ? GdValue.From(0.0) : GdValue.From(args[0].AsDouble());
            case "String": return args.Length == 0 ? GdValue.From(string.Empty) : GdValue.From(args[0].AsString());
            case "StringName": return args.Length == 0 ? GdValue.From(new StringName()) : GdValue.From(new StringName(args[0].AsString()));
            case "NodePath": return args.Length == 0 ? GdValue.From(new NodePath()) : GdValue.From(new NodePath(args[0].AsString()));
            case "Vector2":
                return args.Length switch
                {
                    0 => GdValue.From(Vector2.Zero),
                    1 => GdValue.From(args[0].AsVector2()),
                    _ => GdValue.From(new Vector2((GdReal)args[0].AsDouble(), (GdReal)args[1].AsDouble())),
                };
            case "Vector2i":
                return args.Length switch
                {
                    0 => GdValue.From(Vector2I.Zero),
                    1 => GdValue.From(args[0].AsVector2I()),
                    _ => GdValue.From(new Vector2I((int)args[0].AsLong(), (int)args[1].AsLong())),
                };
            case "Vector3":
                return args.Length switch
                {
                    0 => GdValue.From(Vector3.Zero),
                    1 => GdValue.From(args[0].AsVector3()),
                    _ => GdValue.From(new Vector3((GdReal)args[0].AsDouble(), (GdReal)args[1].AsDouble(), (GdReal)args[2].AsDouble())),
                };
            case "Vector3i":
                return args.Length switch
                {
                    0 => GdValue.From(Vector3I.Zero),
                    1 => GdValue.From(args[0].AsVector3I()),
                    _ => GdValue.From(new Vector3I((int)args[0].AsLong(), (int)args[1].AsLong(), (int)args[2].AsLong())),
                };
            case "Color":
                return args.Length switch
                {
                    0 => GdValue.From(Colors.Black),
                    1 when args[0].Kind == GdValueKind.Color => args[0],
                    3 => GdValue.From(new Color((float)args[0].AsDouble(), (float)args[1].AsDouble(), (float)args[2].AsDouble())),
                    4 => GdValue.From(new Color((float)args[0].AsDouble(), (float)args[1].AsDouble(), (float)args[2].AsDouble(), (float)args[3].AsDouble())),
                    _ => GdValue.From(Colors.Black),
                };
            case "Array":
                if (args.Length == 0) return GdValue.From(new Godot.Collections.Array());
                break;
            case "Dictionary":
                if (args.Length == 0) return GdValue.From(new Godot.Collections.Dictionary());
                break;
        }
        if (GdNativeBridge.TryParseVariantType(builtinName, out var vtype) &&
            GdNativeBridge.TryVariantConstruct(vtype, args, out var constructed))
            return constructed;
        throw new NotSupportedException($"Construct builtin '{builtinName}' is not implemented yet.");
    }

    public static GdListEnumerable Enumerate(in GdValue list) => new(list);

    public readonly struct GdListEnumerable
    {
        private readonly GdValue _list;
        public GdListEnumerable(in GdValue list) => _list = list;
        public GdListEnumerator GetEnumerator() => new(_list);
    }

    public struct GdListEnumerator
    {
        private readonly GdValue _list;
        private readonly Godot.Collections.Array? _array;
        private readonly Godot.Collections.Array? _dictKeys;
        private StringRuneEnumerator _runes;
        private readonly GodotObject? _iterObj;
        private readonly Godot.Collections.Array? _iterState;
        private readonly bool _isCustomIter;
        private readonly bool _isIndexedBox;
        private bool _customStarted;
        private bool _customHasFirst;
        private readonly long _limit;
        private long _index;
        public GdValue Current { get; private set; }

        private static readonly GdCachedName _snIterInit_cache = new("_iter_init");
        private static StringName _snIterInit => _snIterInit_cache.Value;
        private static readonly GdCachedName _snIterNext_cache = new("_iter_next");
        private static StringName _snIterNext => _snIterNext_cache.Value;
        private static readonly GdCachedName _snIterGet_cache = new("_iter_get");
        private static StringName _snIterGet => _snIterGet_cache.Value;
        private static readonly GdCachedName _snSize_cache = new("size");
        private static StringName _snSize => _snSize_cache.Value;

        public GdListEnumerator(in GdValue list)
        {
            _list = list;
            _index = -1;
            Current = GdValue.Nil;
            _array = null;
            _dictKeys = null;
            _runes = default;
            _iterObj = null;
            _iterState = null;
            _isCustomIter = false;
            _isIndexedBox = false;
            _customStarted = false;
            _customHasFirst = false;
            switch (list.Kind)
            {
                case GdValueKind.Int:
                    _limit = list.AsLong();
                    break;
                case GdValueKind.Float:
                    _limit = (long)Math.Ceiling(list.AsDouble());
                    break;
                case GdValueKind.Array:
                    _array = list.AsArray();
                    _limit = _array.Count;
                    break;
                case GdValueKind.Dictionary:
                    _dictKeys = new Godot.Collections.Array();
                    foreach (var k in list.AsDictionary().Keys) _dictKeys.Add(k);
                    _limit = _dictKeys.Count;
                    break;
                case GdValueKind.String:
                    _runes = list.AsString().EnumerateRunes();
                    _limit = long.MaxValue;
                    break;
                case GdValueKind.Object:
                {
                    var obj = list.AsObject();
                    if (obj != null)
                    {
                        _iterObj = obj;
                        _iterState = new Godot.Collections.Array { default(Variant) };
                        _isCustomIter = true;
                        var initArg = GdValue.From(_iterState);
                        var ok = InvokeObjMethod(obj, _snIterInit, new ReadOnlySpan<GdValue>(in initArg));
                        _customHasFirst = ok.IsTruthy();
                    }
                    _limit = 0;
                    break;
                }
                case GdValueKind.VariantBox:
                {
                    var copy = list;
                    if (GdNativeBridge.TryVariantCall(ref copy, _snSize, ReadOnlySpan<GdValue>.Empty, out var sz))
                    {
                        _isIndexedBox = true;
                        _limit = sz.AsLong();
                    }
                    else
                    {
                        _limit = 0;
                    }
                    break;
                }
                default:
                    _limit = 0;
                    break;
            }
        }

        private static GdValue InvokeObjMethod(GodotObject obj, StringName method, ReadOnlySpan<GdValue> args)
        {
            if (obj is IGdDynamicDispatch disp && disp.ResolveGdMethod(method) is { } del)
                return del(obj, args);
            if (args.Length == 0)
                return GdValue.FromVariant(obj.Call(method));
            var vargs = new Variant[args.Length];
            for (int i = 0; i < args.Length; i++) vargs[i] = args[i].ToVariant();
            return GdValue.FromVariant(obj.Call(method, vargs));
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool MoveNext()
        {
            if (_isCustomIter)
            {
                if (_iterObj == null || _iterState == null) return false;
                bool cont;
                if (!_customStarted)
                {
                    _customStarted = true;
                    cont = _customHasFirst;
                }
                else
                {
                    var nextArg = GdValue.From(_iterState);
                    cont = InvokeObjMethod(_iterObj, _snIterNext, new ReadOnlySpan<GdValue>(in nextArg)).IsTruthy();
                }
                if (!cont) return false;
                var getArg = GdValue.FromVariant(_iterState[0]);
                Current = InvokeObjMethod(_iterObj, _snIterGet, new ReadOnlySpan<GdValue>(in getArg));
                return true;
            }

            long next = ++_index;
            if (next >= _limit) return false;
            if (_isIndexedBox)
            {
                Current = GdNativeBridge.TryVariantGetIndexed(_list, next, out var elem) ? elem : GdValue.Nil;
                return true;
            }
            switch (_list.Kind)
            {
                case GdValueKind.Int:
                    Current = GdValue.From(next);
                    return true;
                case GdValueKind.Float:
                    Current = GdValue.From((double)next);
                    return true;
                case GdValueKind.Array:
                    Current = GdValue.FromVariant(_array![(int)next]);
                    return true;
                case GdValueKind.Dictionary:
                    Current = GdValue.FromVariant(_dictKeys![(int)next]);
                    return true;
                case GdValueKind.String:
                    if (!_runes.MoveNext()) return false;
                    Current = GdValue.From(_runes.Current.ToString());
                    return true;
                default:
                    return false;
            }
        }
    }

    public static GdValue GetGlobal(string name)
    {
        if (Engine.HasSingleton(name))
            return GdValue.From(Engine.GetSingleton(name));
        if (Engine.GetMainLoop() is SceneTree tree && tree.Root.HasNode(name))
            return GdValue.From(tree.Root.GetNode(name));
        return GdValue.Nil;
    }

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<(string Class, string Name), (bool Static, bool Void)> Methods = new();

    internal static (bool Static, bool Void) NativeMethod(string className, StringName name) =>
        Methods.GetOrAdd((className, name.ToString()), static key =>
        {
            var methods = ClassDB.ClassGetMethodList(key.Class);
            foreach (var method in methods)
            {
                if (method["name"].AsString() != key.Name) continue;
                var ret = method["return"].AsGodotDictionary();
                return (((MethodFlags)method["flags"].AsInt64()).HasFlag(MethodFlags.Static),
                    ret["type"].AsInt32() == 0 && !((PropertyUsageFlags)ret["usage"].AsInt64()).HasFlag(PropertyUsageFlags.NilIsVariant));
            }
            return default;
        });

    public static GdValue CallNativeStatic(string className, string method, ReadOnlySpan<GdValue> args)
    {
        if (className == "FileAccess" && method == "open")
        {
            var f = FileAccess.Open(args[0].AsString(), (FileAccess.ModeFlags)args[1].AsLong());
            return GdValue.From(f);
        }
        if (className == "DirAccess" && method == "open")
            return GdValue.From(DirAccess.Open(args[0].AsString()));
        if (className == "ResourceLoader" && method == "load")
            return GdValue.From(ResourceLoader.Load(args[0].AsString()));
        if (ClassDB.ClassExists(className) && method == "new")
        {
            using var instance = ClassDB.Instantiate(className);
            return GdValue.FromVariant(instance);
        }
        if (ClassDB.ClassExists(className))
        {
            if (!NativeMethod(className, method).Static)
                throw new InvalidOperationException($"Invalid call. Nonexistent function '{method}' in base '{className}'.");
            if (args.Length == 0)
                return GdValue.FromVariant(ClassDB.ClassCallStatic(className, method));
            var vargs = new Variant[args.Length];
            for (int i = 0; i < args.Length; i++) vargs[i] = args[i].ToVariant();
            return GdValue.FromVariant(ClassDB.ClassCallStatic(className, method, vargs));
        }
        if (GdNativeBridge.TryParseVariantType(className, out var vtype) &&
            GdNativeBridge.TryVariantCallStatic(vtype, method, args, out var staticRes))
            return staticRes;
        throw new NotSupportedException($"Native static call '{className}.{method}' is not implemented yet.");
    }

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, GdNativeClassRef> _nativeClassRefs = new(StringComparer.Ordinal);

    public static GdNativeClassRef GetNativeClassRef(string className)
        => _nativeClassRefs.GetOrAdd(className, static n => new GdNativeClassRef(n));

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool IsSharedValue(in GdValue value)
        => value.Kind is GdValueKind.Object or GdValueKind.Array or GdValueKind.Dictionary;

    public static GdValue CallBuiltinStatic(string builtinType, string method, ReadOnlySpan<GdValue> args)
    {
        if (GdNativeBridge.TryParseVariantType(builtinType, out var vtype) &&
            GdNativeBridge.TryVariantCallStatic(vtype, method, args, out var res))
            return res;
        throw new NotSupportedException($"Builtin static call '{builtinType}.{method}' is not implemented yet.");
    }

    public static Godot.Collections.Array ScriptArray<[MustBeVariant] T>(ReadOnlySpan<GdValue> elements) where T : GodotObject
    {
        var array = (Godot.Collections.Array)new Godot.Collections.Array<T>();
        foreach (var item in elements) array.Add(item.ToVariant());
        return array;
    }

    public static GodotObject? ScriptFor<[MustBeVariant] T>() where T : GodotObject
    {
        using var array = ScriptArray<T>([]);
        using var name = new StringName("get_typed_script");
        return CallBuiltinValue(GdValue.From(array), name, []).AsObject();
    }

    public static Godot.Collections.Array ConstructTypedArray(
        Variant.Type elementType,
        string elementClassName,
        ReadOnlySpan<GdValue> elements)
    {
        var baseArr = new Godot.Collections.Array();
        for (int i = 0; i < elements.Length; i++)
            baseArr.Add(elements[i].ToVariant());
        return ConvertTypedArray(GdValue.From(baseArr), elementType, elementClassName);
    }

    public static Godot.Collections.Array ConvertTypedArray(
        in GdValue src,
        Variant.Type elementType,
        string elementClassName)
    {
        Godot.Collections.Array baseArr;
        if (src.Kind == GdValueKind.Array)
        {
            baseArr = src.AsArray();
        }
        else if (GdNativeBridge.TryVariantConstruct(Variant.Type.Array, new GdValue[] { src }, out var arrVal) &&
                 arrVal.Kind == GdValueKind.Array)
        {
            baseArr = arrVal.AsArray();
        }
        else
        {
            baseArr = new Godot.Collections.Array();
        }
        var ctorArgs = new GdValue[]
        {
            GdValue.From(baseArr),
            GdValue.From((long)elementType),
            GdValue.From(new StringName(elementClassName)),
            GdValue.Nil,
        };
        if (GdNativeBridge.TryVariantConstruct(Variant.Type.Array, ctorArgs, out var typed) &&
            typed.Kind == GdValueKind.Array)
            return typed.AsArray();
        return baseArr;
    }

    public static Godot.Collections.Dictionary ConstructTypedDictionary(
        Variant.Type keyType,
        string keyClassName,
        Variant.Type valueType,
        string valueClassName,
        ReadOnlySpan<GdValue> kvPairs)
    {
        var baseDict = new Godot.Collections.Dictionary();
        for (int i = 0; i + 1 < kvPairs.Length; i += 2)
            baseDict[kvPairs[i].ToVariant()] = kvPairs[i + 1].ToVariant();
        var ctorArgs = new GdValue[]
        {
            GdValue.From(baseDict),
            GdValue.From((long)keyType),
            GdValue.From(new StringName(keyClassName)),
            GdValue.Nil,
            GdValue.From((long)valueType),
            GdValue.From(new StringName(valueClassName)),
            GdValue.Nil,
        };
        if (GdNativeBridge.TryVariantConstruct(Variant.Type.Dictionary, ctorArgs, out var typed) &&
            typed.Kind == GdValueKind.Dictionary)
            return typed.AsDictionary();
        return baseDict;
    }

    public static Callable MakeNativeStaticCallable(string className, string methodName) =>
        GdNativeBridge.NativeCallable(className, methodName);
}
