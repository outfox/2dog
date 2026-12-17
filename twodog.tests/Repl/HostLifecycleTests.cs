using System.Reflection;
using System.Text;
using twodog.Repl;
using twodog.tests.EngineTests;

namespace twodog.tests.ReplTests;

[Collection(nameof(EngineRestartCollection))]
public class HostLifecycleTests
{
    private static readonly ConsoleKeyInfo RunKey = new('\r', ConsoleKey.Enter, false, false, true);
    private static IEnumerable<ConsoleKeyInfo> Type(string text) => text.Select(c => new ConsoleKeyInfo(c,
        char.IsLetterOrDigit(c) ? (ConsoleKey)char.ToUpperInvariant(c) : ConsoleKey.NoName, false, false, false));
    private static IEnumerable<ConsoleKeyInfo> Command(string text) => Type(text).Append(new('\r', ConsoleKey.Enter, false, false, false));
    private static IEnumerable<ConsoleKeyInfo> Code(string text) => Type(text).Append(RunKey);

    private static (int Exit, ScriptedTerminal Terminal) Run(string? input, IEnumerable<ConsoleKeyInfo>? keys = null, bool wait = false, Action<ScriptedTerminal>? created = null)
    {
        var game = typeof(showcase.CSharpTicker).Assembly;
        using var engine = new Engine("repl-host-lifetime", Engine.ResolveProjectDir(), "--headless") { CaptureErrors = true };
        ScriptedTerminal? terminal = null;
        var exit = ReplHost.Run(engine, token =>
        {
            terminal = new ScriptedTerminal(input, keys ?? [], wait ? token : null);
            created?.Invoke(terminal);
            return terminal;
        }, game);
        Assert.True(terminal!.Restored);
        Assert.Empty(engine.Errors.Drain());
        return (exit, terminal);
    }

    [Fact]
    public void ListeningHostExitsThroughItsLocalExitCommand()
    {
        var game = typeof(showcase.CSharpTicker).Assembly;
        using var engine = new Engine("repl-listener-exit", Engine.ResolveProjectDir(), "--headless") { CaptureErrors = true };
        using var terminal = new ScriptedTerminal(":exit\n", [], null);
        Assert.Equal(0, ReplHost.Run(engine, _ => terminal, ReplDiscoveryInit.PipeName(), game));
        Assert.True(terminal.Restored);
        Assert.Empty(engine.Errors.Drain());
    }

    [Fact]
    public void EngineCanQuitBeforeTheTerminalStarts()
    {
        var game = typeof(showcase.CSharpTicker).Assembly;
        using var engine = new Engine("repl-early-quit", Engine.ResolveProjectDir(), "--headless", "--quit") { CaptureErrors = true };
        using var terminal = new ScriptedTerminal(":exit\n", [], null);
        Assert.Equal(0, ReplHost.Run(engine, _ => terminal, game));
        Assert.Empty(engine.Errors.Drain());
    }

    [Fact]
    public void InteractiveTerminalEchoesSubmissionsAboveTheirResultsAndRemovesTheRegionOnExit()
    {
        var game = typeof(showcase.CSharpTicker).Assembly;
        using var engine = new Engine("repl-custom-terminal", Engine.ResolveProjectDir(), "--headless") { CaptureErrors = true };
        using var terminal = new ScriptedTerminal(null, Code("40+2").Concat(Command(":exit")), null);
        Assert.Equal(0, ReplHost.Run(engine, _ => terminal, game));
        var lines = terminal.Device.Text.Split('\n');
        var echo = Array.IndexOf(lines, "godot> 40+2");
        Assert.True(echo >= 0, terminal.Device.Text);
        Assert.Equal("→ 42", lines[echo + 1]);
        Assert.Equal("godot> :exit", lines[^1]);
        Assert.DoesNotContain(lines, line => line.Contains("Tab complete", StringComparison.Ordinal));
        Assert.True(terminal.Restored);
        Assert.Empty(engine.Errors.Drain());
    }

