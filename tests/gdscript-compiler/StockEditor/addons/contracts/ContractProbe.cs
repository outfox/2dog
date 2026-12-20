#if TOOLS
using System;
using System.IO;
using Godot;
using StockEditor.Contracts;
using twodog.GdScript;

[Tool]
public partial class ContractProbe : EditorPlugin
{
    public override void _EnterTree()
    {
        using var source = new StreamReader(typeof(ContractProbe).Assembly.GetManifestResourceStream("ticker.gd")!);
        using var script = new GDScript { SourceCode = "@tool\n" + source.ReadToEnd() };
        if (script.Reload() != Error.Ok) throw new InvalidOperationException("Failed to load showcase ticker.");
        var target = script.New().AsGodotObject();
        try
        {
            var proxy = target.As<IGdscriptTicker>();
            long observed = -1;
            void OnTick(long value) => observed = value;
            proxy.Ticked += OnTick;
            var count = proxy.Tick();
            proxy.Ticked -= OnTick;
            if (count != 1 || proxy.Count != count || proxy.Tick() != 2 || observed != count)
                throw new InvalidOperationException("Ticker contract failed.");
            GD.Print("2DOG_EDITOR_CONTRACTS_PASSED");
        }
        finally
        {
            target.Free();
        }
    }
}
#endif
