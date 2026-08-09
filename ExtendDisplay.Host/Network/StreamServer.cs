using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;

namespace ExtendDisplay.Host.Network;

/// <summary>
/// TCP server that accepts client connections and broadcasts video frames to all connected clients.
/// </summary>
public sealed class StreamServer
{
    private readonly int _port;
    private readonly ConcurrentDictionary<string, ClientConnection> _clients = new();
    private TcpListener? _listener;

    public int ConnectedClientCount => _clients.Count;

    public StreamServer(int port)
    {
        _port = port;
    }

    /// <summary>
    /// Starts listening for incoming connections. Runs until cancellation.
    /// </summary>
    public async Task StartAsync(CancellationToken ct)
    {
        _listener = new TcpListener(IPAddress.Any, _port);
        _listener.Start();

        try
        {
            while (!ct.IsCancellationRequested)
            {
                var tcpClient = await _listener.AcceptTcpClientAsync(ct);
                var endpoint = tcpClient.Client.RemoteEndPoint?.ToString() ?? "unknown";

                Console.ForegroundColor = ConsoleColor.Green;
                Console.WriteLine($"  ✓ Client connected: {endpoint}");
                Console.ResetColor();

                // Configure TCP for low latency
                tcpClient.NoDelay = true;
                tcpClient.SendBufferSize = 1024 * 1024; // 1MB send buffer
                tcpClient.ReceiveBufferSize = 64 * 1024;

                var connection = new ClientConnection(tcpClient, endpoint);
                _clients.TryAdd(endpoint, connection);

                // Start reading input from this client in background
                _ = Task.Run(() => HandleClientInputAsync(connection, ct), ct);
            }
        }
        catch (OperationCanceledException) { }
        finally
        {
            _listener.Stop();
            foreach (var client in _clients.Values)
            {
                client.Dispose();
            }
            _clients.Clear();
        }
    }

    /// <summary>
    /// Broadcasts a protocol frame to all connected clients.
    /// Disconnected clients are automatically removed.
    /// </summary>
    public async Task BroadcastFrameAsync(byte[] frameData, CancellationToken ct)
    {
        var disconnected = new List<string>();

        foreach (var (endpoint, client) in _clients)
        {
            try
            {
                await client.SendAsync(frameData, ct);
            }
            catch
            {
                disconnected.Add(endpoint);
            }
        }

        foreach (var ep in disconnected)
        {
            if (_clients.TryRemove(ep, out var client))
            {
                Console.ForegroundColor = ConsoleColor.Yellow;
                Console.WriteLine($"  ⚠ Client disconnected: {ep}");
                Console.ResetColor();
                client.Dispose();
            }
        }
    }

    /// <summary>
    /// Reads input events (touch) from a connected client.
    /// </summary>
    private async Task HandleClientInputAsync(ClientConnection connection, CancellationToken ct)
    {
        var headerBuffer = new byte[Protocol.HeaderSize];

        try
        {
            while (!ct.IsCancellationRequested && connection.IsConnected)
            {
                // Read header
                int read = await connection.ReadExactAsync(headerBuffer, ct);
                if (read < Protocol.HeaderSize) break;

                var header = Protocol.ParseHeader(headerBuffer);
                if (header == null) continue;

                if (header.PayloadLength > 0)
                {
                    var payload = new byte[header.PayloadLength];
                    read = await connection.ReadExactAsync(payload, ct);
                    if (read < header.PayloadLength) break;

                    // Handle input events
                    if (header.Type == Protocol.FrameType.InputTouch)
                    {
                        HandleTouchInput(payload);
                    }
                }
                else if (header.Type == Protocol.FrameType.Ping)
                {
                    await connection.SendAsync(Protocol.BuildPong(), ct);
                }
            }
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Console.ForegroundColor = ConsoleColor.Yellow;
            Console.WriteLine($"  ⚠ Client read error ({connection.Endpoint}): {ex.Message}");
            Console.ResetColor();
        }
    }

    private void HandleTouchInput(byte[] payload)
    {
        // TODO: Parse touch event and inject mouse input via SendInput
        // Will be implemented in Phase 2
    }
}

/// <summary>
/// Represents a single connected client with thread-safe send/receive.
/// </summary>
internal sealed class ClientConnection : IDisposable
{
    private readonly TcpClient _client;
    private readonly NetworkStream _stream;
    private readonly SemaphoreSlim _sendLock = new(1, 1);

    public string Endpoint { get; }
    public bool IsConnected => _client.Connected;

    public ClientConnection(TcpClient client, string endpoint)
    {
        _client = client;
        _stream = client.GetStream();
        Endpoint = endpoint;
    }

    public async Task SendAsync(byte[] data, CancellationToken ct)
    {
        await _sendLock.WaitAsync(ct);
        try
        {
            await _stream.WriteAsync(data, ct);
            await _stream.FlushAsync(ct);
        }
        finally
        {
            _sendLock.Release();
        }
    }

    public async Task<int> ReadExactAsync(byte[] buffer, CancellationToken ct)
    {
        int totalRead = 0;
        while (totalRead < buffer.Length)
        {
            int read = await _stream.ReadAsync(buffer.AsMemory(totalRead), ct);
            if (read == 0) return totalRead; // Connection closed
            totalRead += read;
        }
        return totalRead;
    }

    public void Dispose()
    {
        _sendLock.Dispose();
        _stream.Dispose();
        _client.Dispose();
    }
}
