namespace Marstek.Monitor.Core.Model;

/// <summary>Cumulative energy counters reported by the station, in Wh. Raw values, never altered.</summary>
public sealed record EnergyCounters(double? PvWh, double? GridOutWh, double? GridInWh, double? LoadWh);

/// <summary>One reading of the station. Unknown values stay null; raw values are never altered.</summary>
public sealed record StationSnapshot(
    DateTimeOffset TimestampUtc,
    double? SocPercent,
    double? RemainingWh,
    double? RatedWh,
    double? LoadW,
    double? GridW,
    double? PvW,
    double? BatteryTempC,
    bool? ChargeAllowed,
    bool? DischargeAllowed,
    EnergyCounters Counters);

public sealed record StationInfo(string Device, int? Firmware, string Address);

public sealed record WifiInfo(string? Ssid, int? RssiDbm, string? Address);

public enum ConnectionState { Searching, Online, Degraded, Offline, ConfigError }

public enum PowerState { Unknown, Idle, Discharging, Charging }

/// <summary>What the UI, storage and alerts receive after every polling cycle.</summary>
public sealed record MonitorUpdate(
    ConnectionState State,
    StationSnapshot? Latest,
    DateTimeOffset? LastSuccessUtc,
    bool IsStale,
    WifiInfo? Wifi,
    string? ErrorKind);
