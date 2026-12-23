using System.Net;
using Marstek.Monitor.App.Settings;
using Marstek.Monitor.Core.Insights;
using Marstek.Monitor.Core.Model;
using Marstek.Monitor.Core.Polling;
using Marstek.Monitor.Core.Protocol;

namespace Marstek.Monitor.App;

/// <summary>`--console [--ip=1.2.3.4] [--port=30000] [--cycles=N]`: prints one line per cycle, no UI. Read-only.</summary>
internal static class ConsoleRunner
{
    public static async Task<int> RunAsync(string[] args)
    {
        string? Arg(string name) => args.FirstOrDefault(a => a.StartsWith(name + "="))?.Split('=', 2)[1];
        var settings = new SettingsStore(AppPaths.SettingsPath).Load();
        var address = Arg("--ip") ?? settings.StationAddress;
        var port = int.TryParse(Arg("--port"), out var p) ? p : settings.StationPort;
        var cycles = int.TryParse(Arg("--cycles"), out var c) ? c : int.MaxValue;
        if (!IPAddress.TryParse(address, out var ip))
        {
            Console.Error.WriteLine("No station address. Use --ip=192.168.x.x");
            return 2;
        }

        await using var client = new UdpStationClient(new StationEndpoint(ip, port));
        var service = new PollingService(client, new PollingOptions { Interval = TimeSpan.FromSeconds(settings.PollIntervalSeconds) });
        var tracker = new PowerStateTracker();
        var estimator = new RemainingTimeEstimator();
        var seen = 0;
        using var cts = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) => { e.Cancel = true; cts.Cancel(); };
        service.Updated += u =>
        {
            if (u.State == ConnectionState.Searching) return;
            var line = $"{DateTime.Now:HH:mm:ss} {u.State,-10}";
            if (u.State == ConnectionState.Online && u.Latest is { } s)
            {
                var power = tracker.Update(s);
                estimator.Add(s.TimestampUtc, s.LoadW ?? 0);
                var left = estimator.Estimate(s, power, 0);
                line += $" soc={s.SocPercent:0}% load={s.LoadW:0}W grid={s.GridW:0}W temp={s.BatteryTempC:0.#}C remaining={s.RemainingWh:0}Wh state={power}" +
                        (left is { } t ? $" left={t.TotalHours:0.0}h" : "");
            }
            else line += $" error={u.ErrorKind}";
            Console.WriteLine(line);
            if (++seen >= cycles) cts.Cancel();
        };
        await service.RunAsync(cts.Token);
        return 0;
    }
}
