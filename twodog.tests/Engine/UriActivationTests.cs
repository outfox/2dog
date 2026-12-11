using Microsoft.Win32;
using twodog;

namespace twodog.tests.EngineTests;

public class UriActivationTests
{
    [Fact]
    public void RuntimeRegistrationRequiresAValidScheme()
    {
        Assert.Throws<ArgumentException>(() => Engine.TryRegisterUriScheme(@"invalid\scheme"));
    }

    [Fact]
    public void RuntimeRegistrationUsesTheCurrentHostAndPreservesAnExistingHandler()
    {
        var scheme = $"twodog-test-{Guid.NewGuid():N}";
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
    [InlineData(true, "--verbose")]
    [InlineData(true, "--open-uri", "mygame://level/2")]
    [InlineData(false, "--open-uri")]
    [InlineData(false, "--open-uri", "https://example.org")]
    [InlineData(false, "--open-uri", "mygame://level/2", "--verbose")]
    public void StartupConsumesOnlyValidActivation(bool start, params string[] args)
    {
        var original = args;
        Assert.Equal(start, Engine.PrepareUriStartup("mygame", ref args));
        if (start && original[0] == "--open-uri")
            Assert.Empty(args);
        else
            Assert.Same(original, args);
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
