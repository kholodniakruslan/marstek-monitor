using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using Marstek.Monitor.Core.Model;

namespace Marstek.Monitor.Core.Protocol;

/// <summary>Finds stations by broadcasting Marstek.GetDevice and collecting replies.</summary>
public static class StationDiscovery
{
    public static async Task<IReadOnlyList<StationInfo>> DiscoverAsync(
        int port, TimeSpan window, IPEndPoint? broadcastTarget = null, int? localPort = null, CancellationToken ct = default)
    {
        var found = new Dictionary<string, StationInfo>();
        using var socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
        socket.EnableBroadcast = true;
        try { socket.Bind(new IPEndPoint(IPAddress.Any, localPort ?? port)); }
        catch (SocketException e) when (e.SocketErrorCode == SocketError.AddressAlreadyInUse)
        { throw new LocalPortInUseException(localPort ?? port, e); }

        var target = broadcastTarget ?? new IPEndPoint(IPAddress.Broadcast, port);
        var request = RequestBuilder.Build(ReadMethod.GetDevice, 0);
        var buffer = new byte[8192];
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(window);

        // The station often misses the first request, so repeat the broadcast during the window.
        var resend = Task.Run(async () =>
        {
            try
            {
                while (!cts.IsCancellationRequested)
                {
                    await socket.SendToAsync(request, SocketFlags.None, target, cts.Token).ConfigureAwait(false);
                    await Task.Delay(TimeSpan.FromMilliseconds(Math.Max(200, window.TotalMilliseconds / 3)), cts.Token).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException) { }
        }, CancellationToken.None);

        try
        {
            while (true)
            {
                EndPoint from = new IPEndPoint(IPAddress.Any, 0);
                var received = await socket.ReceiveFromAsync(buffer, SocketFlags.None, from, cts.Token).ConfigureAwait(false);
                if (received.RemoteEndPoint is not IPEndPoint remote) continue;
                try
                {
                    using var doc = JsonDocument.Parse(buffer.AsMemory(0, received.ReceivedBytes));
                    if (doc.RootElement.ValueKind != JsonValueKind.Object ||
                        !doc.RootElement.TryGetProperty("result", out var result)) continue;
                    var info = SnapshotParser.ParseDevice(result);
                    var address = string.IsNullOrEmpty(info.Address) ? remote.Address.ToString() : info.Address;
                    found[address] = info with { Address = address };
                }
                catch (JsonException) { }
            }
        }
        catch (OperationCanceledException) { }
        cts.Cancel();
        await resend.ConfigureAwait(false);
        return found.Values.ToList();
    }
}
