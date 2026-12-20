using System;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Godot;
using Godot.NativeInterop;

namespace twodog.GdScript;

/// <summary>
/// Cold-path bridge to Godot's native Variant API via the GDExtension interface pointer
/// published by 2dog's LibGodot host (AppContext["2dog.gdextension.get_proc_address"]).
/// Covers all ~790 built-in Variant methods, 38 Variant constructors, operators, indexing,
/// named property/bound-callable access, and Godot-exact stringification with zero fork changes.
/// </summary>
public static unsafe class GdNativeBridge
{
    public const int OpEqual = 0;
    public const int OpNotEqual = 1;
    public const int OpLess = 2;
    public const int OpLessEqual = 3;
    public const int OpGreater = 4;
    public const int OpGreaterEqual = 5;
    public const int OpAdd = 6;
    public const int OpSubtract = 7;
    public const int OpMultiply = 8;
    public const int OpDivide = 9;
    public const int OpNegate = 10;
    public const int OpPositive = 11;
    public const int OpModule = 12;
    public const int OpPower = 13;
    public const int OpShiftLeft = 14;
    public const int OpShiftRight = 15;
    public const int OpBitAnd = 16;
    public const int OpBitOr = 17;
    public const int OpBitXor = 18;
    public const int OpBitNegate = 19;
    public const int OpAnd = 20;
    public const int OpOr = 21;
    public const int OpXor = 22;
    public const int OpNot = 23;
    public const int OpIn = 24;

    [StructLayout(LayoutKind.Sequential)]
    private struct GdExtCallError
    {
        public int Error;
        public int Argument;
        public int Expected;
    }

    private static volatile bool _initialized;
    private static delegate* unmanaged<void*, void*, void**, long, void*, GdExtCallError*, void> _variantCall;
    private static delegate* unmanaged<int, void*, void**, long, void*, GdExtCallError*, void> _variantCallStatic;
    private static delegate* unmanaged<int, void*, void*, void*, byte*, void> _variantEvaluate;
    private static delegate* unmanaged<int, void*, void**, int, GdExtCallError*, void> _variantConstruct;
    private static delegate* unmanaged<void*, void*, void*, byte*, void> _variantGetNamed;
    private static delegate* unmanaged<void*, void*, void*, byte*, void> _variantSetNamed;
    private static delegate* unmanaged<void*, void*, void*, byte*, void> _variantGetKeyed;
    private static delegate* unmanaged<void*, void*, void*, byte*, void> _variantSetKeyed;
    private static delegate* unmanaged<void*, long, void*, byte*, byte*, void> _variantGetIndexed;
    private static delegate* unmanaged<void*, long, void*, byte*, byte*, void> _variantSetIndexed;
    private static delegate* unmanaged<void*, void*, void> _variantStringify;
    private static delegate* unmanaged<void*, void> _variantDestroy;
    private static delegate* unmanaged<void*, void*, void> _getUtility;
    private static delegate* unmanaged<void*, void*, void*, void> _getNativeCallable;

    public static bool IsAvailable => EnsureInitialized();

    private static bool EnsureInitialized()
    {
        if (_initialized) return _variantCall != null;
        if (AppContext.GetData("2dog.gdextension.get_proc_address") is not nint ptr || ptr == 0)
            return false;

        var getProc = (delegate* unmanaged<nint, nint>)ptr;
        _variantCall = (delegate* unmanaged<void*, void*, void**, long, void*, GdExtCallError*, void>)GetProc(getProc, "variant_call"u8);
        _variantCallStatic = (delegate* unmanaged<int, void*, void**, long, void*, GdExtCallError*, void>)GetProc(getProc, "variant_call_static"u8);
        _variantEvaluate = (delegate* unmanaged<int, void*, void*, void*, byte*, void>)GetProc(getProc, "variant_evaluate"u8);
        _variantConstruct = (delegate* unmanaged<int, void*, void**, int, GdExtCallError*, void>)GetProc(getProc, "variant_construct"u8);
        _variantGetNamed = (delegate* unmanaged<void*, void*, void*, byte*, void>)GetProc(getProc, "variant_get_named"u8);
        _variantSetNamed = (delegate* unmanaged<void*, void*, void*, byte*, void>)GetProc(getProc, "variant_set_named"u8);
        _variantGetKeyed = (delegate* unmanaged<void*, void*, void*, byte*, void>)GetProc(getProc, "variant_get_keyed"u8);
        _variantSetKeyed = (delegate* unmanaged<void*, void*, void*, byte*, void>)GetProc(getProc, "variant_set_keyed"u8);
        _variantGetIndexed = (delegate* unmanaged<void*, long, void*, byte*, byte*, void>)GetProc(getProc, "variant_get_indexed"u8);
        _variantSetIndexed = (delegate* unmanaged<void*, long, void*, byte*, byte*, void>)GetProc(getProc, "variant_set_indexed"u8);
        _variantStringify = (delegate* unmanaged<void*, void*, void>)GetProc(getProc, "variant_stringify"u8);
        _variantDestroy = (delegate* unmanaged<void*, void>)GetProc(getProc, "variant_destroy"u8);
        _getNativeCallable = (delegate* unmanaged<void*, void*, void*, void>)GetProc(getProc, "gdscript_get_native_callable"u8);
        _getUtility = (delegate* unmanaged<void*, void*, void>)GetProc(getProc, "gdscript_get_utility_callable"u8);

        _initialized = true;
        return _variantCall != null;
    }

