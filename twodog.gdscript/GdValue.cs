#if REAL_T_IS_DOUBLE
using GdReal = System.Double;
#else
using GdReal = System.Single;
#endif
using System;
using System.Globalization;
using System.Runtime.CompilerServices;
using Godot;
using Godot.NativeInterop;

namespace twodog.GdScript;

public enum GdValueKind : byte
{
    Nil = 0,
    Bool = 1,
    Int = 2,
    Float = 3,
    String = 4,
    StringName = 5,
    NodePath = 6,
    Vector2 = 7,
    Vector2I = 8,
    Vector3 = 9,
    Vector3I = 10,
    Color = 11,
    Object = 12,
    Array = 13,
    Dictionary = 14,
    Callable = 15,
    Signal = 16,
    VariantBox = 17,
    ClassRef = 18,
}

/// <summary>
/// Tagged value type for untyped GDScript values without per-operation Godot.Variant finalizer allocations.
/// </summary>
public readonly struct GdValue : IEquatable<GdValue>
{
    public readonly GdValueKind Kind;
    private readonly long _a;
    private readonly long _b;
    private readonly object? _obj;

    public static readonly GdValue Nil = default;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private GdValue(GdValueKind kind, long a, long b, object? obj)
    {
        Kind = kind;
        _a = a;
        _b = b;
        _obj = obj;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static GdValue From(bool v) => new(GdValueKind.Bool, v ? 1L : 0L, 0, null);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static GdValue From(long v) => new(GdValueKind.Int, v, 0, null);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static GdValue From(int v) => new(GdValueKind.Int, v, 0, null);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static GdValue From(double v) => new(GdValueKind.Float, BitConverter.DoubleToInt64Bits(v), 0, null);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static GdValue From(float v) => new(GdValueKind.Float, BitConverter.DoubleToInt64Bits(v), 0, null);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static GdValue From(string? v) => v is null ? Nil : new(GdValueKind.String, 0, 0, v);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static GdValue From(StringName? v) => v is null ? Nil : new(GdValueKind.StringName, 0, 0, v);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static GdValue From(NodePath? v) => v is null ? Nil : new(GdValueKind.NodePath, 0, 0, v);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static GdValue From(Vector2 v)
    {
#if REAL_T_IS_DOUBLE
        return new(GdValueKind.Vector2, BitConverter.DoubleToInt64Bits(v.X), BitConverter.DoubleToInt64Bits(v.Y), null);
#else
        long packed = ((long)(uint)BitConverter.SingleToInt32Bits((float)v.X)) |
                      ((long)(uint)BitConverter.SingleToInt32Bits((float)v.Y) << 32);
        return new(GdValueKind.Vector2, packed, 0, null);
#endif
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static GdValue From(Vector2I v)
    {
        long packed = ((long)(uint)v.X) | ((long)(uint)v.Y << 32);
        return new(GdValueKind.Vector2I, packed, 0, null);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static GdValue From(Vector3 v)
    {
#if REAL_T_IS_DOUBLE
        return new(GdValueKind.Vector3, 0, 0, v);
#else
        long a = ((long)(uint)BitConverter.SingleToInt32Bits((float)v.X)) |
                 ((long)(uint)BitConverter.SingleToInt32Bits((float)v.Y) << 32);
        long b = (uint)BitConverter.SingleToInt32Bits((float)v.Z);
        return new(GdValueKind.Vector3, a, b, null);
#endif
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static GdValue From(Vector3I v)
    {
        long a = ((long)(uint)v.X) | ((long)(uint)v.Y << 32);
        long b = (uint)v.Z;
        return new(GdValueKind.Vector3I, a, b, null);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static GdValue From(Color c)
    {
        long a = ((long)(uint)BitConverter.SingleToInt32Bits(c.R)) |
                 ((long)(uint)BitConverter.SingleToInt32Bits(c.G) << 32);
        long b = ((long)(uint)BitConverter.SingleToInt32Bits(c.B)) |
                 ((long)(uint)BitConverter.SingleToInt32Bits(c.A) << 32);
        return new(GdValueKind.Color, a, b, null);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static GdValue From(GodotObject? o) => o is null ? Nil : new(GdValueKind.Object, 0, 0, o);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static GdValue From(Godot.Collections.Array? a) => a is null ? Nil : new(GdValueKind.Array, 0, 0, a);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static GdValue From(Godot.Collections.Dictionary? d) => d is null ? Nil : new(GdValueKind.Dictionary, 0, 0, d);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static GdValue From(Callable c) => new(GdValueKind.Callable, 0, 0, c);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static GdValue From(Signal s) => new(GdValueKind.Signal, 0, 0, s);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static GdValue FromClassRef(IGdClassRef c) => new(GdValueKind.ClassRef, 0, 0, c);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public IGdClassRef? AsClassRef() => Kind == GdValueKind.ClassRef ? _obj as IGdClassRef : null;

    public static GdValue FromVariant(in Variant v)
    {
        return v.VariantType switch
        {
            Variant.Type.Nil => Nil,
            Variant.Type.Bool => From(v.AsBool()),
            Variant.Type.Int => From(v.AsInt64()),
            Variant.Type.Float => From(v.AsDouble()),
            Variant.Type.String => From(v.AsString()),
            Variant.Type.StringName => From(v.AsStringName()),
            Variant.Type.NodePath => From(v.AsNodePath()),
            Variant.Type.Vector2 => From(v.AsVector2()),
            Variant.Type.Vector2I => From(v.AsVector2I()),
            Variant.Type.Vector3 => From(v.AsVector3()),
            Variant.Type.Vector3I => From(v.AsVector3I()),
            Variant.Type.Color => From(v.AsColor()),
            Variant.Type.Object => From(v.AsGodotObject()),
            Variant.Type.Array => From(v.AsGodotArray()),
            Variant.Type.Dictionary => From(v.AsGodotDictionary()),
            Variant.Type.Callable => FromCallableVariant(v),
            Variant.Type.Signal => From(v.AsSignal()),
            _ => new(GdValueKind.VariantBox, (long)v.VariantType, 0, Variant.CreateTakingOwnershipOfDisposableValue(v.CopyNativeVariant())),
        };
    }

    private static GdValue FromCallableVariant(in Variant v)
    {
        var cb = v.AsCallable();
        if (cb.Target == null && cb.Delegate == null)
            return new(GdValueKind.VariantBox, (long)Variant.Type.Callable, 0, Variant.CreateTakingOwnershipOfDisposableValue(v.CopyNativeVariant()));
        return From(cb);
    }

    public static GdValue FromNativeVariant(in godot_variant v)
    {
        return v.Type switch
        {
            Variant.Type.Nil => Nil,
            Variant.Type.Bool => From(VariantUtils.ConvertToBool(v)),
            Variant.Type.Int => From(VariantUtils.ConvertToInt64(v)),
            Variant.Type.Float => From(VariantUtils.ConvertToFloat64(v)),
            Variant.Type.String => From(VariantUtils.ConvertToString(v)),
            Variant.Type.StringName => From(VariantUtils.ConvertToStringName(v)),
            Variant.Type.NodePath => From(VariantUtils.ConvertToNodePath(v)),
            Variant.Type.Vector2 => From(VariantUtils.ConvertToVector2(v)),
            Variant.Type.Vector2I => From(VariantUtils.ConvertToVector2I(v)),
            Variant.Type.Vector3 => From(VariantUtils.ConvertToVector3(v)),
            Variant.Type.Vector3I => From(VariantUtils.ConvertToVector3I(v)),
            Variant.Type.Color => From(VariantUtils.ConvertToColor(v)),
            Variant.Type.Object => From(VariantUtils.ConvertToGodotObject(v)),
            Variant.Type.Array => From(VariantUtils.ConvertToArray(v)),
            Variant.Type.Dictionary => From(VariantUtils.ConvertToDictionary(v)),
            Variant.Type.Callable => From(VariantUtils.ConvertToCallable(v)),
            Variant.Type.Signal => From(VariantUtils.ConvertToSignal(v)),
            _ => FromVariant(Variant.CreateCopyingBorrowed(v)),
        };
    }

    public godot_variant ToNativeVariant()
    {
        return Kind switch
        {
            GdValueKind.Nil => default,
            GdValueKind.Bool => VariantUtils.CreateFrom(_a != 0),
            GdValueKind.Int => VariantUtils.CreateFrom(_a),
            GdValueKind.Float => VariantUtils.CreateFrom(BitConverter.Int64BitsToDouble(_a)),
            GdValueKind.String => VariantUtils.CreateFrom((string)_obj!),
            GdValueKind.StringName => VariantUtils.CreateFrom((StringName)_obj!),
            GdValueKind.NodePath => VariantUtils.CreateFrom((NodePath)_obj!),
            GdValueKind.Vector2 => VariantUtils.CreateFrom(AsVector2()),
            GdValueKind.Vector2I => VariantUtils.CreateFrom(AsVector2I()),
            GdValueKind.Vector3 => VariantUtils.CreateFrom(AsVector3()),
            GdValueKind.Vector3I => VariantUtils.CreateFrom(AsVector3I()),
            GdValueKind.Color => VariantUtils.CreateFrom(AsColor()),
            GdValueKind.Object => _obj is GodotObject o ? VariantUtils.CreateFrom(o) : default,
            GdValueKind.Array => VariantUtils.CreateFrom((Godot.Collections.Array)_obj!),
            GdValueKind.Dictionary => VariantUtils.CreateFrom((Godot.Collections.Dictionary)_obj!),
            GdValueKind.Callable => CreateNativeCallableVariant((Callable)_obj!),
            GdValueKind.Signal => CreateNativeSignalVariant((Signal)_obj!),
            GdValueKind.VariantBox => ((Variant)_obj!).CopyNativeVariant(),
            _ => default,
        };
    }

    private static godot_variant CreateNativeCallableVariant(Callable c)
    {
        if (c.Delegate == null && c.Target == null && c.Method is null)
            return VariantUtils.CreateFrom(new Callable(null, new StringName()));
        return VariantUtils.CreateFrom(c);
    }

    private static godot_variant CreateNativeSignalVariant(Signal s)
    {
        if (s.Name is null)
            return VariantUtils.CreateFrom(new Signal(s.Owner, new StringName()));
        return VariantUtils.CreateFrom(s);
    }

    public Variant ToVariant()
    {
        return Kind switch
        {
            GdValueKind.Nil => default,
            GdValueKind.Bool => Variant.From(_a != 0),
            GdValueKind.Int => Variant.From(_a),
            GdValueKind.Float => Variant.From(BitConverter.Int64BitsToDouble(_a)),
            GdValueKind.String => Variant.From((string)_obj!),
            GdValueKind.StringName => Variant.From((StringName)_obj!),
            GdValueKind.NodePath => Variant.From((NodePath)_obj!),
            GdValueKind.Vector2 => Variant.From(AsVector2()),
            GdValueKind.Vector2I => Variant.From(AsVector2I()),
            GdValueKind.Vector3 => Variant.From(AsVector3()),
            GdValueKind.Vector3I => Variant.From(AsVector3I()),
            GdValueKind.Color => Variant.From(AsColor()),
            GdValueKind.Object => _obj is GodotObject o ? Variant.From(o) : default,
            GdValueKind.Array => Variant.From((Godot.Collections.Array)_obj!),
            GdValueKind.Dictionary => Variant.From((Godot.Collections.Dictionary)_obj!),
            GdValueKind.Callable => Variant.CreateTakingOwnershipOfDisposableValue(CreateNativeCallableVariant((Callable)_obj!)),
            GdValueKind.Signal => Variant.CreateTakingOwnershipOfDisposableValue(CreateNativeSignalVariant((Signal)_obj!)),
            GdValueKind.VariantBox => Variant.CreateTakingOwnershipOfDisposableValue(((Variant)_obj!).CopyNativeVariant()),
            _ => default,
        };
    }

    public Variant.Type GodotType => Kind switch
    {
        GdValueKind.Nil => Variant.Type.Nil,
        GdValueKind.Bool => Variant.Type.Bool,
        GdValueKind.Int => Variant.Type.Int,
        GdValueKind.Float => Variant.Type.Float,
        GdValueKind.String => Variant.Type.String,
        GdValueKind.StringName => Variant.Type.StringName,
        GdValueKind.NodePath => Variant.Type.NodePath,
        GdValueKind.Vector2 => Variant.Type.Vector2,
        GdValueKind.Vector2I => Variant.Type.Vector2I,
        GdValueKind.Vector3 => Variant.Type.Vector3,
        GdValueKind.Vector3I => Variant.Type.Vector3I,
        GdValueKind.Color => Variant.Type.Color,
        GdValueKind.Object => Variant.Type.Object,
        GdValueKind.Array => Variant.Type.Array,
        GdValueKind.Dictionary => Variant.Type.Dictionary,
        GdValueKind.Callable => Variant.Type.Callable,
        GdValueKind.Signal => Variant.Type.Signal,
        GdValueKind.VariantBox => (Variant.Type)_a,
        _ => Variant.Type.Nil,
    };

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public long AsLong() => Kind switch
    {
        GdValueKind.Int => _a,
        GdValueKind.Float => (long)BitConverter.Int64BitsToDouble(_a),
        GdValueKind.Bool => _a,
        GdValueKind.String => long.TryParse((string)_obj!, NumberStyles.Integer, CultureInfo.InvariantCulture, out var v) ? v : 0L,
        _ => 0L,
    };

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public double AsDouble() => Kind switch
    {
        GdValueKind.Float => BitConverter.Int64BitsToDouble(_a),
        GdValueKind.Int => _a,
        GdValueKind.Bool => _a,
        GdValueKind.String => double.TryParse((string)_obj!, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 0.0,
        _ => 0.0,
    };

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public bool IsTruthy() => Kind switch
    {
        GdValueKind.Nil => false,
        GdValueKind.Bool => _a != 0,
        GdValueKind.Int => _a != 0,
        GdValueKind.Float => BitConverter.Int64BitsToDouble(_a) != 0.0,
        GdValueKind.String => ((string)_obj!).Length != 0,
        GdValueKind.StringName => !((StringName)_obj!).IsEmpty,
        GdValueKind.NodePath => !((NodePath)_obj!).IsEmpty,
        GdValueKind.Vector2 => AsVector2() != Vector2.Zero,
        GdValueKind.Vector2I => AsVector2I() != Vector2I.Zero,
        GdValueKind.Vector3 => AsVector3() != Vector3.Zero,
        GdValueKind.Vector3I => AsVector3I() != Vector3I.Zero,
        GdValueKind.Color => AsColor() != Colors.Black,
        GdValueKind.Object => _obj is GodotObject o && GodotObject.IsInstanceValid(o),
        GdValueKind.Array => ((Godot.Collections.Array)_obj!).Count != 0,
        GdValueKind.Dictionary => ((Godot.Collections.Dictionary)_obj!).Count != 0,
        GdValueKind.Callable => ((Callable)_obj!).Target != null,
        GdValueKind.Signal => ((Signal)_obj!).Owner != null,
        GdValueKind.VariantBox => ((Variant)_obj!).AsBool(),
        _ => false,
    };

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Vector2 AsVector2()
    {
        if (Kind == GdValueKind.Vector2)
#if REAL_T_IS_DOUBLE
            return new Vector2(BitConverter.Int64BitsToDouble(_a), BitConverter.Int64BitsToDouble(_b));
#else
            return new Vector2(BitConverter.Int32BitsToSingle((int)(uint)_a), BitConverter.Int32BitsToSingle((int)(uint)(_a >> 32)));
#endif
        if (Kind == GdValueKind.Vector2I)
        {
            var vi = AsVector2I();
            return new Vector2(vi.X, vi.Y);
        }
        return Vector2.Zero;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Vector2I AsVector2I()
    {
        if (Kind == GdValueKind.Vector2I)
            return new Vector2I((int)(uint)_a, (int)(uint)(_a >> 32));
        if (Kind == GdValueKind.Vector2)
        {
            var v = AsVector2();
            return new Vector2I((int)v.X, (int)v.Y);
        }
        return Vector2I.Zero;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Vector3 AsVector3()
    {
        if (Kind == GdValueKind.Vector3)
#if REAL_T_IS_DOUBLE
            return (Vector3)_obj!;
#else
            return new Vector3(
                BitConverter.Int32BitsToSingle((int)(uint)_a),
                BitConverter.Int32BitsToSingle((int)(uint)(_a >> 32)),
                BitConverter.Int32BitsToSingle((int)(uint)_b));
#endif
        if (Kind == GdValueKind.Vector3I)
        {
            var vi = AsVector3I();
            return new Vector3(vi.X, vi.Y, vi.Z);
        }
        return Vector3.Zero;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Vector3I AsVector3I()
    {
        if (Kind == GdValueKind.Vector3I)
            return new Vector3I((int)(uint)_a, (int)(uint)(_a >> 32), (int)(uint)_b);
        if (Kind == GdValueKind.Vector3)
        {
            var v = AsVector3();
            return new Vector3I((int)v.X, (int)v.Y, (int)v.Z);
        }
        return Vector3I.Zero;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Color AsColor() => Kind == GdValueKind.Color
        ? new Color(
            BitConverter.Int32BitsToSingle((int)(uint)_a),
            BitConverter.Int32BitsToSingle((int)(uint)(_a >> 32)),
            BitConverter.Int32BitsToSingle((int)(uint)_b),
            BitConverter.Int32BitsToSingle((int)(uint)(_b >> 32)))
        : default;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public GodotObject? AsObject() => Kind == GdValueKind.Object ? (GodotObject?)_obj : null;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public T? AsObject<T>() where T : GodotObject => Kind == GdValueKind.Object ? _obj as T : null;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Godot.Collections.Array AsArray() => Kind == GdValueKind.Array ? (Godot.Collections.Array)_obj! : new Godot.Collections.Array();

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Godot.Collections.Dictionary AsDictionary() => Kind == GdValueKind.Dictionary ? (Godot.Collections.Dictionary)_obj! : new Godot.Collections.Dictionary();

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Callable AsCallable() => Kind switch
    {
        GdValueKind.Callable => (Callable)_obj!,
        GdValueKind.VariantBox => ((Variant)_obj!).AsCallable(),
        _ => default,
    };

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public Signal AsSignal() => Kind == GdValueKind.Signal ? (Signal)_obj! : default;

    public string AsString() => Kind switch
    {
        GdValueKind.Object when _obj is GodotObject obj && !GodotObject.IsInstanceValid(obj) => "<Freed Object>",
        GdValueKind.Nil => "<null>",
        GdValueKind.Bool => _a != 0 ? "true" : "false",
        GdValueKind.Int => _a.ToString(CultureInfo.InvariantCulture),
        GdValueKind.Float => GdNativeBridge.TryVariantStringify(this) ?? FormatGdFloat(BitConverter.Int64BitsToDouble(_a)),
        GdValueKind.String => (string)_obj!,
        GdValueKind.StringName => ((StringName)_obj!).ToString(),
        GdValueKind.NodePath => ((NodePath)_obj!).ToString(),
        GdValueKind.Callable when GdRuntime.Display((Callable)_obj!) is { } display => display,
        _ => GdNativeBridge.TryVariantStringify(this) ?? FallbackString(),
    };

    private static string FormatGdFloat(double d)
    {
        if (double.IsNaN(d)) return "nan";
        if (double.IsPositiveInfinity(d)) return "inf";
        if (double.IsNegativeInfinity(d)) return "-inf";
        var s = d.ToString("G14", CultureInfo.InvariantCulture);
        if (!s.Contains('.') && !s.Contains('e') && !s.Contains('E'))
            return s + ".0";
        return s;
    }

    private string FallbackString() => Kind switch
    {
        GdValueKind.Vector2 => AsVector2().ToString(),
        GdValueKind.Vector2I => AsVector2I().ToString(),
        GdValueKind.Vector3 => AsVector3().ToString(),
        GdValueKind.Vector3I => AsVector3I().ToString(),
        GdValueKind.Color => AsColor().ToString(),
        GdValueKind.Object => _obj?.ToString() ?? "<null>",
        GdValueKind.Array => ((Godot.Collections.Array)_obj!).ToString(),
        GdValueKind.Dictionary => ((Godot.Collections.Dictionary)_obj!).ToString(),
        GdValueKind.Callable => ((Callable)_obj!).ToString() ?? string.Empty,
        GdValueKind.Signal => ((Signal)_obj!).ToString() ?? string.Empty,
        GdValueKind.VariantBox => ((Variant)_obj!).ToString(),
        GdValueKind.ClassRef => ((IGdClassRef)_obj!).ClassName,
        _ => string.Empty,
    };

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static GdValue Add(in GdValue a, in GdValue b)
    {
        if (a.Kind == GdValueKind.Int && b.Kind == GdValueKind.Int)
            return From(a._a + b._a);
        if (a.Kind == GdValueKind.Float && b.Kind == GdValueKind.Float)
            return From(BitConverter.Int64BitsToDouble(a._a) + BitConverter.Int64BitsToDouble(b._a));
        if ((a.Kind == GdValueKind.Float || a.Kind == GdValueKind.Int) &&
            (b.Kind == GdValueKind.Float || b.Kind == GdValueKind.Int))
            return From(a.AsDouble() + b.AsDouble());
        return AddSlow(a, b);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static GdValue AddSlow(in GdValue a, in GdValue b)
    {
        if (a.Kind is GdValueKind.String or GdValueKind.StringName &&
            b.Kind is GdValueKind.String or GdValueKind.StringName)
            return From(a.AsString() + b.AsString());
        if (a.Kind == GdValueKind.Vector2 && b.Kind == GdValueKind.Vector2)
            return From(a.AsVector2() + b.AsVector2());
        if (a.Kind == GdValueKind.Vector2I && b.Kind == GdValueKind.Vector2I)
            return From(a.AsVector2I() + b.AsVector2I());
        if (a.Kind == GdValueKind.Vector3 && b.Kind == GdValueKind.Vector3)
            return From(a.AsVector3() + b.AsVector3());
        if (a.Kind == GdValueKind.Vector3I && b.Kind == GdValueKind.Vector3I)
            return From(a.AsVector3I() + b.AsVector3I());
        if (a.Kind == GdValueKind.Color && b.Kind == GdValueKind.Color)
            return From(a.AsColor() + b.AsColor());
        if (GdNativeBridge.TryVariantEvaluate(GdNativeBridge.OpAdd, a, b, out var resNative))
            return resNative;
        throw new InvalidOperationException($"Invalid operands '{a.Kind}' and '{b.Kind}' for operator '+'.");
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static GdValue Sub(in GdValue a, in GdValue b)
    {
        if (a.Kind == GdValueKind.Int && b.Kind == GdValueKind.Int)
            return From(a._a - b._a);
        if (a.Kind == GdValueKind.Float && b.Kind == GdValueKind.Float)
            return From(BitConverter.Int64BitsToDouble(a._a) - BitConverter.Int64BitsToDouble(b._a));
        if ((a.Kind == GdValueKind.Float || a.Kind == GdValueKind.Int) &&
            (b.Kind == GdValueKind.Float || b.Kind == GdValueKind.Int))
            return From(a.AsDouble() - b.AsDouble());
        return SubSlow(a, b);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static GdValue SubSlow(in GdValue a, in GdValue b)
    {
        if (a.Kind == GdValueKind.Vector2 && b.Kind == GdValueKind.Vector2)
            return From(a.AsVector2() - b.AsVector2());
        if (a.Kind == GdValueKind.Vector2I && b.Kind == GdValueKind.Vector2I)
            return From(a.AsVector2I() - b.AsVector2I());
        if (a.Kind == GdValueKind.Vector3 && b.Kind == GdValueKind.Vector3)
            return From(a.AsVector3() - b.AsVector3());
        if (a.Kind == GdValueKind.Vector3I && b.Kind == GdValueKind.Vector3I)
            return From(a.AsVector3I() - b.AsVector3I());
        if (a.Kind == GdValueKind.Color && b.Kind == GdValueKind.Color)
            return From(a.AsColor() - b.AsColor());
        if (GdNativeBridge.TryVariantEvaluate(GdNativeBridge.OpSubtract, a, b, out var resNative))
            return resNative;
        throw new InvalidOperationException($"Invalid operands '{a.Kind}' and '{b.Kind}' for operator '-'.");
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static GdValue Mul(in GdValue a, in GdValue b)
    {
        if (a.Kind == GdValueKind.Int && b.Kind == GdValueKind.Int)
            return From(a._a * b._a);
        if (a.Kind == GdValueKind.Float && b.Kind == GdValueKind.Float)
            return From(BitConverter.Int64BitsToDouble(a._a) * BitConverter.Int64BitsToDouble(b._a));
        if ((a.Kind == GdValueKind.Float || a.Kind == GdValueKind.Int) &&
            (b.Kind == GdValueKind.Float || b.Kind == GdValueKind.Int))
            return From(a.AsDouble() * b.AsDouble());
        return MulSlow(a, b);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static GdValue MulSlow(in GdValue a, in GdValue b)
    {
        if (a.Kind == GdValueKind.Vector2 && b.Kind == GdValueKind.Vector2)
            return From(a.AsVector2() * b.AsVector2());
        if (a.Kind == GdValueKind.Vector2 && (b.Kind == GdValueKind.Float || b.Kind == GdValueKind.Int))
            return From(a.AsVector2() * (GdReal)b.AsDouble());
        if ((a.Kind == GdValueKind.Float || a.Kind == GdValueKind.Int) && b.Kind == GdValueKind.Vector2)
            return From((GdReal)a.AsDouble() * b.AsVector2());
        if (a.Kind == GdValueKind.Vector3 && b.Kind == GdValueKind.Vector3)
            return From(a.AsVector3() * b.AsVector3());
        if (a.Kind == GdValueKind.Vector3 && (b.Kind == GdValueKind.Float || b.Kind == GdValueKind.Int))
            return From(a.AsVector3() * (GdReal)b.AsDouble());
        if ((a.Kind == GdValueKind.Float || a.Kind == GdValueKind.Int) && b.Kind == GdValueKind.Vector3)
            return From((GdReal)a.AsDouble() * b.AsVector3());
        if (a.Kind == GdValueKind.Color && b.Kind == GdValueKind.Color)
            return From(a.AsColor() * b.AsColor());
        if (GdNativeBridge.TryVariantEvaluate(GdNativeBridge.OpMultiply, a, b, out var resNative))
            return resNative;
        throw new InvalidOperationException($"Invalid operands '{a.Kind}' and '{b.Kind}' for operator '*'.");
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static long Divide(long a, long b) => b == 0 ? throw ZeroDivisor(false) : a / b;
    public static long Modulo(long a, long b) => b == 0 ? throw ZeroDivisor(true) : a % b;
    private static DivideByZeroException ZeroDivisor(bool modulo) => new(modulo
        ? "Modulo by zero error in operator '%'."
        : "Division by zero error in operator '/'.");

    private static void CheckVectorDivisor(in GdValue a, in GdValue b, bool modulo)
    {
        if (a.GodotType is not (Variant.Type.Vector2I or Variant.Type.Vector3I or Variant.Type.Vector4I)) return;
        if (b.Kind == GdValueKind.Int && b._a == 0) throw ZeroDivisor(modulo);
        if (a.GodotType != b.GodotType) return;
        if (b.Kind == GdValueKind.Vector2I && b.AsVector2I() is { X: 0 } or { Y: 0 } ||
            b.Kind == GdValueKind.Vector3I && b.AsVector3I() is { X: 0 } or { Y: 0 } or { Z: 0 } ||
            b.GodotType == Variant.Type.Vector4I && ((Variant)b._obj!).AsVector4I() is { X: 0 } or { Y: 0 } or { Z: 0 } or { W: 0 })
            throw ZeroDivisor(modulo);
    }

    public static GdValue Div(in GdValue a, in GdValue b)
    {
        if (a.Kind == GdValueKind.Int && b.Kind == GdValueKind.Int)
            return From(Divide(a._a, b._a));
        if ((a.Kind == GdValueKind.Float || a.Kind == GdValueKind.Int) &&
            (b.Kind == GdValueKind.Float || b.Kind == GdValueKind.Int))
            return From(a.AsDouble() / b.AsDouble());
        if (a.Kind == GdValueKind.Vector2 && (b.Kind == GdValueKind.Float || b.Kind == GdValueKind.Int))
            return From(a.AsVector2() / (GdReal)b.AsDouble());
        if (a.Kind == GdValueKind.Vector2 && b.Kind == GdValueKind.Vector2)
            return From(a.AsVector2() / b.AsVector2());
        if (a.Kind == GdValueKind.Vector3 && (b.Kind == GdValueKind.Float || b.Kind == GdValueKind.Int))
            return From(a.AsVector3() / (GdReal)b.AsDouble());
        CheckVectorDivisor(a, b, false);
        if (GdNativeBridge.TryVariantEvaluate(GdNativeBridge.OpDivide, a, b, out var resNative))
            return resNative;
        throw new InvalidOperationException($"Invalid operands '{a.Kind}' and '{b.Kind}' for operator '/'.");
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static GdValue Mod(in GdValue a, in GdValue b)
    {
        if (a.Kind == GdValueKind.Int && b.Kind == GdValueKind.Int)
            return From(Modulo(a._a, b._a));
        CheckVectorDivisor(a, b, true);
        if (GdNativeBridge.TryVariantEvaluate(GdNativeBridge.OpModule, a, b, out var resNative))
            return resNative;
        if (a.Kind == GdValueKind.String)
            return From(FormatPercent((string)a._obj!, b));
        throw new InvalidOperationException($"Invalid operands '{a.Kind}' and '{b.Kind}' for operator '%'.");
    }

    private static string FormatPercent(string fmt, in GdValue arg)
    {
        if (arg.Kind == GdValueKind.Array)
        {
            var arr = (Godot.Collections.Array)arg._obj!;
            int idx = 0;
            var sb = new System.Text.StringBuilder(fmt.Length + 16);
            for (int i = 0; i < fmt.Length; i++)
            {
                if (fmt[i] == '%' && i + 1 < fmt.Length)
                {
                    char next = fmt[++i];
                    if (next == '%') { sb.Append('%'); continue; }
                    if (idx < arr.Count) sb.Append(FromVariant(arr[idx++]).AsString());
                }
                else sb.Append(fmt[i]);
            }
            return sb.ToString();
        }
        int pos = fmt.IndexOf('%');
        if (pos >= 0 && pos + 1 < fmt.Length)
            return string.Concat(fmt.AsSpan(0, pos), arg.AsString(), fmt.AsSpan(pos + 2));
        return fmt;
    }

    public static GdValue Pow(in GdValue a, in GdValue b)
    {
        if (a.Kind == GdValueKind.Int && b.Kind == GdValueKind.Int && b._a >= 0)
            return From((long)Math.Pow(a._a, b._a));
        return From(Math.Pow(a.AsDouble(), b.AsDouble()));
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static GdValue Neg(in GdValue a) => a.Kind switch
    {
        GdValueKind.Int => From(-a._a),
        GdValueKind.Float => From(-BitConverter.Int64BitsToDouble(a._a)),
        GdValueKind.Vector2 => From(-a.AsVector2()),
        GdValueKind.Vector2I => From(-a.AsVector2I()),
        GdValueKind.Vector3 => From(-a.AsVector3()),
        GdValueKind.Vector3I => From(-a.AsVector3I()),
        _ => GdNativeBridge.TryVariantEvaluate(GdNativeBridge.OpNegate, a, Nil, out var r)
            ? r
            : throw new InvalidOperationException($"Invalid operand '{a.Kind}' for unary '-'."),
    };

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static GdValue BitNot(in GdValue a) => From(~a.AsLong());

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static GdValue BitAnd(in GdValue a, in GdValue b) => From(a.AsLong() & b.AsLong());

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static GdValue BitOr(in GdValue a, in GdValue b) => From(a.AsLong() | b.AsLong());

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static GdValue BitXor(in GdValue a, in GdValue b) => From(a.AsLong() ^ b.AsLong());

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static GdValue ShiftLeft(in GdValue a, in GdValue b) => From(a.AsLong() << (int)b.AsLong());

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static GdValue ShiftRight(in GdValue a, in GdValue b) => From(a.AsLong() >> (int)b.AsLong());

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool Eq(in GdValue a, in GdValue b)
    {
        if (a.AsClassRef() is GdCompiledClassRef ca && b.AsObject() is Script sb) return ca.Script == sb;
        if (b.AsClassRef() is GdCompiledClassRef cb && a.AsObject() is Script sa) return cb.Script == sa;
        if (a.Kind == GdValueKind.Nil)
            return b.Kind == GdValueKind.Nil || (b.Kind == GdValueKind.Object && (b._obj is null || !GodotObject.IsInstanceValid((GodotObject)b._obj)));
        if (b.Kind == GdValueKind.Nil)
            return a.Kind == GdValueKind.Object && (a._obj is null || !GodotObject.IsInstanceValid((GodotObject)a._obj));
        if (a.Kind == b.Kind)
        {
            return a.Kind switch
            {
                GdValueKind.Nil => true,
                GdValueKind.Bool or GdValueKind.Int => a._a == b._a,
                GdValueKind.Float => BitConverter.Int64BitsToDouble(a._a) == BitConverter.Int64BitsToDouble(b._a),
                GdValueKind.Vector2 => a.AsVector2() == b.AsVector2(),
                GdValueKind.Vector2I => a._a == b._a,
                GdValueKind.Vector3 => a.AsVector3() == b.AsVector3(),
                GdValueKind.Vector3I => a._a == b._a && a._b == b._b,
                GdValueKind.Color => a.AsColor() == b.AsColor(),
                GdValueKind.String => string.Equals((string)a._obj!, (string)b._obj!, StringComparison.Ordinal),
                GdValueKind.StringName => Equals(a._obj, b._obj),
                GdValueKind.Object => ReferenceEquals(a._obj, b._obj),
                _ => EqSlow(a, b),
            };
        }
        if ((a.Kind == GdValueKind.Int && b.Kind == GdValueKind.Float) ||
            (a.Kind == GdValueKind.Float && b.Kind == GdValueKind.Int))
            return a.AsDouble() == b.AsDouble();
        if ((a.Kind == GdValueKind.String && b.Kind == GdValueKind.StringName) ||
            (a.Kind == GdValueKind.StringName && b.Kind == GdValueKind.String))
            return string.Equals(a.AsString(), b.AsString(), StringComparison.Ordinal);
        if ((a.Kind == GdValueKind.Nil && b.Kind == GdValueKind.Object && b._obj is null) ||
            (b.Kind == GdValueKind.Nil && a.Kind == GdValueKind.Object && a._obj is null))
            return true;
        return EqSlow(a, b);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool EqSlow(in GdValue a, in GdValue b)
    {
        if (GdNativeBridge.TryVariantEvaluate(GdNativeBridge.OpEqual, a, b, out var r))
            return r.IsTruthy();
        return a.Kind == b.Kind && Equals(a._obj, b._obj);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool Less(in GdValue a, in GdValue b)
    {
        if (a.Kind == GdValueKind.Int && b.Kind == GdValueKind.Int)
            return a._a < b._a;
        if (a.Kind == GdValueKind.Float && b.Kind == GdValueKind.Float)
            return BitConverter.Int64BitsToDouble(a._a) < BitConverter.Int64BitsToDouble(b._a);
        if ((a.Kind == GdValueKind.Int || a.Kind == GdValueKind.Float) &&
            (b.Kind == GdValueKind.Int || b.Kind == GdValueKind.Float))
            return a.AsDouble() < b.AsDouble();
        if (a.Kind == GdValueKind.String && b.Kind == GdValueKind.String)
            return string.CompareOrdinal((string)a._obj!, (string)b._obj!) < 0;
        if (GdNativeBridge.TryVariantEvaluate(GdNativeBridge.OpLess, a, b, out var r))
            return r.IsTruthy();
        throw new InvalidOperationException($"Invalid operands '{a.Kind}' and '{b.Kind}' for operator '<'.");
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool LessEq(in GdValue a, in GdValue b)
    {
        if (a.Kind == GdValueKind.Int && b.Kind == GdValueKind.Int)
            return a._a <= b._a;
        if (a.Kind == GdValueKind.Float && b.Kind == GdValueKind.Float)
            return BitConverter.Int64BitsToDouble(a._a) <= BitConverter.Int64BitsToDouble(b._a);
        if ((a.Kind == GdValueKind.Int || a.Kind == GdValueKind.Float) &&
            (b.Kind == GdValueKind.Int || b.Kind == GdValueKind.Float))
            return a.AsDouble() <= b.AsDouble();
        if (a.Kind == GdValueKind.String && b.Kind == GdValueKind.String)
            return string.CompareOrdinal((string)a._obj!, (string)b._obj!) <= 0;
        if (GdNativeBridge.TryVariantEvaluate(GdNativeBridge.OpLessEqual, a, b, out var r))
            return r.IsTruthy();
        throw new InvalidOperationException($"Invalid operands '{a.Kind}' and '{b.Kind}' for operator '<='.");
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool Greater(in GdValue a, in GdValue b) => Less(b, a);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static bool GreaterEq(in GdValue a, in GdValue b) => LessEq(b, a);

    public static bool In(in GdValue needle, in GdValue haystack)
    {
        if (GdNativeBridge.TryVariantEvaluate(GdNativeBridge.OpIn, needle, haystack, out var r))
            return r.IsTruthy();
        return haystack.Kind switch
        {
            GdValueKind.Array => ((Godot.Collections.Array)haystack._obj!).Contains(needle.ToVariant()),
            GdValueKind.Dictionary => ((Godot.Collections.Dictionary)haystack._obj!).ContainsKey(needle.ToVariant()),
            GdValueKind.String => ((string)haystack._obj!).Contains(needle.AsString(), StringComparison.Ordinal),
            _ => false,
        };
    }

    public bool Equals(GdValue other) => Eq(this, other);
    public override bool Equals(object? obj) => obj is GdValue v && Eq(this, v);
    public override int GetHashCode() => HashCode.Combine(Kind, _a, _b, _obj);
    public override string ToString() => AsString();
}
