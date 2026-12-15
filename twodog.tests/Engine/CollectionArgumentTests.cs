using System.Reflection;
using System.Runtime.CompilerServices;
using Godot;
using twodog.Testing;
using twodog.Testing.Xunit;

namespace twodog.tests.EngineTests;

[Collection<HeadlessCollection>]
public class CollectionArgumentTests(HeadlessFixture godot)
{
    [Fact]
    [MethodImpl(MethodImplOptions.NoInlining | MethodImplOptions.AggressiveOptimization)]
    public void AddSurfaceKeepsCollectionArgumentsAliveUntilItReturns()
    {
        using var mesh = new ArrayMesh();
        var arrays = Triangle();
        var blendShapes = new Godot.Collections.Array<Godot.Collections.Array>();
        var lods = new Godot.Collections.Dictionary();

        var arraysRef = new WeakReference(arrays);
        var blendShapesRef = new WeakReference(blendShapes);
        var lodsRef = new WeakReference(lods);
        (bool Arrays, bool BlendShapes, bool Lods)? alive = null;

        // Changed runs synchronously inside the native call. Only the binding should still need the wrappers.
        mesh.Changed += () =>
        {
            GC.Collect();
            alive = (arraysRef.IsAlive, blendShapesRef.IsAlive, lodsRef.IsAlive);
        };

        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays, blendShapes, lods);

        Assert.Equal(1, mesh.GetSurfaceCount());
        Assert.NotNull(alive);
        Assert.True(alive.Value.Arrays);
        Assert.True(alive.Value.BlendShapes);
        Assert.True(alive.Value.Lods);
        Assert.Empty(godot.Errors.Drain());
    }

    [Fact]
    [MethodImpl(MethodImplOptions.NoInlining | MethodImplOptions.AggressiveOptimization)]
    public void AddSurfaceKeepsOmittedBlendShapesAndLodsAlive()
    {
        using var mesh = new ArrayMesh();
        using var arrays = Triangle();
        // Only the binding sees the defaults. Godot tracks the typed array's underlying Array and the Dictionary.
        var tracker = typeof(GodotObject).Assembly.GetType("Godot.DisposablesTracker", throwOnError: true)!;
        var property = tracker.GetProperty("OtherInstances", BindingFlags.Static | BindingFlags.NonPublic)!;
        var tracked = (IReadOnlyDictionary<WeakReference<IDisposable>, byte>)property.GetValue(null)!;
        var before = tracked.Keys.ToHashSet();
        (bool BlendShapes, bool Lods)? alive = null;
        mesh.Changed += () =>
        {
            // The tracker's long weak references survive collection until finalization. Use short ones here.
            var defaults = tracked.Keys.Except(before)
                .Select(reference => new WeakReference(reference.TryGetTarget(out var owner) ? owner : null))
                .ToArray();
            GC.Collect();
            alive = (defaults.Any(r => r.Target is Godot.Collections.Array),
                     defaults.Any(r => r.Target is Godot.Collections.Dictionary));
        };

        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays);

        Assert.Equal(1, mesh.GetSurfaceCount());
        Assert.NotNull(alive);
        Assert.True(alive.Value.BlendShapes);
        Assert.True(alive.Value.Lods);
        Assert.Empty(godot.Errors.Drain());
    }

    private static Godot.Collections.Array Triangle()
    {
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = new[] { Vector3.Zero, Vector3.Right, Vector3.Up };
        return arrays;
    }
}
