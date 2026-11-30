using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Threading.Channels;

/// <summary>
/// A round trip through the server: the page posts every tick of the game's C# [Signal], and the server pushes the
/// count back to every open page as a Server-Sent Event, which the page re-emits in Godot (the signal table's server
/// row). The push goes to all pages, so a second tab doubles what each one receives.
/// </summary>
internal static class SignalRelay
{
    public static void MapSignalRelay(this WebApplication app)
    {
        var pages = new ConcurrentDictionary<Channel<int>, byte>();

        app.MapPost("/signals/{count:int}", (int count) =>
        {
            foreach (var page in pages.Keys) page.Writer.TryWrite(count);
            return Results.NoContent();
        });

        app.MapGet("/signals", (CancellationToken aborted) => TypedResults.ServerSentEvents(Listen(pages, aborted), "signal"));
    }

    private static async IAsyncEnumerable<int> Listen(ConcurrentDictionary<Channel<int>, byte> pages,
        [EnumeratorCancellation] CancellationToken aborted)
    {
        var channel = Channel.CreateUnbounded<int>();
        pages.TryAdd(channel, 0);
        try
        {
            await foreach (var count in channel.Reader.ReadAllAsync(aborted))
                yield return count;
        }
        finally
        {
            pages.TryRemove(channel, out _);
        }
    }
}