    [Fact]
    public void InteractiveHostRunsCommandsChangesScopeResetsCSharpAndRestoresTerminal()
    {
        var keys = Command(":help").Concat(Command(":multiline")).Concat(Command(":help"))
            .Concat(Command(":multiline")).Concat(Command(":clear"))
            .Concat(Code("")).Append(new('\x03', ConsoleKey.C, false, false, true))
            .Concat(Code("int retained = 42;")).Concat(Code("retained"))
            .Concat(Code("cd $Control")).Concat(Command("pwd")).Concat(Command("ls"))
            .Concat(Code("throw new OperationCanceledException();"))
            .Concat(Command(":reset")).Concat(Code("retained")).Concat(Command(":exit"));
        var (exit, terminal) = Run(null, keys);
        Assert.Equal(0, exit);
        Assert.Equal(1, terminal.Device.Clears);
        Assert.Contains("C# REPL", terminal.Stdout.ToString());
        Assert.Contains("42", terminal.Stdout.ToString());
        Assert.Contains("/root/Control", terminal.Stdout.ToString());
        Assert.Contains("CenterContainer", terminal.Stdout.ToString());
        Assert.Contains("Submission cancelled.", terminal.Stdout.ToString());
        Assert.Contains("C# session reset", terminal.Stdout.ToString());
        Assert.Contains("CS0103", terminal.Stderr.ToString());
        Assert.True(File.Exists(terminal.HistoryFile));
        var history = File.ReadAllLines(terminal.HistoryFile)
            .Select(line => Encoding.UTF8.GetString(Convert.FromBase64String(line))).ToArray();
        Assert.Contains("int retained = 42;", history);
        Assert.Contains("cd $Control", history);
        Assert.Contains(":exit", history);
        Assert.Equal(2, history.Count(entry => entry == ":help"));
        Assert.Equal(2, history.Count(entry => entry == ":multiline"));
        Assert.Contains(":clear", history);
        Assert.Contains("Enter  newline", terminal.Stdout.ToString());
        terminal.Dispose();
    }

    [Theory]
    [InlineData(":help\n:clear\n:multiline\n:reset\n40+2\n:exit\n", 0)]
    [InlineData(":help agents\n:exit\n", 0)]
    [InlineData(":auto\n:exit\nthis must not execute\n", 0)]
    [InlineData(":sh\n:exit\nthis must not execute\n", 0)]
    [InlineData(":cs\n:exit\nthis must not execute\n", 0)]
    [InlineData(":ai\n:exit\nthis must not execute\n", 0)]
    [InlineData("\n40+2\nls\nexit\n", 0)]
    [InlineData("var broken = ;\n40+2\n", 1)]
    [InlineData("if (true) {", 1)]
    [InlineData("", 0)]
    [InlineData("throw new OperationCanceledException();\n", 0)]
    public void RedirectedHostHandlesEofMultilineCommandsAndExitStatus(string input, int expected)
    {
        var (exit, terminal) = Run(input);
        using (terminal)
        {
            Assert.Equal(expected, exit);
            Assert.Equal(0, terminal.Device.Clears);
            Assert.DoesNotContain("Preparing C# completion...", terminal.Stdout.ToString());
            if (expected != 0) Assert.NotEmpty(terminal.Stderr.ToString());
            else Assert.Empty(terminal.Stderr.ToString());
            Assert.DoesNotContain("this must not execute", terminal.Stdout.ToString());
            if (input.Contains("40+2")) Assert.Contains("42", terminal.Stdout.ToString());
        }
    }

    [Fact]
    public void EngineQuitCancelsBlockedTerminalInputAndJoinsCleanup()
    {
        var (exit, terminal) = Run(null, Code("tree.Quit();"), wait: true);
        using (terminal) Assert.Equal(0, exit);
    }

