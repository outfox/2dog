using twodog;

namespace twodog.tests.EngineTests;

public class UriActivationTests
{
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