    private static nint GetProc(delegate* unmanaged<nint, nint> getProc, ReadOnlySpan<byte> nameUtf8)
    {
        Span<byte> buf = stackalloc byte[nameUtf8.Length + 1];
        nameUtf8.CopyTo(buf);
        buf[nameUtf8.Length] = 0;
        fixed (byte* p = buf)
            return getProc((nint)p);
    }

    public static Callable NativeCallable(string className, string methodName)
    {
        if (!EnsureInitialized() || _getNativeCallable == null)
            throw new NotSupportedException("Native static callables require the 2dog GDScript runtime.");
        using var owner = new StringName(className);
        using var method = new StringName(methodName);
        using var nativeOwner = VariantUtils.CreateFrom(owner);
        using var nativeMethod = VariantUtils.CreateFrom(method);
        var cls = nativeOwner.StringName;
        var name = nativeMethod.StringName;
        godot_variant callable = default;
        _getNativeCallable(&cls, &name, &callable);
        using var value = Variant.CreateTakingOwnershipOfDisposableValue(callable);
        return value.AsCallable();
    }

    public static GdValue UtilityCallable(string name)
    {
        if (!EnsureInitialized() || _getUtility == null)
            throw new NotSupportedException($"Utility '{name}' requires a 2dog runtime with GDScript support.");
        using var key = new StringName(name);
        using var native = VariantUtils.CreateFrom(key);
        var sn = native.StringName;
        godot_variant callable = default;
        _getUtility(&sn, &callable);
        using var value = Variant.CreateTakingOwnershipOfDisposableValue(callable);
        return GdValue.FromVariant(value);
    }

    private static void WriteVariantCopy(in GdValue value, byte* dest, int vSize)
    {
        using var v = value.ToVariant();
        godot_variant nv = v.CopyNativeVariant();
        Buffer.MemoryCopy(&nv, dest, vSize, vSize);
    }

    private static GdValue TakeVariantOwnership(byte* src, int vSize)
    {
        godot_variant nv = default;
        Buffer.MemoryCopy(src, &nv, vSize, vSize);
        using var v = Variant.CreateTakingOwnershipOfDisposableValue(nv);
        return GdValue.FromVariant(v);
    }

    private static void DestroyArguments(byte* buffer, int count, int size)
    {
        if (_variantDestroy == null) return;
        for (int i = 0; i < count; i++)
            _variantDestroy(buffer + i * size);
    }

