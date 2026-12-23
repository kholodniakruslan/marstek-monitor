using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using Marstek.Monitor.Core.Model;

namespace Marstek.Monitor.Core.Protocol;

public sealed record StationEndpoint(IPAddress Address, int Port);

public sealed class UdpClientOptions
{
    public int Attempts { get; init; } = 3;
    public TimeSpan AttemptTimeout { get; init; } = TimeSpan.FromSeconds(2.5);

    /// <summary>
    /// Local UDP port. The station replies to the port it is addressed from, and a live run showed that a socket
    /// bound to the station port works, so production uses the station port. Tests use 0 (any free port).
    /// </summary>
    public int? LocalPort { get; init; }
}

/// <summary>
/// JSON-RPC over UDP client for the station. Read-only by construction: it can only send <see cref="ReadMethod"/> values.
/// Datagrams from other addresses, with other ids, or malformed are ignored.
/// </summary>
public sealed class UdpStationClient : IStationClient
{
    private readonly StationEndpoint _endpoint;
    private readonly UdpClientOptions _options;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly TimeProvider _time;
    private Socket? _socket;
    private int _nextId;

    public UdpStationClient(StationEndpoint endpoint, UdpClientOptions? options = null, TimeProvider? time = null)
    {
        _endpoint = endpoint;
        _options = options ?? new UdpClientOptions();
        _time = time ?? TimeProvider.System;
    }

    public async Task<StationSnapshot> ReadStatusAsync(CancellationToken ct)
    {
        var es = await CallAsync(ReadMethod.EsGetStatus, ct).ConfigureAwait(false);
        JsonElement? bat = null;
        try { bat = await CallAsync(ReadMethod.BatGetStatus, ct).ConfigureAwait(false); }
        catch (StationException) { /* battery details are optional */ }
        return SnapshotParser.Parse(es, bat, _time.GetUtcNow());
    }

    public async Task<WifiInfo> ReadWifiAsync(CancellationToken ct)
        => SnapshotParser.ParseWifi(await CallAsync(ReadMethod.WifiGetStatus, ct).ConfigureAwait(false));

    public async Task<JsonElement> CallAsync(ReadMethod method, CancellationToken ct)
    {
        await _gate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var socket = EnsureSocket();
            var id = Interlocked.Increment(ref _nextId);
            var request = RequestBuilder.Build(method, id);
            var target = new IPEndPoint(_endpoint.Address, _endpoint.Port);
            var buffer = new byte[8192];

            for (var attempt = 1; attempt <= _options.Attempts; attempt++)
            {
                await socket.SendToAsync(request, SocketFlags.None, target, ct).ConfigureAwait(false);
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
                timeout.CancelAfter(_options.AttemptTimeout);
                try
                {
                    while (true)
                    {
                        EndPoint from = new IPEndPoint(IPAddress.Any, 0);
                        var received = await socket.ReceiveFromAsync(buffer, SocketFlags.None, from, timeout.Token).ConfigureAwait(false);
                        if (received.RemoteEndPoint is not IPEndPoint remote || !IsFromStation(remote, _endpoint.Address)) continue;
                        if (TryReadReply(buffer.AsSpan(0, received.ReceivedBytes), id, method, out var result)) return result;
                    }
                }
                catch (OperationCanceledException) when (!ct.IsCancellationRequested)
                {
                    // attempt timed out, try again
                }
            }
            throw new StationTimeoutException(method, _options.Attempts);
        }
        finally { _gate.Release(); }
    }

    internal static bool IsFromStation(IPEndPoint remote, IPAddress station) => remote.Address.Equals(station);

    private static bool TryReadReply(ReadOnlySpan<byte> data, int expectedId, ReadMethod method, out JsonElement result)
    {
        result = default;
        try
        {
            using var doc = JsonDocument.Parse(data.ToArray());
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return false;
            if (!root.TryGetProperty("id", out var idEl) || idEl.ValueKind != JsonValueKind.Number || idEl.GetInt32() != expectedId) return false;

            if (root.TryGetProperty("error", out var err) && err.ValueKind == JsonValueKind.Object)
            {
                var code = err.TryGetProperty("code", out var c) && c.ValueKind == JsonValueKind.Number ? c.GetInt32() : 0;
                var msg = err.TryGetProperty("message", out var m) && m.ValueKind == JsonValueKind.String ? m.GetString() : null;
                throw new StationErrorException(method, code, msg);
            }
            if (!root.TryGetProperty("result", out var res)) return false;
            result = res.Clone();
            return true;
        }
        catch (JsonException) { return false; }
    }

    private Socket EnsureSocket()
    {
        if (_socket is not null) return _socket;
        var port = _options.LocalPort ?? _endpoint.Port;
        var socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
        try
        {
            socket.Bind(new IPEndPoint(IPAddress.Any, port));
        }
        catch (SocketException e) when (e.SocketErrorCode == SocketError.AddressAlreadyInUse)
        {
            socket.Dispose();
            throw new LocalPortInUseException(port, e);
        }
        _socket = socket;
        return socket;
    }

    public ValueTask DisposeAsync()
    {
        _socket?.Dispose();
        _socket = null;
        _gate.Dispose();
        return ValueTask.CompletedTask;
    }
}