    [Theory]
    [InlineData("40+2", 0)]
    [InlineData("var broken = ;", 1)]
    public void EngineQuitPreservesRedirectedExitStatusWhileInputRemainsOpen(string submission, int expected)
    {
        var game = typeof(showcase.CSharpTicker).Assembly;
        using var engine = new Engine("repl-open-stdin", Engine.ResolveProjectDir(), "--headless") { CaptureErrors = true };
        using var input = new OpenInput(submission + "\n");
        ScriptedTerminal? terminal = null;
        var quitRequested = false;
        var exit = ReplHost.Run(engine, _ =>
        {
            engine.Tree.ProcessFrame += () =>
            {
                // Input now reads ahead while work runs. Quit only after the first result,
                // preserving the test's independent-engine-quit scenario.
                if (!input.Waiting || terminal is null ||
                    !(expected == 0 ? terminal.Stdout.ToString().Contains("42") : terminal.Stderr.ToString().Contains("CS"))) return;
                quitRequested = true;
                engine.RequestQuit();
            };
            return terminal = new ScriptedTerminal("", [], null, input);
        }, game);
        using (var completedTerminal = Assert.IsType<ScriptedTerminal>(terminal))
        {
            Assert.True(quitRequested);
            Assert.True(input.Cancelled);
            Assert.True(completedTerminal.Restored);
            Assert.Equal(expected, exit);
            if (expected != 0) Assert.Contains("CS", completedTerminal.Stderr.ToString());
            else Assert.Contains("42", completedTerminal.Stdout.ToString());
        }
        Assert.Empty(engine.Errors.Drain());
    }

    [Fact]
    public void EngineQuitDrainsAwaitedSubmissionCleanupBeforeDisposingTheEngine()
    {
        var owner = Environment.CurrentManagedThreadId;
        var cleanupThread = 0;
        var liveRoot = false;
        ReplLifetimeProbe.OnCleanup = root =>
        {
            cleanupThread = Environment.CurrentManagedThreadId;
            liveRoot = Godot.GodotObject.IsInstanceValid(root) && root.IsInsideTree() && root.GetTree() is not null;
        };
        try
        {
            var (exit, terminal) = Run(null, Code("try { tree.Quit(); await Task.Delay(Timeout.Infinite, ct); } finally { await Task.Yield(); twodog.tests.ReplTests.ReplLifetimeProbe.Cleanup(root); }"), wait: true);
            using (terminal)
            {
                Assert.Equal(0, exit);
                Assert.Empty(terminal.Stderr.ToString());
                Assert.Equal(owner, cleanupThread);
                Assert.True(liveRoot);
            }
        }
        finally { ReplLifetimeProbe.OnCleanup = null; }
    }

    [Fact]
    public async Task ControlCCancelsAnInFlightSubmissionWhileTheEditorStaysLive()
    {
        using var started = new ManualResetEventSlim();
        ReplLifetimeProbe.OnStarted = started.Set;
        Task? cancel = null;
        try
        {
            var keys = Code("twodog.tests.ReplTests.ReplLifetimeProbe.Started(); await Task.Delay(TimeSpan.FromSeconds(5), ct);");
            var (exit, terminal) = Run(null, keys, wait: true, created: terminal => cancel = Task.Run(() =>
            {
                Assert.True(started.Wait(TimeSpan.FromSeconds(30), TestContext.Current.CancellationToken), "Submission did not begin.");
                // Typing continues while the submission runs. Ctrl+C abandons the draft and cancels the running and queued work.
                foreach (var key in Code("40+2").Concat(Type("draft")).Append(Keys.ControlC).Concat(Command(":exit"))) terminal.Press(key);
            }));
            using (terminal)
            {
                await cancel!;
                Assert.Equal(0, exit);
                Assert.Equal(2, terminal.Stdout.ToString().Split("Submission cancelled.").Length - 1);
                Assert.DoesNotContain("42", terminal.Stdout.ToString());
                Assert.Contains("godot> 40+2", terminal.Device.Text);
                Assert.Contains("godot> draft ^C", terminal.Device.Text);
                Assert.Empty(terminal.Stderr.ToString());
            }
        }
        finally { ReplLifetimeProbe.OnStarted = null; }
    }

    [Fact]
    public void PublicEntryPointUsesTheRedirectedSystemTerminal()
    {
        Assert.SkipUnless(Console.IsInputRedirected && Console.IsOutputRedirected,
            "The public system terminal requires redirected process streams; Console.SetIn does not redirect a terminal.");
        var original = Console.In;
        try
        {
            Console.SetIn(new StringReader(":exit\n"));
            var game = typeof(showcase.CSharpTicker).Assembly;
            using var engine = new Engine("repl-public-entry", Engine.ResolveProjectDir(), "--headless");
            Assert.Equal(0, ReplHost.Run(engine, game));
            Console.SetIn(new StringReader(":exit\n"));
            Assert.Equal(0, ReplHost.Run(["--headless"], args =>
            {
                Assert.Equal(["--headless"], args);
                return new Engine("repl-public-options", Engine.ResolveProjectDir(), args);
            }, game));
        }
        finally { Console.SetIn(original); }
    }

