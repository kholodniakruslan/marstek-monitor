using System.Globalization;
using System.Text.Json;
using Marstek.Monitor.Core.Model;

namespace Marstek.Monitor.Core.Protocol;

/// <summary>Tolerant parsing of station results: unknown fields ignored, missing ones become null.</summary>
public static class SnapshotParser
{
    public static StationSnapshot Parse(JsonElement es, JsonElement? bat, DateTimeOffset nowUtc)
    {
        var soc = Number(es, "bat_soc") ?? (bat is { } b0 ? Number(b0, "soc") : null);
        var rated = bat is { } b1 ? Number(b1, "rated_capacity") : null;
        rated ??= Number(es, "bat_cap");
        return new StationSnapshot(
            nowUtc,
            soc,
            bat is { } b2 ? Number(b2, "bat_capacity") : null,
            rated,
            Power(es, "offgrid_power"),
            Power(es, "ongrid_power"),
            Power(es, "pv_power"),
            bat is { } b3 ? Number(b3, "bat_temp") : null,
            bat is { } b4 ? Flag(b4, "charg_flag") : null,
            bat is { } b5 ? Flag(b5, "dischrg_flag") : null,
            new EnergyCounters(
                Number(es, "total_pv_energy"),
                Number(es, "total_grid_output_energy"),
                Number(es, "total_grid_input_energy"),
                Number(es, "total_load_energy")));
    }

    public static StationInfo ParseDevice(JsonElement result)
        => new(Text(result, "device") ?? "Unknown", (int?)Number(result, "ver"), Text(result, "ip") ?? "");

    public static WifiInfo ParseWifi(JsonElement result)
        => new(Text(result, "ssid"), (int?)Number(result, "rssi"), Text(result, "sta_ip"));

    /// <summary>
    /// Power fields are signed 16-bit values. The station sends a small negative number as an unsigned one
    /// (-10 W arrives as 65526), so anything above 32767 is read back as negative.
    /// </summary>
    public static double? Power(JsonElement obj, string name)
        => Number(obj, name) is { } v && v is > short.MaxValue and <= ushort.MaxValue && v == Math.Floor(v) ? v - 65536 : Number(obj, name);

    public static double? Number(JsonElement obj, string name)
    {
        if (obj.ValueKind != JsonValueKind.Object || !obj.TryGetProperty(name, out var v)) return null;
        return v.ValueKind switch
        {
            JsonValueKind.Number => v.GetDouble(),
            JsonValueKind.String when double.TryParse(v.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var d) => d,
            _ => null,
        };
    }

    public static bool? Flag(JsonElement obj, string name)
    {
        if (obj.ValueKind != JsonValueKind.Object || !obj.TryGetProperty(name, out var v)) return null;
        return v.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            JsonValueKind.Number => v.GetDouble() != 0,
            _ => null,
        };
    }

    public static string? Text(JsonElement obj, string name)
        => obj.ValueKind == JsonValueKind.Object && obj.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String
            ? v.GetString() : null;
}