    public static bool TryVariantCall(ref GdValue receiver, StringName method, ReadOnlySpan<GdValue> args, out GdValue result)
    {
        result = GdValue.Nil;
        if (!EnsureInitialized() || _variantCall == null) return false;

        int vSize = Unsafe.SizeOf<godot_variant>();
        byte* selfBuf = stackalloc byte[vSize];
        byte* retBuf = stackalloc byte[vSize];
        NativeMemory.Clear(retBuf, (nuint)vSize);

        byte* local = stackalloc byte[4 * (vSize + sizeof(nint))];
        byte* storage = args.Length <= 4 ? local : (byte*)NativeMemory.Alloc((nuint)args.Length, (nuint)(vSize + sizeof(nint)));
        void** argPtrs = args.IsEmpty ? null : (void**)storage;
        byte* argBuf = storage + args.Length * sizeof(nint);
        int filled = 0;
        bool selfOwned = false;
        try
        {
            WriteVariantCopy(receiver, selfBuf, vSize);
            selfOwned = true;
            for (int i = 0; i < args.Length; i++)
            {
                WriteVariantCopy(args[i], argBuf + i * vSize, vSize);
                argPtrs[i] = argBuf + i * vSize;
                filled++;
            }

            using var nativeName = VariantUtils.CreateFrom(method);
            var sn = nativeName.StringName;
            GdExtCallError err = default;
            _variantCall(selfBuf, &sn, argPtrs, args.Length, retBuf, &err);

            if (err.Error != 0)
            {
                if (_variantDestroy != null) _variantDestroy(retBuf);
                if (err.Error == 2 && receiver.GodotType == Variant.Type.Callable && method == "call")
                {
                    var bound = GdRuntime.CallBuiltinValue(receiver, "get_bound_arguments", []).AsArray();
                    var index = err.Argument - args.Length;
                    if (err.Argument >= 0 && index < bound.Count)
                    {
                        var type = index < 0 ? args[err.Argument].GodotType : bound[index].VariantType;
                        throw new ArgumentException($"Invalid type in function '{receiver.AsString()} (Callable)'. Cannot convert argument {err.Argument + 1} from {TypeName(type)} to {TypeName((Variant.Type)err.Expected)}.");
                    }
                }
                return false;
            }

            selfOwned = false;
            receiver = TakeVariantOwnership(selfBuf, vSize);
            result = TakeVariantOwnership(retBuf, vSize);
            return true;
        }
        finally
        {
            if (selfOwned && _variantDestroy != null) _variantDestroy(selfBuf);
            DestroyArguments(argBuf, filled, vSize);
            if (storage != local) NativeMemory.Free(storage);
        }
    }

    public static bool TryVariantCallStatic(Variant.Type type, StringName method, ReadOnlySpan<GdValue> args, out GdValue result)
    {
        result = GdValue.Nil;
        if (!EnsureInitialized() || _variantCallStatic == null) return false;

        int vSize = Unsafe.SizeOf<godot_variant>();
        byte* retBuf = stackalloc byte[vSize];
        NativeMemory.Clear(retBuf, (nuint)vSize);

        byte* local = stackalloc byte[4 * (vSize + sizeof(nint))];
        byte* storage = args.Length <= 4 ? local : (byte*)NativeMemory.Alloc((nuint)args.Length, (nuint)(vSize + sizeof(nint)));
        void** argPtrs = args.IsEmpty ? null : (void**)storage;
        byte* argBuf = storage + args.Length * sizeof(nint);
        int filled = 0;
        try
        {
            for (int i = 0; i < args.Length; i++)
            {
                WriteVariantCopy(args[i], argBuf + i * vSize, vSize);
                argPtrs[i] = argBuf + i * vSize;
                filled++;
            }

            using var nativeName = VariantUtils.CreateFrom(method);
            var sn = nativeName.StringName;
            GdExtCallError err = default;
            _variantCallStatic((int)type, &sn, argPtrs, args.Length, retBuf, &err);

            if (err.Error != 0)
            {
                if (_variantDestroy != null) _variantDestroy(retBuf);
                return false;
            }

            result = TakeVariantOwnership(retBuf, vSize);
            return true;
        }
        finally
        {
            DestroyArguments(argBuf, filled, vSize);
            if (storage != local) NativeMemory.Free(storage);
        }
    }

    public static bool TryVariantConstruct(Variant.Type type, ReadOnlySpan<GdValue> args, out GdValue result)
    {
        result = GdValue.Nil;
        if (!EnsureInitialized() || _variantConstruct == null) return false;

        int vSize = Unsafe.SizeOf<godot_variant>();
        byte* retBuf = stackalloc byte[vSize];
        NativeMemory.Clear(retBuf, (nuint)vSize);

        byte* local = stackalloc byte[4 * (vSize + sizeof(nint))];
        byte* storage = args.Length <= 4 ? local : (byte*)NativeMemory.Alloc((nuint)args.Length, (nuint)(vSize + sizeof(nint)));
        void** argPtrs = args.IsEmpty ? null : (void**)storage;
        byte* argBuf = storage + args.Length * sizeof(nint);
        int filled = 0;
        try
        {
            for (int i = 0; i < args.Length; i++)
            {
                WriteVariantCopy(args[i], argBuf + i * vSize, vSize);
                argPtrs[i] = argBuf + i * vSize;
                filled++;
            }

            GdExtCallError err = default;
            _variantConstruct((int)type, retBuf, argPtrs, args.Length, &err);

            if (err.Error != 0)
            {
                if (_variantDestroy != null) _variantDestroy(retBuf);
                return false;
            }

            result = TakeVariantOwnership(retBuf, vSize);
            return true;
        }
        finally
        {
            DestroyArguments(argBuf, filled, vSize);
            if (storage != local) NativeMemory.Free(storage);
        }
    }

