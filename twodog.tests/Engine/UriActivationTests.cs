using System.Collections.Concurrent;
using Microsoft.Win32;
using twodog;

namespace twodog.tests.EngineTests;

public class UriActivationTests
{
    private static string UniqueScheme() => $"twodog-test-{Guid.NewGuid():N}";

    [Fact]
    public void RuntimeRegistrationRequiresAValidScheme()
    {
        Assert.Throws<ArgumentException>(() => Engine.TryRegisterUriScheme(@"invalid\scheme"));
    }

    [Fact]
    public void RuntimeRegistrationUsesTheCurrentHostAndPreservesAnExistingHandler()
    {
        var scheme = UniqueScheme();
        var executable = Environment.ProcessPath;
        if (!OperatingSystem.IsWindows() || executable is null ||
            string.Equals(Path.GetFileName(executable), "dotnet.exe", StringComparison.OrdinalIgnoreCase))
        {
            Assert.False(Engine.TryRegisterUriScheme(scheme));
            return;
        }

        var key = @"Software\Classes\" + scheme;
        try
        {
            Assert.True(Engine.TryRegisterUriScheme(scheme));
            Assert.True(Engine.TryRegisterUriScheme(scheme));
            using var command = Registry.CurrentUser.OpenSubKey(key + @"\shell\open\command", writable: true);
            Assert.NotNull(command);
            Assert.Equal($"\"{executable}\" --open-uri \"%1\"", command.GetValue(""));
            command.SetValue("", "another handler");
            Assert.False(Engine.TryRegisterUriScheme(scheme));
            Assert.Equal("another handler", command.GetValue(""));
        }
        finally
        {
            Registry.CurrentUser.DeleteSubKeyTree(key, throwOnMissingSubKey: false);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TemplateStartupKeepsTheFirstHostUntilItDisappears(bool removeDirectory)
    {
        if (!OperatingSystem.IsWindows() || Environment.ProcessPath is not { } current ||
            string.Equals(Path.GetFileName(current), "dotnet.exe", StringComparison.OrdinalIgnoreCase)) return;

        var scheme = UniqueScheme();
        var key = @"Software\Classes\" + scheme;
        var folder = Directory.CreateTempSubdirectory("2dog host ");
        var first = Path.Combine(folder.FullName, Path.GetFileName(current));
        try
        {
            string[] args = [];
            Assert.True(Engine.PrepareUriStartup(scheme, ref args, registerOnStartup: true));
            using var command = Registry.CurrentUser.OpenSubKey(key + @"\shell\open\command", writable: true);
            Assert.NotNull(command);
            var expected = $"\"{current}\" --open-uri \"%1\"";
            Assert.Equal(expected, command.GetValue(""));

            File.WriteAllBytes(first, []);
            Engine.RegisterUriScheme(scheme, first);
            Assert.True(Engine.PrepareUriStartup(scheme, ref args, registerOnStartup: true));
            Assert.Equal($"\"{first}\" --open-uri \"%1\"", command.GetValue(""));

            File.Delete(first);
            if (removeDirectory) folder.Delete();
            Assert.True(Engine.PrepareUriStartup(scheme, ref args, registerOnStartup: true));
            Assert.Equal(expected, command.GetValue(""));

            var other = $"\"{first}.other.exe\" --open-uri \"%1\"";
            command.SetValue("", other);
            Assert.False(Engine.TryRegisterUriScheme(scheme));
            Assert.Equal(other, command.GetValue(""));

            args = ["--register-uri"];
            Assert.False(Engine.PrepareUriStartup(scheme, ref args, registerOnStartup: true));
            Assert.Equal(expected, command.GetValue(""));
        }
        finally
        {
            Engine.StopUriListener();
            Registry.CurrentUser.DeleteSubKeyTree(key, throwOnMissingSubKey: false);
            if (File.Exists(first)) File.Delete(first);
            if (Directory.Exists(folder.FullName)) folder.Delete();
        }
    }

    [Fact]
    public void AutomaticRegistrationRequiresOptInAndSkipsHeadlessAndInvalidLaunches()
    {
        if (!OperatingSystem.IsWindows()) return;
        var scheme = UniqueScheme();
        var key = @"Software\Classes\" + scheme;
        try
        {
            string[] args = [];
            Assert.True(Engine.PrepareUriStartup(scheme, ref args));
            Assert.Null(Registry.CurrentUser.OpenSubKey(key));
            foreach (var headless in new string[][] { ["--headless"], ["--display-driver", "headless"], ["--display-driver=headless"] })
            {
                args = headless;
                Assert.True(Engine.PrepareUriStartup(scheme, ref args, registerOnStartup: true));
                Assert.Null(Registry.CurrentUser.OpenSubKey(key));
            }
            args = ["--open-uri", "invalid"];
            Assert.False(Engine.PrepareUriStartup(scheme, ref args, registerOnStartup: true));
            Assert.Null(Registry.CurrentUser.OpenSubKey(key));
        }
        finally
        {
            Engine.StopUriListener();
            Registry.CurrentUser.DeleteSubKeyTree(key, throwOnMissingSubKey: false);
        }
    }

    [Fact]
    public void StartupValidatesSchemeAndMode()
    {
        string[] args = [];
        Assert.Throws<ArgumentException>(() => Engine.PrepareUriStartup(@"invalid\scheme", ref args));
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            Engine.PrepareUriStartup("mygame", ref args, (UriActivationMode)99));
    }

    [Theory]
    [InlineData(UriActivationMode.ReuseRunningInstance, true, "--verbose")]
    [InlineData(UriActivationMode.ReuseRunningInstance, true, "--open-uri", "{scheme}://level/2")]
    [InlineData(UriActivationMode.ReuseRunningInstance, false, "--open-uri")]
    [InlineData(UriActivationMode.ReuseRunningInstance, false, "--open-uri", "https://example.org")]
    [InlineData(UriActivationMode.ReuseRunningInstance, false, "--open-uri", "{scheme}://level/2", "--verbose")]
    [InlineData(UriActivationMode.NewInstance, true, "--verbose")]
    [InlineData(UriActivationMode.NewInstance, true, "--open-uri", "{scheme}://level/2")]
    [InlineData(UriActivationMode.NewInstance, false, "--open-uri")]
    [InlineData(UriActivationMode.NewInstance, false, "--open-uri", "https://example.org")]
    [InlineData(UriActivationMode.NewInstance, false, "--open-uri", "{scheme}://level/2", "--verbose")]
    public void StartupConsumesOnlyValidActivation(UriActivationMode mode, bool start, params string[] rawArgs)
    {
        var scheme = UniqueScheme();
        var args = rawArgs.Select(a => a.Replace("{scheme}", scheme, StringComparison.Ordinal)).ToArray();
        var original = args;
        try
        {
            Assert.Equal(start, Engine.PrepareUriStartup(scheme, ref args, mode));
            if (start && original[0] == "--open-uri")
                Assert.Empty(args);
            else
                Assert.Same(original, args);
        }
        finally
        {
            Engine.StopUriListener();
        }
    }

    [Fact]
    public void ReuseRunningInstanceHandsOffToRunningListener()
    {
        var scheme = UniqueScheme();
        var links = new[]
        {
            $"{scheme}://level/1?mode=coop#spawn",
            $"{scheme}://world/a%20b?q=1&q=2",
            $"{scheme}://level/3",
            $"{scheme}://level/4",
            $"{scheme}://level/5",
        };
        var received = new ConcurrentQueue<string>();
        void Record(Uri uri) => received.Enqueue(uri.OriginalString);

        Engine.UriOpened += Record;
        try
        {
            string[] normalArgs = ["--verbose"];
            Assert.True(Engine.PrepareUriStartup(scheme, ref normalArgs));
            Assert.Equal(["--verbose"], normalArgs);

            for (var i = 0; i < links.Length; i++)
            {
                var openArgs = new[] { "--open-uri", links[i] };
                var targetScheme = i % 2 == 0 ? scheme : scheme.ToUpperInvariant();
                Assert.False(Engine.PrepareUriStartup(targetScheme, ref openArgs));
                if (i == 1) Thread.Sleep(15);
            }

            Assert.Equal(links, received.ToArray());
        }
        finally
        {
            Engine.StopUriListener();
            Engine.UriOpened -= Record;
        }
    }

    [Fact]
    public void ReuseRunningInstanceColdUriLaunchStartsListenerForLaterLinks()
    {
        var scheme = UniqueScheme();
        var firstLink = $"{scheme}://first";
        var secondLink = $"{scheme}://second";
        var received = new ConcurrentQueue<string>();
        void Record(Uri uri) => received.Enqueue(uri.OriginalString);

        Engine.UriOpened += Record;
        try
        {
            string[] firstArgs = ["--open-uri", firstLink];
            Assert.True(Engine.PrepareUriStartup(scheme, ref firstArgs));
            Assert.Empty(firstArgs);

            string[] secondArgs = ["--open-uri", secondLink];
            Assert.False(Engine.PrepareUriStartup(scheme, ref secondArgs));

            Assert.Equal([firstLink, secondLink], received.ToArray());
        }
        finally
        {
            Engine.StopUriListener();
            Engine.UriOpened -= Record;
        }
    }

    [Fact]
    public void ReuseRunningInstanceIgnoresInvalidUriWithoutNotifyingRunningListener()
    {
        var scheme = UniqueScheme();
        var received = new ConcurrentQueue<string>();
        void Record(Uri uri) => received.Enqueue(uri.OriginalString);

        Engine.UriOpened += Record;
        try
        {
            string[] normalArgs = [];
            Assert.True(Engine.PrepareUriStartup(scheme, ref normalArgs));

            string[][] invalidCases =
            [
                ["--open-uri"],
                ["--open-uri", "https://example.org"],
                ["--open-uri", $"{scheme}://ok", "--extra"],
            ];
            foreach (var testCase in invalidCases)
            {
                var args = testCase;
                Assert.False(Engine.PrepareUriStartup(scheme, ref args));
                Assert.Same(testCase, args);
            }

            Assert.Empty(received);
        }
        finally
        {
            Engine.StopUriListener();
            Engine.UriOpened -= Record;
        }
    }

    [Theory]
    [InlineData("--headless")]
    [InlineData("--display-driver", "headless")]
    [InlineData("--display-driver=headless")]
    public void HeadlessStartupDoesNotListenForUriHandoff(params string[] headlessArgs)
    {
        var scheme = UniqueScheme();
        var link = $"{scheme}://level/1";
        var received = new ConcurrentQueue<string>();
        void Record(Uri uri) => received.Enqueue(uri.OriginalString);

        Engine.UriOpened += Record;
        try
        {
            var startupArgs = headlessArgs;
            Assert.True(Engine.PrepareUriStartup(scheme, ref startupArgs));

            string[] openArgs = ["--open-uri", link];
            Assert.True(Engine.PrepareUriStartup(scheme, ref openArgs));
            Assert.Empty(openArgs);
            Assert.Equal([link], received.ToArray());
        }
        finally
        {
            Engine.StopUriListener();
            Engine.UriOpened -= Record;
        }
    }

    [Fact]
    public void NewInstanceModeDoesNotListenOrHandOff()
    {
        var scheme = UniqueScheme();
        var firstLink = $"{scheme}://first";
        var secondLink = $"{scheme}://second";
        var received = new ConcurrentQueue<string>();
        void Record(Uri uri) => received.Enqueue(uri.OriginalString);

        Engine.UriOpened += Record;
        try
        {
            // A normal launch in NewInstance mode starts no pipe listener.
            string[] newInstanceStart = [];
            Assert.True(Engine.PrepareUriStartup(scheme, ref newInstanceStart, UriActivationMode.NewInstance));

            // So a later default launch handles the link itself and claims the pipe.
            string[] firstOpen = ["--open-uri", firstLink];
            Assert.True(Engine.PrepareUriStartup(scheme, ref firstOpen));
            Assert.Empty(firstOpen);

            // Even with a live listener, an explicit NewInstance launch does not hand off.
            string[] secondOpen = ["--open-uri", secondLink];
            Assert.True(Engine.PrepareUriStartup(scheme, ref secondOpen, UriActivationMode.NewInstance));
            Assert.Empty(secondOpen);

            Assert.Equal([firstLink, secondLink], received.ToArray());
        }
        finally
        {
            Engine.StopUriListener();
            Engine.UriOpened -= Record;
        }
    }

    [Fact]
    public void StopUriListenerStopsAcceptingHandoffs()
    {
        var scheme = UniqueScheme();
        var handedOff = $"{scheme}://handed-off";
        var afterStop = $"{scheme}://after-stop";
        var received = new ConcurrentQueue<string>();
        void Record(Uri uri) => received.Enqueue(uri.OriginalString);

        Engine.UriOpened += Record;
        try
        {
            string[] normalArgs = [];
            Assert.True(Engine.PrepareUriStartup(scheme, ref normalArgs));

            string[] firstOpen = ["--open-uri", handedOff];
            Assert.False(Engine.PrepareUriStartup(scheme, ref firstOpen));

            Engine.StopUriListener();

            string[] secondOpen = ["--open-uri", afterStop];
            Assert.True(Engine.PrepareUriStartup(scheme, ref secondOpen));
            Assert.Empty(secondOpen);

            Assert.Equal([handedOff, afterStop], received.ToArray());
        }
        finally
        {
            Engine.StopUriListener();
            Engine.UriOpened -= Record;
        }
    }

    [Fact]
    public void ThrowingHandlerDoesNotBreakUriPipeListener()
    {
        var scheme = UniqueScheme();
        var firstLink = $"{scheme}://boom";
        var secondLink = $"{scheme}://recovered";
        var received = new ConcurrentQueue<string>();
        var threw = false;

        void Flaky(Uri uri)
        {
            if (!threw)
            {
                threw = true;
                throw new InvalidOperationException("Simulated URI handler failure.");
            }
            received.Enqueue("flaky:" + uri.OriginalString);
        }

        void Steady(Uri uri) => received.Enqueue("steady:" + uri.OriginalString);

        Engine.UriOpened += Flaky;
        Engine.UriOpened += Steady;
        try
        {
            string[] normalArgs = [];
            Assert.True(Engine.PrepareUriStartup(scheme, ref normalArgs));

            string[] firstOpen = ["--open-uri", firstLink];
            Assert.False(Engine.PrepareUriStartup(scheme, ref firstOpen));

            string[] secondOpen = ["--open-uri", secondLink];
            Assert.False(Engine.PrepareUriStartup(scheme, ref secondOpen));

            Assert.Equal(
                [$"steady:{firstLink}", $"flaky:{secondLink}", $"steady:{secondLink}"],
                received.ToArray());
        }
        finally
        {
            Engine.StopUriListener();
            Engine.UriOpened -= Flaky;
            Engine.UriOpened -= Steady;
        }
    }

    [Fact]
    public void DispatchDeliversOnlyTheExpectedSchemeAndPreservesOriginalText()
    {
        const string link = "mygame://world/a%20b?q=1&q=2#spawn";
        var received = new List<string>();
        void Record(Uri uri) => received.Add(uri.OriginalString);
        Engine.UriOpened += Record;
        try
        {
            Assert.False(Engine.DispatchUri("mygame", "relative"));
            Assert.False(Engine.DispatchUri("mygame", "https://example.org"));
            Assert.True(Engine.DispatchUri("MyGame", link));
            Assert.Equal(new[] { link }, received);
        }
        finally
        {
            Engine.UriOpened -= Record;
        }
    }
}
