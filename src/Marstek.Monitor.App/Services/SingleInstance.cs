using System.IO.Pipes;
using Marstek.Monitor.App.Settings;

namespace Marstek.Monitor.App.Services;

/// <summary>One running copy: a held lock file, and a named pipe so a second launch can ask the first to show its window.</summary>
public sealed class SingleInstance : IDisposable
{
    private static string PipeName => "MarstekMonitor." + Environment.UserName;
    private FileStream? _lock;
    private CancellationTokenSource? _cts;

    public event Action? ShowRequested;

    /// <summary>True when this process is the first instance. Otherwise the first instance was asked to show itself.</summary>
    public bool TryAcquire()
    {
        try
        {
            _lock = new FileStream(AppPaths.LockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        }
        catch (IOException)
        {
            try
            {
                using var client = new NamedPipeClientStream(".", PipeName, PipeDirection.Out);
                client.Connect(1000);
                client.WriteByte(1);
            }
            catch (Exception) { }
            return false;
        }
        _cts = new CancellationTokenSource();
        _ = Task.Run(() => ListenAsync(_cts.Token));
        return true;
    }

    private async Task ListenAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            try
            {
                await using var server = new NamedPipeServerStream(PipeName, PipeDirection.In, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
                await server.WaitForConnectionAsync(ct);
                var buffer = new byte[1];
                if (await server.ReadAsync(buffer, ct) > 0) ShowRequested?.Invoke();
            }
            catch (OperationCanceledException) { break; }
            catch (IOException) { await Task.Delay(500, ct).ConfigureAwait(false); }
        }
    }

    public void Dispose()
    {
        _cts?.Cancel();
        _lock?.Dispose();
    }
}