    public static bool TryVariantEvaluate(int op, in GdValue a, in GdValue b, out GdValue result)
    {
        result = GdValue.Nil;
        if (!EnsureInitialized() || _variantEvaluate == null) return false;

        int vSize = Unsafe.SizeOf<godot_variant>();
        byte* aBuf = stackalloc byte[vSize];
        byte* bBuf = stackalloc byte[vSize];
        byte* retBuf = stackalloc byte[vSize];
        NativeMemory.Clear(retBuf, (nuint)vSize);
        WriteVariantCopy(a, aBuf, vSize);
        WriteVariantCopy(b, bBuf, vSize);
        byte valid = 0;
        try
        {
            _variantEvaluate(op, aBuf, bBuf, retBuf, &valid);
            if (valid == 0)
            {
                if (_variantDestroy != null) _variantDestroy(retBuf);
                return false;
            }
            result = TakeVariantOwnership(retBuf, vSize);
            return true;
        }
        finally
        {
            if (_variantDestroy != null)
            {
                _variantDestroy(aBuf);
                _variantDestroy(bBuf);
            }
        }
    }

    public static bool TryVariantGetNamed(in GdValue source, StringName key, out GdValue result)
    {
        result = GdValue.Nil;
        if (!EnsureInitialized() || _variantGetNamed == null) return false;

        int vSize = Unsafe.SizeOf<godot_variant>();
        byte* srcBuf = stackalloc byte[vSize];
        byte* retBuf = stackalloc byte[vSize];
        NativeMemory.Clear(retBuf, (nuint)vSize);
        WriteVariantCopy(source, srcBuf, vSize);
        using var nativeName = VariantUtils.CreateFrom(key);
        var sn = nativeName.StringName;
        byte valid = 0;
        try
        {
            _variantGetNamed(srcBuf, &sn, retBuf, &valid);
            if (valid == 0)
            {
                if (_variantDestroy != null) _variantDestroy(retBuf);
                return false;
            }
            result = TakeVariantOwnership(retBuf, vSize);
            return true;
        }
        finally
        {
            if (_variantDestroy != null) _variantDestroy(srcBuf);
        }
    }

    public static bool TryVariantSetNamed(ref GdValue target, StringName key, in GdValue value)
    {
        if (!EnsureInitialized() || _variantSetNamed == null) return false;

        int vSize = Unsafe.SizeOf<godot_variant>();
        byte* tgtBuf = stackalloc byte[vSize];
        byte* valBuf = stackalloc byte[vSize];
        WriteVariantCopy(target, tgtBuf, vSize);
        WriteVariantCopy(value, valBuf, vSize);
        using var nativeName = VariantUtils.CreateFrom(key);
        var sn = nativeName.StringName;
        byte valid = 0;
        bool tgtOwned = true;
        try
        {
            _variantSetNamed(tgtBuf, &sn, valBuf, &valid);
            if (valid == 0) return false;
            tgtOwned = false;
            target = TakeVariantOwnership(tgtBuf, vSize);
            return true;
        }
        finally
        {
            if (tgtOwned && _variantDestroy != null) _variantDestroy(tgtBuf);
            if (_variantDestroy != null) _variantDestroy(valBuf);
        }
    }

    public static bool TryVariantGetKeyed(in GdValue source, in GdValue key, out GdValue result)
    {
        result = GdValue.Nil;
        if (!EnsureInitialized() || _variantGetKeyed == null) return false;

        int vSize = Unsafe.SizeOf<godot_variant>();
        byte* srcBuf = stackalloc byte[vSize];
        byte* keyBuf = stackalloc byte[vSize];
        byte* retBuf = stackalloc byte[vSize];
        NativeMemory.Clear(retBuf, (nuint)vSize);
        WriteVariantCopy(source, srcBuf, vSize);
        WriteVariantCopy(key, keyBuf, vSize);
        byte valid = 0;
        try
        {
            _variantGetKeyed(srcBuf, keyBuf, retBuf, &valid);
            if (valid == 0)
            {
                if (_variantDestroy != null) _variantDestroy(retBuf);
                return false;
            }
            result = TakeVariantOwnership(retBuf, vSize);
            return true;
        }
        finally
        {
            if (_variantDestroy != null)
            {
                _variantDestroy(srcBuf);
                _variantDestroy(keyBuf);
            }
        }
    }

