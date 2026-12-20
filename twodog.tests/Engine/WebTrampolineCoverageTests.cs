using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;

namespace twodog.tests.EngineTests;

// On wasm every managed-to-native transition needs a trampoline compiled at publish time, keyed by a
// signature cookie (return char + one char per arg: i=ptr/int32, l=int64, f=float, d=double, v=void).
// 'delegate* unmanaged' calli gets no trampolines generated automatically, so twodog.WebTrampolines
// must declare every shape NativeFuncs can invoke; a missing shape aborts web builds at runtime
// (mono aot-runtime-wasm.c, "<disabled>" g_error).
public class WebTrampolineCoverageTests
{
    private static Type TwodogTrampolines => typeof(Engine).Assembly
        .GetType("twodog.WebTrampolines", throwOnError: true)!;

    [Theory]
    [InlineData("godotsharp_stack_info_vector_resize")]
    [InlineData("godotsharp_internal_signal_awaiter_connect")]
    [InlineData("godotsharp_array_resize")]
    public void NativeErrorResults_MatchInt32Abi(string name)
    {
        // Matching two managed declarations is insufficient: both used to declare Error : long
        // even though runtime_interop.cpp returns int32_t, reading a stale upper word on wasm.
        var method = typeof(Godot.NativeInterop.NativeFuncs).GetMethod(name,
            BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)!;
        Assert.Equal(typeof(int), method.ReturnType);
    }

    [Fact]
    public void TwodogTrampolines_CoverNativeFuncsAndGdScriptBridge()
    {
        var declared = TrampolineDelegates(TwodogTrampolines)
            .Select(t => t.GetMethod("Invoke")!)
            .Select(invoke => Cookie(
                TypeChar(invoke.ReturnType),
                invoke.GetParameters().Select(p => TypeChar(p.ParameterType))))
            .ToHashSet();
        var missing = NeededCookies().Where(kv => !declared.Contains(kv.Key)).ToList();
        Assert.True(missing.Count == 0,
            "twodog.engine/WebTrampolines.cs is missing trampoline shapes: " +
            string.Join(", ", missing.Select(kv => $"{kv.Key} (e.g. {kv.Value})")));
    }

    [Fact]
    public void TwodogTrampolineDelegates_CarryUnmanagedFunctionPointer()
    {
        // Without the attribute the wasm publish scan ignores the delegate and generates nothing.
        var unattributed = TrampolineDelegates(TwodogTrampolines)
            .Where(t => t.GetCustomAttribute<UnmanagedFunctionPointerAttribute>() is null)
            .Select(t => t.Name)
            .ToList();
        Assert.True(unattributed.Count == 0,
            $"Trampoline delegates missing [UnmanagedFunctionPointer]: {string.Join(", ", unattributed)}");
    }

    private static Dictionary<string, string> NeededCookies()
    {
        var cookies = new Dictionary<string, string>();
        var methods = typeof(Godot.NativeInterop.NativeFuncs)
            .GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
            .Where(m => m.Name.StartsWith("godotsharp_", StringComparison.Ordinal));
        foreach (var method in methods)
            cookies.TryAdd(
                Cookie(TypeChar(method.ReturnType), method.GetParameters().Select(p => TypeChar(p.ParameterType))),
                method.Name);
        foreach (var field in typeof(twodog.GdScript.GdNativeBridge).GetFields(BindingFlags.Static | BindingFlags.NonPublic))
        {
            var type = field.FieldType;
            if (type.IsUnmanagedFunctionPointer)
                cookies.TryAdd(Cookie(TypeChar(type.GetFunctionPointerReturnType()),
                    type.GetFunctionPointerParameterTypes().Select(TypeChar)), field.Name);
        }
        return cookies;
    }

    private static IEnumerable<Type> TrampolineDelegates(Type container) => container
        .GetNestedTypes(BindingFlags.Public | BindingFlags.NonPublic)
        .Where(t => t.IsSubclassOf(typeof(MulticastDelegate)));

    private static string Cookie(char ret, IEnumerable<char> args)
    {
        var sb = new StringBuilder();
        // Non-enum struct returns lower to void plus a hidden ret-buffer pointer argument.
        sb.Append(ret == 'S' ? "vi" : ret.ToString());
        foreach (var c in args)
        {
            if (c is 'S' or 'v')
                throw new NotSupportedException(
                    "By-value struct arguments have no verified wasm signature mapping; " +
                    "check mono's type_to_c before teaching this test about them.");
            sb.Append(c);
        }
        return sb.ToString();
    }

    private static char TypeChar(Type type)
    {
        if (type == typeof(void)) return 'v';
        if (type.IsByRef || type.IsPointer || type.IsFunctionPointer
            || type == typeof(IntPtr) || type == typeof(UIntPtr)) return 'i';
        // The callbacks generator marshals string parameters to godot_string passed byref.
        if (type == typeof(string)) return 'i';
        if (type.IsEnum) type = Enum.GetUnderlyingType(type);
        if (type == typeof(long) || type == typeof(ulong)) return 'l';
        if (type == typeof(float)) return 'f';
        if (type == typeof(double)) return 'd';
        if (type == typeof(bool) || type == typeof(char) || type == typeof(sbyte) || type == typeof(byte)
            || type == typeof(short) || type == typeof(ushort) || type == typeof(int) || type == typeof(uint)) return 'i';
        if (type.IsValueType) return 'S';
        throw new NotSupportedException($"Unmapped type '{type}' in native signature.");
    }
}
