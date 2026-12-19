using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.CompilerServices;
using Godot;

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

/// <summary>
/// AOT-safe monomorphic inline cache for an untyped GDScript call site.
/// </summary>
public struct GdCallSite
{
    private readonly StringName _method;
    private Type? _cachedType;
    private GdDispatchDelegate? _cachedDelegate;

    public GdCallSite(string methodName)
    {
        _method = new StringName(methodName);
        _cachedType = null;
        _cachedDelegate = null;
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
            if (ReferenceEquals(type, _cachedType) && _cachedDelegate is not null)
                return _cachedDelegate(obj, args);

            return InvokeObjectSlow(obj, type, args);
        }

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
                _cachedType = type;
                _cachedDelegate = del;
                return del(obj, args);
            }
        }

        if (args.Length == 0)
            return GdValue.FromVariant(obj.Call(_method));

        var vargs = new Variant[args.Length];
        for (int i = 0; i < args.Length; i++)
            vargs[i] = args[i].ToVariant();
        return GdValue.FromVariant(obj.Call(_method, vargs));
    }
}

public static class GdRuntime
{
    public static GdValue CallBuiltinValue(in GdValue receiver, StringName method, ReadOnlySpan<GdValue> args)
    {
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
                        return GdValue.From((long)s.Length);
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
                    case "substr":
                    {
                        int from = (int)args[0].AsLong();
                        if (from >= s.Length) return GdValue.From(string.Empty);
                        if (args.Length > 1)
                        {
                            int len = Math.Min((int)args[1].AsLong(), s.Length - from);
                            return GdValue.From(len <= 0 ? string.Empty : s.Substring(from, len));
                        }
                        return GdValue.From(s.Substring(from));
                    }
                    case "find":
                        return GdValue.From((long)s.IndexOf(args[0].AsString(), args.Length > 1 ? (int)args[1].AsLong() : 0, StringComparison.Ordinal));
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
                if (m == "call")
                {
                    if (args.Length == 0)
                        return GdValue.FromVariant(cb.Call());
                    var vargs = new Variant[args.Length];
                    for (int i = 0; i < args.Length; i++) vargs[i] = args[i].ToVariant();
                    return GdValue.FromVariant(cb.Call(vargs));
                }
                if (m == "is_valid")
                    return GdValue.From(cb.Target != null);
                break;
            }
        }
        throw new NotSupportedException($"Builtin call '{receiver.Kind}.{m}' is not implemented yet.");
    }

    public static GdValue GetNamed(in GdValue source, StringName name)
    {
        switch (source.Kind)
        {
            case GdValueKind.Object:
            {
                var obj = source.AsObject() ?? throw new InvalidOperationException($"Cannot get '{name}' on null.");
                if (obj is IGdDynamicDispatch disp && disp.TryGdGet(name, out var res))
                    return res;
                return GdValue.FromVariant(obj.Get(name));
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
        throw new InvalidOperationException($"Cannot get property '{name}' on '{source.Kind}'.");
    }

    public static void SetNamed(ref GdValue target, StringName name, in GdValue value)
    {
        switch (target.Kind)
        {
            case GdValueKind.Object:
            {
                var obj = target.AsObject() ?? throw new InvalidOperationException($"Cannot set '{name}' on null.");
                if (obj is IGdDynamicDispatch disp && disp.TryGdSet(name, value))
                    return;
                obj.Set(name, value.ToVariant());
                return;
            }
            case GdValueKind.Vector2:
            {
                var v = target.AsVector2();
                string n = name.ToString();
                if (n == "x") { v.X = (float)value.AsDouble(); target = GdValue.From(v); return; }
                if (n == "y") { v.Y = (float)value.AsDouble(); target = GdValue.From(v); return; }
                break;
            }
            case GdValueKind.Vector3:
            {
                var v = target.AsVector3();
                string n = name.ToString();
                if (n == "x") { v.X = (float)value.AsDouble(); target = GdValue.From(v); return; }
                if (n == "y") { v.Y = (float)value.AsDouble(); target = GdValue.From(v); return; }
                if (n == "z") { v.Z = (float)value.AsDouble(); target = GdValue.From(v); return; }
                break;
            }
            case GdValueKind.Dictionary:
                target.AsDictionary()[Variant.From(name.ToString())] = value.ToVariant();
                return;
        }
        throw new InvalidOperationException($"Cannot set property '{name}' on '{target.Kind}'.");
    }

    public static GdValue GetIndex(in GdValue source, in GdValue index)
    {
        switch (source.Kind)
        {
            case GdValueKind.Array:
            {
                var arr = source.AsArray();
                int i = (int)index.AsLong();
                if (i < 0) i += arr.Count;
                return GdValue.FromVariant(arr[i]);
            }
            case GdValueKind.Dictionary:
            {
                var d = source.AsDictionary();
                return d.TryGetValue(index.ToVariant(), out var v) ? GdValue.FromVariant(v) : GdValue.Nil;
            }
            case GdValueKind.String:
            {
                var s = source.AsString();
                int i = (int)index.AsLong();
                if (i < 0) i += s.Length;
                return GdValue.From(s[i].ToString());
            }
            case GdValueKind.Object:
                return GetNamed(source, new StringName(index.AsString()));
        }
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
            case "floor": return GdValue.From(Math.Floor(args[0].AsDouble()));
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
                GD.Print(sb.ToString());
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
            default:
                throw new NotSupportedException($"Utility function '{name}' is not implemented yet.");
        }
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
                    GdValueKind.String => GdValue.From((long)args[0].AsString().Length),
                    _ => GdValue.From(0L),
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
            default:
                throw new NotSupportedException($"GDScript utility '{name}' is not implemented yet.");
        }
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
                    _ => GdValue.From(new Vector2((float)args[0].AsDouble(), (float)args[1].AsDouble())),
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
                    _ => GdValue.From(new Vector3((float)args[0].AsDouble(), (float)args[1].AsDouble(), (float)args[2].AsDouble())),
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
                    3 => GdValue.From(new Color((float)args[0].AsDouble(), (float)args[1].AsDouble(), (float)args[2].AsDouble())),
                    4 => GdValue.From(new Color((float)args[0].AsDouble(), (float)args[1].AsDouble(), (float)args[2].AsDouble(), (float)args[3].AsDouble())),
                    _ => GdValue.From(Colors.Black),
                };
            case "Array": return GdValue.From(new Godot.Collections.Array());
            case "Dictionary": return GdValue.From(new Godot.Collections.Dictionary());
            default:
                throw new NotSupportedException($"Construct builtin '{builtinName}' is not implemented yet.");
        }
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
        private readonly string? _str;
        private readonly long _limit;
        private long _index;
        public GdValue Current { get; private set; }

        public GdListEnumerator(in GdValue list)
        {
            _list = list;
            _index = -1;
            Current = GdValue.Nil;
            switch (list.Kind)
            {
                case GdValueKind.Int:
                    _limit = list.AsLong();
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
                    _str = list.AsString();
                    _limit = _str.Length;
                    break;
                default:
                    _limit = 0;
                    break;
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool MoveNext()
        {
            long next = ++_index;
            if (next >= _limit) return false;
            switch (_list.Kind)
            {
                case GdValueKind.Int:
                    Current = GdValue.From(next);
                    return true;
                case GdValueKind.Array:
                    Current = GdValue.FromVariant(_array![(int)next]);
                    return true;
                case GdValueKind.Dictionary:
                    Current = GdValue.FromVariant(_dictKeys![(int)next]);
                    return true;
                case GdValueKind.String:
                    Current = GdValue.From(_str![(int)next].ToString());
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
            return GdValue.FromVariant(ClassDB.Instantiate(className));
        throw new NotSupportedException($"Native static call '{className}.{method}' is not implemented yet.");
    }
}