    public static bool TryVariantSetKeyed(ref GdValue target, in GdValue key, in GdValue value)
    {
        if (!EnsureInitialized() || _variantSetKeyed == null) return false;

        int vSize = Unsafe.SizeOf<godot_variant>();
        byte* tgtBuf = stackalloc byte[vSize];
        byte* keyBuf = stackalloc byte[vSize];
        byte* valBuf = stackalloc byte[vSize];
        WriteVariantCopy(target, tgtBuf, vSize);
        WriteVariantCopy(key, keyBuf, vSize);
        WriteVariantCopy(value, valBuf, vSize);
        byte valid = 0;
        bool tgtOwned = true;
        try
        {
            _variantSetKeyed(tgtBuf, keyBuf, valBuf, &valid);
            if (valid == 0) return false;
            tgtOwned = false;
            target = TakeVariantOwnership(tgtBuf, vSize);
            return true;
        }
        finally
        {
            if (tgtOwned && _variantDestroy != null) _variantDestroy(tgtBuf);
            if (_variantDestroy != null)
            {
                _variantDestroy(keyBuf);
                _variantDestroy(valBuf);
            }
        }
    }

    public static bool TryVariantGetIndexed(in GdValue source, long index, out GdValue result)
    {
        result = GdValue.Nil;
        if (!EnsureInitialized() || _variantGetIndexed == null) return false;

        int vSize = Unsafe.SizeOf<godot_variant>();
        byte* srcBuf = stackalloc byte[vSize];
        byte* retBuf = stackalloc byte[vSize];
        NativeMemory.Clear(retBuf, (nuint)vSize);
        WriteVariantCopy(source, srcBuf, vSize);
        byte valid = 0, oob = 0;
        try
        {
            _variantGetIndexed(srcBuf, index, retBuf, &valid, &oob);
            if (valid == 0 || oob != 0)
            {
                if (_variantDestroy != null) _variantDestroy(retBuf);
                return false;
            }
            result = TakeVariantOwnership(retBuf, vSize);
            return true;
        }
        finally
        {
            if (_variantDestroy != null) _variantDestroy(srcBuf);
        }
    }

    public static bool TryVariantSetIndexed(ref GdValue target, long index, in GdValue value)
    {
        if (!EnsureInitialized() || _variantSetIndexed == null) return false;

        int vSize = Unsafe.SizeOf<godot_variant>();
        byte* tgtBuf = stackalloc byte[vSize];
        byte* valBuf = stackalloc byte[vSize];
        WriteVariantCopy(target, tgtBuf, vSize);
        WriteVariantCopy(value, valBuf, vSize);
        byte valid = 0, oob = 0;
        bool tgtOwned = true;
        try
        {
            _variantSetIndexed(tgtBuf, index, valBuf, &valid, &oob);
            if (valid == 0 || oob != 0) return false;
            tgtOwned = false;
            target = TakeVariantOwnership(tgtBuf, vSize);
            return true;
        }
        finally
        {
            if (tgtOwned && _variantDestroy != null) _variantDestroy(tgtBuf);
            if (_variantDestroy != null) _variantDestroy(valBuf);
        }
    }

    public static string? TryVariantStringify(in GdValue value)
    {
        if (!EnsureInitialized() || _variantStringify == null) return null;

        int vSize = Unsafe.SizeOf<godot_variant>();
        byte* srcBuf = stackalloc byte[vSize];
        WriteVariantCopy(value, srcBuf, vSize);
        godot_string str = default;
        try
        {
            _variantStringify(srcBuf, &str);
            return Marshaling.ConvertStringToManaged(str);
        }
        finally
        {
            str.Dispose();
            if (_variantDestroy != null) _variantDestroy(srcBuf);
        }
    }

