using System.Text.Json;

namespace Marstek.Monitor.App.Settings;

public sealed class AppSettings
{
    public string? StationAddress { get; set; }
    public int StationPort { get; set; } = 30000;
    public int PollIntervalSeconds { get; set; } = 10;
    public double LowChargeThresholdPercent { get; set; } = 20;
    public double ReserveSocPercent { get; set; }
    public bool NotifyLowCharge { get; set; } = true;
    public bool NotifyConnection { get; set; } = true;
    public bool NotifyOutage { get; set; }
    public string Theme { get; set; } = "system";      // system | light | dark
    public string Language { get; set; } = "system";   // system | en | uk | ru
    public bool LaunchAtLogin { get; set; }
    public bool ReduceMotion { get; set; }
    /// <summary>Windows: the readout strip left of the notification area. A settings file without the key means on.</summary>
    public bool ShowTaskbarStrip { get; set; } = true;
    /// <summary>Check for and install updates automatically. A settings file without the key means on.</summary>
    public bool AutoUpdate { get; set; } = true;

    public AppSettings Normalised()
    {
        PollIntervalSeconds = Math.Clamp(PollIntervalSeconds, 5, 60);
        StationPort = StationPort is > 0 and < 65536 ? StationPort : 30000;
        LowChargeThresholdPercent = Math.Clamp(LowChargeThresholdPercent, 1, 95);
        ReserveSocPercent = Math.Clamp(ReserveSocPercent, 0, 50);
        if (Theme is not ("system" or "light" or "dark")) Theme = "system";
        if (Language is not ("system" or "en" or "uk" or "ru")) Language = "system";
        return this;
    }
}

/// <summary>JSON settings file. A missing or corrupt file gives defaults and is rewritten.</summary>
public sealed class SettingsStore(string path)
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public AppSettings Load()
    {
        try
        {
            if (File.Exists(path))
            {
                var loaded = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(path), Options);
                if (loaded is not null) return loaded.Normalised();
            }
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException) { }
        var defaults = new AppSettings();
        Save(defaults);
        return defaults;
    }

    public void Save(AppSettings settings)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            var tmp = path + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(settings, Options));
            File.Move(tmp, path, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}