    [Fact]
    public async Task ListeningHostSurvivesConsoleEofAndClientExitUntilTheEngineQuits()
    {
        var game = typeof(showcase.CSharpTicker).Assembly;
        using var engine = new Engine("repl-listen-lifetime", Engine.ResolveProjectDir(), "--headless") { CaptureErrors = true };
        var name = ReplDiscoveryInit.PipeName();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        using var output = new StringWriter();
        Task? clients = null;
        ScriptedTerminal? terminal = null;
        var exit = ReplHost.Run(engine, _ =>
        {
            terminal = new ScriptedTerminal("", [], null);
            clients = Task.Run(async () =>
            {
                using var first = new StringReader("40+2\n");
                var originalInput = Console.In;
                var originalOutput = Console.Out;
                try
                {
                    Console.SetIn(first);
                    Console.SetOut(output);
                    Assert.Equal(0, ReplHost.Run(["--repl-connect", name], _ => throw new InvalidOperationException("A client must not create an engine.")));
                }
                finally { Console.SetIn(originalInput); Console.SetOut(originalOutput); }
                Assert.Contains("42", output.ToString());
                using var second = new StringReader("worlds.Add(\"lab\", \"res://playground.tscn\"); tree.Quit();\n");
                await ReplPipeClient.RunAsync(name, second, output, timeout.Token);
            }, timeout.Token);
            return terminal;
        }, name, game);
        await clients!;
        using (terminal!)
        {
            Assert.Equal(0, exit);
            Assert.True(terminal!.Restored);
            Assert.Contains("REPL listening", terminal.Stdout.ToString());
        }
        Assert.Empty(engine.Errors.Drain());
    }

