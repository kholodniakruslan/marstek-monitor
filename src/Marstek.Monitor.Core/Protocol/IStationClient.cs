using Marstek.Monitor.Core.Model;

namespace Marstek.Monitor.Core.Protocol;

public interface IStationClient : IAsyncDisposable
{
    /// <summary>ES + Bat status. ES is required; if only Bat fails its fields are null.</summary>
    Task<StationSnapshot> ReadStatusAsync(CancellationToken ct);

    Task<WifiInfo> ReadWifiAsync(CancellationToken ct);
}
