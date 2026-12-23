using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;

namespace Marstek.Monitor.Tests.Support;

/// <summary>A UDP station on loopback. By default it answers like the real one; tests change its behaviour.</summary>
public sealed class FakeStation : IDisposable
{
    private readonly UdpClient _udp = new(new IPEndPoint(IPAddress.Loopback, 0));
    private readonly CancellationTokenSource _cts = new();
    private readonly Dictionary<int, int> _seenPerId = new();
    private readonly Task _loop;

    public int Port => ((IPEndPoint)_udp.Client.LocalEndPoint!).Port;
    public IPEndPoint EndPoint => new(IPAddress.Loopback, Port);
    public int RequestCount;
    public readonly List<string> Methods = new();

    /// <summary>Drop the first N attempts of every call.</summary>
    public int DropFirstAttempts { get; set; }
    /// <summary>Drop everything.</summary>
    public bool Silent { get; set; }
    public TimeSpan ReplyDelay { get; set; }
    /// <summary>(method, id, attemptForThisId) -> datagrams to send back. Null means the default reply.</summary>
    public Func<string, int, int, IEnumerable<string>?>? Behaviour { get; set; }

    public FakeStation() { _loop = Task.Run(Loop); }

    private async Task Loop()
    {
        try
        {
            while (!_cts.IsCancellationRequested)
            {
                var received = await _udp.ReceiveAsync(_cts.Token);
                string method; int id;
                try
                {
                    using var doc = JsonDocument.Parse(received.Buffer);
                    method = doc.RootElement.GetProperty("method").GetString()!;
                    id = doc.RootElement.GetProperty("id").GetInt32();
                }
                catch { continue; }

                lock (Methods) { Methods.Add(method); }
                Interlocked.Increment(ref RequestCount);
                var seen = _seenPerId[id] = _seenPerId.GetValueOrDefault(id) + 1;
                if (Silent || seen <= DropFirstAttempts) continue;

                var replies = Behaviour?.Invoke(method, id, seen)
                              ?? new[] { Fixtures.Reply(id, method) };
                if (ReplyDelay > TimeSpan.Zero) await Task.Delay(ReplyDelay, _cts.Token);
                foreach (var r in replies)
                    await _udp.SendAsync(Encoding.UTF8.GetBytes(r), received.RemoteEndPoint, _cts.Token);
            }
        }
        catch (OperationCanceledException) { }
        catch (ObjectDisposedException) { }
    }

    public void Dispose()
    {
        _cts.Cancel();
        _udp.Dispose();
        try { _loop.Wait(1000); } catch { }
    }
}
