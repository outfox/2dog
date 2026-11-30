using Microsoft.AspNetCore.Components.WebAssembly.Http;

namespace showcase.blazor.Client;

/// <summary>
/// The page's line to its server (the server project's SignalRelay): posts what the game emits and streams back what
/// the server pushes, as Server-Sent Events. Plain HttpClient on both legs, so the browser's fetch carries them.
/// </summary>
public sealed class ServerLink(Uri serverAddress) : IDisposable
{
    private readonly HttpClient _http = new() { BaseAddress = serverAddress };
    private readonly CancellationTokenSource _closed = new();

    public async Task SendAsync(int count)
    {
        using var response = await _http.PostAsync($"signals/{count}", null, _closed.Token);
        response.EnsureSuccessStatusCode();
    }

    /// <summary>Calls <paramref name="received"/> with each pushed count until the stream ends or the link closes.</summary>
    public async Task ListenAsync(Action<int> received)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, "signals");
        request.SetBrowserResponseStreamingEnabled(true); // hand lines over as they arrive, not at the end
        using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, _closed.Token);
        response.EnsureSuccessStatusCode();
        using var reader = new StreamReader(await response.Content.ReadAsStreamAsync(_closed.Token));
        while (await reader.ReadLineAsync(_closed.Token) is { } line)
            if (line.StartsWith("data:", StringComparison.Ordinal) && int.TryParse(line.AsSpan(5), out var count))
                received(count);
    }

    public void Dispose()
    {
        _closed.Cancel();
        _http.Dispose();
        _closed.Dispose();
    }
}