    [Fact]
    public async Task EmptyHostCanBounceOnTheSamePipeWithFreshSessions()
    {
        Assert.SkipUnless(Console.IsInputRedirected && Console.IsOutputRedirected, "Requires redirected process streams.");
        var pipe = ReplDiscoveryInit.PipeName();
        var original = Console.In;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(45));
        var clients = new List<Task>();
        var file = ReplDiscovery.PathOf(pipe);
        var starts = 0;
        try
        {
            Console.SetIn(TextReader.Null);
            Assert.Equal(0, ReplHost.Run(["--repl-listen", pipe, "--repl-empty", "--headless", "--audio-driver", "Dummy",
                "--quit-after", "15000"], args =>
            {
                var first = ++starts == 1;
                clients.Add(Task.Run(async () =>
                {
                    while (!File.Exists(file)) await Task.Delay(10, timeout.Token);
                    var (_, sessions) = await ExecSessionTests.Request(pipe, new(ReplOps.Sessions), timeout.Token);
                    Assert.Empty(Assert.Single(sessions).Sessions!);
                    var (_, results) = await ExecSessionTests.Request(pipe, new(ReplOps.Exec, "lab", "scene == null"), timeout.Token);
                    Assert.Equal("true", Assert.Single(results).Text);
                    var command = first ? "restart" : "quit";
                    var request = ToolTests.CliConsole.Run("repl", command, "--pipe", pipe);
                    Assert.Equal(0, request.ExitCode);
                    Assert.Contains(command, request.Stdout);
                }, timeout.Token));
                return new Engine("repl-bounce", Engine.ResolveProjectDir(), args);
            }));
            await Task.WhenAll(clients);
            Assert.Equal(2, starts);
            Assert.False(File.Exists(file));
        }
        finally { Console.SetIn(original); }
    }

    [Fact]
    public async Task ListeningHostPublishesItselfForClientsUntilItExits()
    {
        var game = typeof(showcase.CSharpTicker).Assembly;
        using var engine = new Engine("repl-publish", Engine.ResolveProjectDir(), "--headless") { CaptureErrors = true };
        var name = ReplDiscoveryInit.PipeName();
        var file = ReplDiscovery.PathOf(name);
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(30));
        Task? client = null;
        ScriptedTerminal? terminal = null;
        var exit = ReplHost.Run(engine, _ =>
        {
            terminal = new ScriptedTerminal("", [], null);
            client = Task.Run(async () =>
            {
                while (!File.Exists(file)) await Task.Delay(10, timeout.Token);
                var host = twodog.cli.ReplHosts.Find(name, Environment.CurrentDirectory, ReplDiscovery.Root);
                Assert.Equal((ReplProtocol.Version, Environment.ProcessId), (host.Protocol, host.Pid));
                Assert.True(twodog.cli.ReplHosts.Contains(host.Project, Engine.ResolveProjectDir()), host.Project);
                Assert.Equal(Environment.ProcessPath, host.Client[0]);
                Assert.Equal("headless", host.Display);
                Assert.NotNull(host.InitialScene);
                await ExecSessionTests.Request(name, new(ReplOps.Exec, "kept", "world.Clear();"), timeout.Token);
                var (done, _) = await ExecSessionTests.Request(name, new(ReplOps.Quit), timeout.Token);
                Assert.Equal(ReplStatus.Ok, done.Status);
            }, timeout.Token);
            return terminal;
        }, name, game);
        await client!;
        using (terminal!) Assert.Equal(0, exit);
        Assert.False(File.Exists(file));
        Assert.Empty(engine.Errors.Drain());
    }

    [Fact]
    public void UnwritableDiscoveryDirectoryOnlyCostsTheHostItsListing()
    {
        var game = typeof(showcase.CSharpTicker).Assembly;
        var root = ReplDiscovery.Root;
        var blocked = Path.Combine(Path.GetTempPath(), "2dog-blocked-" + Guid.NewGuid().ToString("N"));
        File.WriteAllText(blocked, "a file where the directory belongs");
        try
        {
            ReplDiscovery.Root = blocked;
            using var engine = new Engine("repl-publish-failure", Engine.ResolveProjectDir(), "--headless") { CaptureErrors = true };
            using var terminal = new ScriptedTerminal(":exit\n", [], null);
            Assert.Equal(0, ReplHost.Run(engine, _ => terminal, ReplDiscoveryInit.PipeName(), game));
            Assert.Contains("Could not publish the REPL host", terminal.Stderr.ToString());
            Assert.Empty(engine.Errors.Drain());
        }
        finally
        {
            ReplDiscovery.Root = root;
            File.Delete(blocked);
        }
    }

    [Fact]
    public async Task ShutdownCanCancelAReadFromAnOpenSynchronousConsoleInput()
    {
        var original = Console.In;
        using var input = new BlockingInput();
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        try
        {
            Console.SetIn(input);
            var read = ReplHost.ReadSubmissionAsync(Console.In, stop.Token);
            await input.Started.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
            stop.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => read);
        }
        finally
        {
            input.Release.Set();
            Console.SetIn(original);
            await input.Completed.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void HostSwitchesModesAndPreservesModeThroughReset(bool interactive)
    {
        var inputs = new[] { "var ls = 42; var exit = 43;", ":cs", "ls", "exit", ":sh", "ls", ":ai", "tree.Quit();", ":reset", "tree.Quit();", ":auto", "exit" };
        var (exit, terminal) = interactive
            ? Run(null, inputs.SelectMany(Code))
            : Run(string.Join("\n", inputs) + "\n");
        using (terminal)
        {
            Assert.Equal(0, exit);
            Assert.Empty(terminal.Stderr.ToString());
            Assert.Contains("42", terminal.Stdout.ToString());
            Assert.Contains("43", terminal.Stdout.ToString());
            Assert.Contains("CenterContainer", terminal.Stdout.ToString());
            Assert.Equal(2, terminal.Stdout.ToString().Split(ReplModes.AgentReply).Length - 1);
            foreach (var mode in new[] { "cs", "sh", "ai", "auto" })
                Assert.Contains("Mode: :" + mode, terminal.Stdout.ToString());
        }
    }

    // Keep stdin open after its submitted line, as a pipe whose writer is still alive.
    private sealed class OpenInput(string text) : StringReader(text)
    {
        private bool waiting;
        public bool Waiting => Volatile.Read(ref waiting);
        public bool Cancelled { get; private set; }
        public override async ValueTask<string?> ReadLineAsync(CancellationToken cancellationToken)
        {
            var line = await base.ReadLineAsync(cancellationToken);
            if (line is not null) return line;
            Volatile.Write(ref waiting, true);
            // Bound a broken regression without pretending that an open pipe reached EOF.
            try { await Task.Delay(TimeSpan.FromSeconds(30), cancellationToken); }
            finally { Cancelled = cancellationToken.IsCancellationRequested; }
            return null;
        }
    }

    private sealed class BlockingInput : TextReader
    {
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public TaskCompletionSource Completed { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public ManualResetEventSlim Release { get; } = new();
        public override string? ReadLine()
        {
            Started.TrySetResult();
            try { Release.Wait(); return null; }
            finally { Completed.TrySetResult(); }
        }
        protected override void Dispose(bool disposing)
        {
            if (disposing) Release.Dispose();
            base.Dispose(disposing);
        }
    }
}

public class TerminalOutputTests
{
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public void OutputKeepsContentAndSeparatesOutputAndErrorColor(bool color, bool errorColor)
    {
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();
        var output = new ReplOutput(stdout, stderr, color, errorColor);
        output.Banner("res://main.tscn");
        output.Result("42");
        output.Result("/root/Control", NodeColors.Path("/root/Control"));
        output.Tree("tree\n");
        output.Tree("tree\n", new StyledText("tree\n"));
        output.InputMode(false);
        output.InputMode(true);
        output.Help(false);
        output.Help(true);
        output.Message("session message");
        output.Error("test error");
        Assert.Contains("Game scene", stdout.ToString());
        Assert.Contains("res://main.tscn", stdout.ToString());
        Assert.Contains("cp $Source $Parent", stdout.ToString());
        Assert.Contains("mv(...)", stdout.ToString());
        Assert.Contains("Accept a selection outside quoted path text", stdout.ToString());
        Assert.Contains("nonempty relative path outside quotes", stdout.ToString());
        Assert.Contains("Insert literally and finish any completion cycle", stdout.ToString());
        Assert.Equal(color, stdout.ToString().Contains('\x1b'));
        Assert.Equal(errorColor, stderr.ToString().Contains('\x1b'));
        Assert.Contains("test error", stderr.ToString());
        Assert.EndsWith(Environment.NewLine + Environment.NewLine, stderr.ToString());
    }

    [Theory]
    [InlineData("", null)]
    [InlineData("40+2", "40+2")]
    [InlineData("if (true) {\n40+2;\n}", "if (true) {\n40+2;\n}")]
    [InlineData("if (true) {", "if (true) {")]
    [InlineData(":help\n42", ":help")]
    [InlineData("if (true) {\n:cancel\n42", ":cancel")]
    public async Task RedirectedSubmissionUsesSyntaxAndPreservesIncompleteEof(string input, string? expected)
    {
        using var reader = new StringReader(input);
        var result = await ReplHost.ReadSubmissionAsync(reader, TestContext.Current.CancellationToken);
        Assert.Equal(expected, result?.TrimEnd().Replace("\r\n", "\n"));
    }

    [Fact]
    public async Task DispatcherPropagatesFailuresAndCallerCancellationWithoutExecutingCancelledActions()
    {
        using var dispatcher = new EngineDispatcher();
        var failure = dispatcher.InvokeAsync<int>(() => throw new InvalidOperationException("owner failure"), TestContext.Current.CancellationToken);
        var cancelled = dispatcher.InvokeAsync<int>(() => throw new OperationCanceledException(), TestContext.Current.CancellationToken);
        using var stop = new CancellationTokenSource();
        stop.Cancel();
        var called = false;
        var skipped = dispatcher.InvokeAsync(() => { called = true; return Task.FromResult(1); }, stop.Token);
        dispatcher.Pump();
        Assert.Equal("owner failure", (await Assert.ThrowsAsync<InvalidOperationException>(() => failure)).Message);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cancelled);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => skipped);
        Assert.False(called);
    }
}

// Public so a real Roslyn submission can report its lifecycle without replacing the engine dispatcher.
public static class ReplLifetimeProbe
{
    public static Action? OnStarted { get; set; }
    public static Action<Godot.Node>? OnCleanup { get; set; }
    public static void Started() => OnStarted?.Invoke();
    public static void Cleanup(Godot.Node root) => OnCleanup?.Invoke(root);
}
