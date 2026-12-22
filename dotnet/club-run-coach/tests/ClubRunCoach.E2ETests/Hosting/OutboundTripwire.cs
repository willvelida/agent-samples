using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace ClubRunCoach.E2ETests.Hosting;

/// <summary>
/// A local HTTP proxy that never forwards anything. The default suite points <c>web</c>'s
/// <c>HTTP_PROXY</c>, <c>HTTPS_PROXY</c> and <c>ALL_PROXY</c> at it, with <c>NO_PROXY</c> covering localhost,
/// so any request <c>web</c> (or a child process such as <c>az</c>) makes to a non-local host lands here
/// instead of on Azure. It records the first line of each request (for HTTPS, <c>CONNECT host:443</c>)
/// and closes the connection.
/// </summary>
/// <remarks>
/// This is a guard and a witness: an outbound call can't succeed, and every attempt is recorded so the
/// suite can assert there were none.
/// </remarks>
public sealed class OutboundTripwire : IAsyncDisposable
{
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource _cts = new();
    private readonly ConcurrentQueue<string> _attempts = new();
    private Task? _acceptLoop;

    /// <summary>Gets the proxy URL to put in <c>HTTP_PROXY</c> and <c>HTTPS_PROXY</c>.</summary>
    public string ProxyUrl { get; private set; } = string.Empty;

    /// <summary>Gets the first line of every request that reached the proxy.</summary>
    public IReadOnlyList<string> Attempts => [.. _attempts];

    /// <summary>Starts listening on a free loopback port.</summary>
    public void Start()
    {
        _listener.Start();
        ProxyUrl = $"http://127.0.0.1:{((IPEndPoint)_listener.LocalEndpoint).Port}";
        _acceptLoop = AcceptLoopAsync(_cts.Token);
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        await _cts.CancelAsync();
        _listener.Stop();
        if (_acceptLoop is not null)
        {
            try
            {
                await _acceptLoop;
            }
            catch (OperationCanceledException)
            {
            }
        }

        _cts.Dispose();
    }

    private async Task AcceptLoopAsync(CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            TcpClient client;
            try
            {
                client = await _listener.AcceptTcpClientAsync(cancellationToken);
            }
            catch (Exception ex) when (ex is OperationCanceledException or ObjectDisposedException or SocketException)
            {
                return;
            }

            _ = RecordAsync(client, cancellationToken);
        }
    }

    private async Task RecordAsync(TcpClient client, CancellationToken cancellationToken)
    {
        using (client)
        {
            var line = "(connection opened, no request line read)";
            try
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                timeout.CancelAfter(TimeSpan.FromSeconds(5));
                var buffer = new byte[4096];
                var read = await client.GetStream().ReadAsync(buffer, timeout.Token);
                var text = Encoding.ASCII.GetString(buffer, 0, read);
                var end = text.IndexOf("\r\n", StringComparison.Ordinal);
                line = end >= 0 ? text[..end] : text;
            }
            catch (Exception ex) when (ex is OperationCanceledException or IOException or SocketException)
            {
            }

            _attempts.Enqueue(line);
        }
    }
}
