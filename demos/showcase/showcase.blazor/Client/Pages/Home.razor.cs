using Godot;
using Microsoft.AspNetCore.Components;
using twodog;
using Engine = twodog.Engine;

namespace showcase.blazor.Client.Pages;

// Blazor UI and Godot share one runtime: the panel reads engine state and pokes scene nodes directly.
public partial class Home : ComponentBase, IDisposable
{
    [Inject] private NavigationManager Navigation { get; set; } = null!;

    [SupplyParameterFromQuery(Name = "renderer")]
    public string? RenderingDriver { get; set; }

    [SupplyParameterFromQuery(Name = "method")]
    public string? RenderingMethod { get; set; }

    private IReadOnlyList<string>? RendererArgs => string.IsNullOrEmpty(RenderingMethod)
        ? null : ["--rendering-method", RenderingMethod];

    private GodotView? _view;
    private string _status = "Starting Godot...";
    private string _state = "starting";
    private string _godotVersion = "-";
    private string _twodogVersion = "-";
    private string _sceneName = "-";
    private string _fps = "-";
    private string _renderer = "-";
    private string _driver = "-";
    private long _frames;
    private float _spinSpeed = 1.8f; // radians per second
    private bool _paused;
    private bool _restartOnExit;
    private Node3D[] _whiteCubes = [];
    private static readonly Vector3 WhiteSpinAxis = new Vector3(1, 1, 0).Normalized();

    // The signal round trip: ticks out to the server, its pushes back into the scene's ServerSignal source.
    private ServerLink? _server;
    private ServerSignal? _serverSignal;
    private string _serverStatus = "connecting";
    private string _sent = "-";
    private string _received = "-";
    private int _receivedCount;

    private bool IsRunning => _view?.IsRunning == true;

    // The link outlives engine restarts: it belongs to the page, the ServerSignal node to one engine lifetime.
    protected override void OnInitialized()
    {
        _server = new ServerLink(new Uri(Navigation.BaseUri));
        _ = ListenToServer(_server);
    }

    private async Task ListenToServer(ServerLink server)
    {
        _serverStatus = "listening";
        try
        {
            await server.ListenAsync(OnServerSignal);
            _serverStatus = "stream ended";
        }
        catch (OperationCanceledException)
        {
            return; // the page is going away
        }
        catch (Exception exception)
        {
            _serverStatus = $"failed: {exception.Message}";
        }
        await InvokeAsync(StateHasChanged);
    }

    private void OnServerSignal(int count)
    {
        _received = $"{++_receivedCount} (last tick {count})";
        if (_serverSignal is { } source && GodotObject.IsInstanceValid(source))
            source.Relay(count);
        _ = InvokeAsync(StateHasChanged);
    }

    // A Godot signal handler: async void, so nothing may escape it.
    private async void ForwardTick(int count)
    {
        try
        {
            await _server!.SendAsync(count);
            _sent = $"tick {count}";
        }
        catch (OperationCanceledException)
        {
            // the page is going away
        }
        catch (Exception exception)
        {
            // The Sent row, not the stream status: the next successful send replaces it.
            _sent = $"tick {count} failed: {exception.Message}";
        }
    }

    public void Dispose() => _server?.Dispose();

    private void OnStarted(Engine engine)
    {
        var tree = engine.Tree;
        _status = "Running";
        _state = "running";
        _godotVersion = Godot.Engine.GetVersionInfo()["string"].AsString();
        _twodogVersion = Engine.Version.ToString();
        _renderer = RenderingServer.GetCurrentRenderingMethod();
        _driver = RenderingServer.GetCurrentRenderingDriverName();
        // Godot titles the page after application/config/name once it starts.
        DisplayServer.WindowSetTitle("2dog showcase — Blazor host");
        _sceneName = tree.CurrentScene?.Name ?? "-";
        // CI's restart probe reads this to tell the second lifetime's smoke pass from the first.
        JavaScriptBridge.Eval($"document.documentElement.setAttribute('data-twodog-lifetime', '{_view?.Lifetime ?? 0}')");
        JavaScriptBridge.Eval($"document.documentElement.setAttribute('data-twodog-renderer', '{_driver}')");

        // The blue cubes spin themselves via SpinningCube._Process (Godot side), the red ones via GDScript;
        // the white ones are plain MeshInstance3Ds this host drives from its frame callback.
        _whiteCubes = tree.CurrentScene?.GetNodeOrNull<Node3D>("Flair/WhiteCubes")?
            .GetChildren().OfType<Node3D>().ToArray() ?? [];

        // Out: every C# [Signal] tick goes to the server. Back: its pushes arrive as the ServerSignal source's signal.
        if (tree.CurrentScene?.GetNodeOrNull<CSharpTicker>("Signals/Sources/CSharpTicker") is { } ticker)
            ticker.Ticked += ForwardTick;
        _serverSignal = tree.CurrentScene?.GetNodeOrNull<ServerSignal>("Signals/Sources/ServerSignal");
        _serverSignal?.ShowRow(); // this host has a server: list the row the other hosts keep hidden

        RunSmoke(tree);
    }

    // The same API probe the web host runs; CI's headless browser waits for the marker it sets.
    private static void RunSmoke(SceneTree tree)
    {
        try
        {
            GodotApiSmoke.RunAll(tree);
            JavaScriptBridge.Eval("document.documentElement.setAttribute('data-twodog-smoke', 'passed')");
            Console.WriteLine("2DOG_WASM_SMOKE_PASSED");
        }
        catch (Exception exception)
        {
            Console.Error.WriteLine($"2DOG_WASM_SMOKE_FAILED: {exception}");
            JavaScriptBridge.Eval("document.documentElement.setAttribute('data-twodog-smoke', 'failed')");
        }
    }

    private void OnFrame()
    {
        _frames++;
        if (!_paused)
        {
            var delta = (float)(_view?.Tree?.Root.GetProcessDeltaTime() ?? 0);
            foreach (var cube in _whiteCubes)
                cube.Rotate(WhiteSpinAxis, _spinSpeed * delta);
        }
        // The panel re-renders at a few Hz; the engine keeps rendering every frame regardless.
        if (_frames % 30 != 0) return;
        _fps = Godot.Engine.GetFramesPerSecond().ToString("0");
        _ = InvokeAsync(StateHasChanged);
    }

    private async Task OnExited()
    {
        _status = "Godot quit.";
        _state = "stopped";
        _whiteCubes = [];
        _serverSignal = null;
        _paused = false;
        if (!_restartOnExit || _view is null) return;
        _restartOnExit = false;
        await _view.StartAsync();
    }

    private void RestartEngine()
    {
        if (_view is null) return;
        _restartOnExit = true;
        _view.Quit();
    }

    private void OnFailed(Exception exception)
    {
        _status = $"Failed: {exception.Message}";
        _state = "failed";
    }

    private void OnSpinSpeed(ChangeEventArgs e)
    {
        if (!float.TryParse(e.Value?.ToString(), System.Globalization.CultureInfo.InvariantCulture, out var speed))
            return;
        _spinSpeed = speed;
    }

    private void TogglePause()
    {
        if (_view?.Tree is not { } tree) return;
        _paused = !_paused;
        tree.Paused = _paused;
        (_status, _state) = _paused ? ("Paused", "paused") : ("Running", "running");
    }
}