    public static bool TryParseVariantType(string name, out Variant.Type type)
    {
        type = name switch
        {
            "Nil" or "null" => Variant.Type.Nil,
            "bool" => Variant.Type.Bool,
            "int" => Variant.Type.Int,
            "float" => Variant.Type.Float,
            "String" => Variant.Type.String,
            "Vector2" => Variant.Type.Vector2,
            "Vector2i" => Variant.Type.Vector2I,
            "Rect2" => Variant.Type.Rect2,
            "Rect2i" => Variant.Type.Rect2I,
            "Vector3" => Variant.Type.Vector3,
            "Vector3i" => Variant.Type.Vector3I,
            "Transform2D" => Variant.Type.Transform2D,
            "Vector4" => Variant.Type.Vector4,
            "Vector4i" => Variant.Type.Vector4I,
            "Plane" => Variant.Type.Plane,
            "Quaternion" => Variant.Type.Quaternion,
            "AABB" or "Aabb" => Variant.Type.Aabb,
            "Basis" => Variant.Type.Basis,
            "Transform3D" => Variant.Type.Transform3D,
            "Projection" => Variant.Type.Projection,
            "Color" => Variant.Type.Color,
            "StringName" => Variant.Type.StringName,
            "NodePath" => Variant.Type.NodePath,
            "RID" or "Rid" => Variant.Type.Rid,
            "Object" => Variant.Type.Object,
            "Callable" => Variant.Type.Callable,
            "Signal" => Variant.Type.Signal,
            "Dictionary" => Variant.Type.Dictionary,
            "Array" => Variant.Type.Array,
            "PackedByteArray" => Variant.Type.PackedByteArray,
            "PackedInt32Array" => Variant.Type.PackedInt32Array,
            "PackedInt64Array" => Variant.Type.PackedInt64Array,
            "PackedFloat32Array" => Variant.Type.PackedFloat32Array,
            "PackedFloat64Array" => Variant.Type.PackedFloat64Array,
            "PackedStringArray" => Variant.Type.PackedStringArray,
            "PackedVector2Array" => Variant.Type.PackedVector2Array,
            "PackedVector3Array" => Variant.Type.PackedVector3Array,
            "PackedColorArray" => Variant.Type.PackedColorArray,
            "PackedVector4Array" => Variant.Type.PackedVector4Array,
            _ => (Variant.Type)(-1),
        };
        return (int)type >= 0;
    }

    public static string TypeName(Variant.Type type) => type switch
    {
        Variant.Type.Nil => "Nil",
        Variant.Type.Bool => "bool",
        Variant.Type.Int => "int",
        Variant.Type.Float => "float",
        Variant.Type.String => "String",
        Variant.Type.Vector2 => "Vector2",
        Variant.Type.Vector2I => "Vector2i",
        Variant.Type.Rect2 => "Rect2",
        Variant.Type.Rect2I => "Rect2i",
        Variant.Type.Vector3 => "Vector3",
        Variant.Type.Vector3I => "Vector3i",
        Variant.Type.Transform2D => "Transform2D",
        Variant.Type.Vector4 => "Vector4",
        Variant.Type.Vector4I => "Vector4i",
        Variant.Type.Plane => "Plane",
        Variant.Type.Quaternion => "Quaternion",
        Variant.Type.Aabb => "AABB",
        Variant.Type.Basis => "Basis",
        Variant.Type.Transform3D => "Transform3D",
        Variant.Type.Projection => "Projection",
        Variant.Type.Color => "Color",
        Variant.Type.StringName => "StringName",
        Variant.Type.NodePath => "NodePath",
        Variant.Type.Rid => "RID",
        Variant.Type.Object => "Object",
        Variant.Type.Callable => "Callable",
        Variant.Type.Signal => "Signal",
        Variant.Type.Dictionary => "Dictionary",
        Variant.Type.Array => "Array",
        Variant.Type.PackedByteArray => "PackedByteArray",
        Variant.Type.PackedInt32Array => "PackedInt32Array",
        Variant.Type.PackedInt64Array => "PackedInt64Array",
        Variant.Type.PackedFloat32Array => "PackedFloat32Array",
        Variant.Type.PackedFloat64Array => "PackedFloat64Array",
        Variant.Type.PackedStringArray => "PackedStringArray",
        Variant.Type.PackedVector2Array => "PackedVector2Array",
        Variant.Type.PackedVector3Array => "PackedVector3Array",
        Variant.Type.PackedColorArray => "PackedColorArray",
        Variant.Type.PackedVector4Array => "PackedVector4Array",
        _ => type.ToString(),
    };
}
