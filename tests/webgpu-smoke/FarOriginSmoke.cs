using Godot;
using Engine = twodog.Engine;

// At 1e7 m a float steps in whole metres. Double-precision emulation must render sub-centimetre camera offsets there
// exactly like at the origin; a runtime that drops the low halves collapses every offset onto one image.
internal sealed class FarOriginScene : IDisposable
{
    // Quarter-stripe steps; the last is 3/8 of the 4 cm period, so it moves the pattern visibly.
    private static readonly float[] Offsets = [0, 0.005f, 0.01f, 0.015f];
    // Even phases render at the origin, odd ones at the far origin, each offset in turn.
    // The browser smoke publishes it as dataset.phaseCount for .github/scripts/webgpu-mobile-smoke.mjs.
    public const int PhaseCount = 8;
    private readonly Node3D root = new();
    private readonly Camera3D camera = new() { Current = true };
    private readonly Godot.Environment environment = new() { BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = Colors.Black };
    private readonly ImageTexture texture;
    private readonly StandardMaterial3D material;
    private readonly QuadMesh mesh = new() { Size = new Vector2(1.28f, 1.28f) };

    public FarOriginScene(Node parent)
    {
        if (typeof(Vector3).GetField(nameof(Vector3.X))!.FieldType != typeof(double))
            throw new Exception("The far-origin smoke needs a double-precision runtime.");
        using var stripes = Image.CreateEmpty(64, 1, false, Image.Format.L8);
        for (int x = 0; x < 64; x++) stripes.SetPixel(x, 0, x % 2 == 0 ? Colors.White : Colors.Black);
        texture = ImageTexture.CreateFromImage(stripes);
        material = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoTexture = texture,
            TextureFilter = BaseMaterial3D.TextureFilterEnum.Nearest,
        };
        root.AddChild(new WorldEnvironment { Environment = environment });
        // 2 cm stripes, offset from the root by a non-ulp amount so the mesh's own low half matters too.
        root.AddChild(new MeshInstance3D { Mesh = mesh, MaterialOverride = material, Position = new Vector3(0.37f, 0, 0) });
        root.AddChild(camera);
        parent.AddChild(root);
    }

    public void Show(int phase)
    {
        root.Position = phase % 2 == 0 ? Vector3.Zero : new Vector3(1e7f, 0, -1e7f);
        camera.Position = new Vector3(0.37f + Offsets[phase / 2], 0, 0.5f);
    }

    public void Dispose()
    {
        root.Free();
        mesh.Dispose();
        material.Dispose();
        texture.Dispose();
        environment.Dispose();
    }
}

internal static class FarOriginSmoke
{
    public static void Run(Engine engine)
    {
        using var scene = new FarOriginScene(engine.Tree.Root);
        var images = new Image[FarOriginScene.PhaseCount];
        try
        {
            for (int phase = 0; phase < images.Length; phase++)
            {
                scene.Show(phase);
                for (int frame = 0; frame < 8; frame++)
                {
                    if (!engine.Update()) throw new Exception("Unexpected engine quit while rendering the far-origin scene.");
                    Thread.Sleep(20);
                }
                images[phase] = engine.Tree.Root.GetTexture().GetImage();
            }
            for (int phase = 0; phase < images.Length; phase += 2)
            {
                double difference = Difference(images[phase], images[phase + 1]);
                Console.WriteLine($"FAR_ORIGIN offset={phase / 2} difference={difference:F4}");
                if (difference > 0.02) throw new Exception($"The far-origin image differs from the origin at offset {phase / 2}: {difference:F4}.");
            }
            // Without visible motion between offsets, the comparison above could not detect lost precision.
            if (Difference(images[0], images[^2]) < 0.1) throw new Exception("The camera offsets did not move the stripes.");
        }
        finally
        {
            foreach (var image in images) image?.Dispose();
        }
    }

    private static double Difference(Image a, Image b)
    {
        double sum = 0;
        for (int y = 0; y < a.GetHeight(); y++)
            for (int x = 0; x < a.GetWidth(); x++)
                sum += Math.Abs(a.GetPixel(x, y).R - b.GetPixel(x, y).R);
        return sum / (a.GetWidth() * a.GetHeight());
    }
}
