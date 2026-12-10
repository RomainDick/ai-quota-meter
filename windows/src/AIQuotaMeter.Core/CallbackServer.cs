using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Web;

namespace AIQuotaMeter.Core;

internal sealed class CallbackServer : IDisposable
{
    private const int MaxRequestBytes = 16_384;
    private static readonly TimeSpan ReadTimeout = TimeSpan.FromSeconds(30);

    private readonly string path;
    private readonly string state;
    private readonly List<TcpListener> listeners = [];
    private readonly TaskCompletionSource<string> outcome = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly CancellationTokenSource stop = new();

    public CallbackServer(string path, string state)
    {
        this.path = path;
        this.state = state;
    }

    public int Start()
    {
        TcpListener primary;
        try
        {
            primary = new TcpListener(IPAddress.Loopback, 0);
            primary.Start();
        }
        catch (SocketException)
        {
            throw new ClaudeLoginException(ClaudeLoginFailure.Listener);
        }
        listeners.Add(primary);
        var port = ((IPEndPoint)primary.LocalEndpoint).Port;
        if (Socket.OSSupportsIPv6)
        {
            try
            {
                var secondary = new TcpListener(IPAddress.IPv6Loopback, port);
                secondary.Start();
                listeners.Add(secondary);
            }
            catch (SocketException)
            {
            }
        }
        foreach (var listener in listeners) _ = AcceptLoop(listener);
        return port;
    }

    public Task<string> Code => outcome.Task;

    public void Fail(ClaudeLoginException failure) => outcome.TrySetException(failure);

    public void Dispose()
    {
        stop.Cancel();
        foreach (var listener in listeners) listener.Stop();
        stop.Dispose();
    }

    private async Task AcceptLoop(TcpListener listener)
    {
        while (!stop.IsCancellationRequested)
        {
            TcpClient client;
            try
            {
                client = await listener.AcceptTcpClientAsync(stop.Token);
            }
            catch (Exception exception) when (exception is OperationCanceledException or SocketException or ObjectDisposedException)
            {
                return;
            }
            _ = Handle(client);
        }
    }

    private async Task Handle(TcpClient client)
    {
        using (client)
        {
            try
            {
                var stream = client.GetStream();
                var target = await ReadTarget(stream);
                if (target is null) return;
                await Respond(stream, target);
            }
            catch (Exception exception) when (exception is IOException or SocketException or OperationCanceledException or ObjectDisposedException)
            {
            }
        }
    }

    private async Task<string?> ReadTarget(NetworkStream stream)
    {
        using var deadline = Http.Deadline(ReadTimeout, stop.Token);
        var buffer = new byte[MaxRequestBytes];
        var length = 0;
        while (length < buffer.Length)
        {
            var read = await stream.ReadAsync(buffer.AsMemory(length), deadline.Token);
            if (read == 0) break;
            length += read;
            var text = Encoding.ASCII.GetString(buffer, 0, length);
            var end = text.IndexOf("\r\n", StringComparison.Ordinal);
            if (end < 0) continue;
            var parts = text[..end].Split(' ');
            return parts.Length >= 2 ? parts[1] : null;
        }
        return null;
    }

    private async Task Respond(NetworkStream stream, string target)
    {
        var query = target.IndexOf('?');
        var requestPath = query < 0 ? target : target[..query];
        if (requestPath != path)
        {
            await Write(stream, "404 Not Found", "Page introuvable", "");
            return;
        }
        var items = HttpUtility.ParseQueryString(query < 0 ? "" : target[(query + 1)..]);
        if (items["state"] != state)
        {
            await Write(stream, "400 Bad Request", "Réponse inattendue", "Relance la connexion depuis AI Quota Meter.");
            return;
        }
        if (items["code"] is { Length: > 0 } code)
        {
            await Write(stream, "200 OK", "AI Quota Meter est connecté à Claude", "Tu peux fermer cet onglet.");
            outcome.TrySetResult(code);
        }
        else
        {
            var reason = items["error_description"] ?? items["error"] ?? "sans code";
            await Write(stream, "200 OK", "Connexion refusée", reason);
            outcome.TrySetException(new ClaudeLoginException(ClaudeLoginFailure.Denied, reason));
        }
    }

    private static async Task Write(NetworkStream stream, string status, string title, string message)
    {
        var body = Encoding.UTF8.GetBytes(
            "<!doctype html><html lang=\"fr\"><head><meta charset=\"utf-8\"><title>AI Quota Meter</title></head>"
            + "<body style=\"font-family:'Segoe UI',sans-serif;text-align:center;margin-top:20vh\">"
            + $"<h2>{WebUtility.HtmlEncode(title)}</h2><p>{WebUtility.HtmlEncode(message)}</p></body></html>");
        var head = Encoding.ASCII.GetBytes($"HTTP/1.1 {status}\r\nContent-Type: text/html; charset=utf-8\r\nContent-Length: {body.Length}\r\nConnection: close\r\n\r\n");
        await stream.WriteAsync(head);
        await stream.WriteAsync(body);
        await stream.FlushAsync();
    }
}
