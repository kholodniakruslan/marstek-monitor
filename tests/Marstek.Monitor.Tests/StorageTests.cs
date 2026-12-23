using Marstek.Monitor.Core.Model;
using Marstek.Monitor.Storage;

namespace Marstek.Monitor.Tests;

public class StorageTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "marstek-tests-" + Guid.NewGuid().ToString("N"));
    private string Db => Path.Combine(_dir, "history.db");
    private static readonly DateTimeOffset T0 = new(2026, 12, 15, 10, 0, 0, TimeSpan.Zero);

    private static StationSnapshot Snap(DateTimeOffset at, double soc = 70, double load = 100, double temp = 30)
        => new(at, soc, 3500, 5120, load, 0, 0, temp, true, true, new EnergyCounters(1, 2, 3, 4));

    [Fact] // T13
    public void Insert_and_read_back()
    {
        using var store = new SampleStore(Db);
        store.Append(Snap(T0, soc: 71, load: 144));
        var rows = store.QueryRaw(T0.AddMinutes(-1), T0.AddMinutes(1));
        var r = Assert.Single(rows);
        Assert.Equal(71, r.Soc);
        Assert.Equal(144, r.LoadW);
        Assert.Equal(3, r.Flags);
        Assert.Equal(1, store.ReadSchemaVersion());
    }

    [Fact] // T14
    public void Fold_moves_old_rows_into_buckets_with_correct_aggregates()
    {
        using var store = new SampleStore(Db);
        var bucketStart = new DateTimeOffset(2026, 12, 1, 8, 0, 0, TimeSpan.Zero);
        store.Append(Snap(bucketStart, soc: 80, load: 100));
        store.Append(Snap(bucketStart.AddSeconds(100), soc: 70, load: 300));
        store.Append(Snap(bucketStart.AddSeconds(200), soc: 60, load: 200));
        store.Append(Snap(T0, soc: 50)); // recent, must stay raw

        var folded = store.FoldOldSamples(T0, TimeSpan.FromDays(7));
        Assert.Equal(3, folded);
        Assert.Single(store.QueryRaw(DateTimeOffset.UnixEpoch, T0.AddDays(1)));

        var b = Assert.Single(store.QueryBuckets(bucketStart.AddHours(-1), bucketStart.AddHours(1)));
        Assert.Equal(bucketStart, b.BucketUtc);
        Assert.Equal(70, b.SocAvg);
        Assert.Equal(60, b.SocMin);
        Assert.Equal(200, b.LoadAvg);
        Assert.Equal(300, b.LoadMax);
        Assert.Equal(3, b.Count);
    }

    [Fact] // T15
    public void Fold_is_idempotent()
    {
        using var store = new SampleStore(Db);
        var old = new DateTimeOffset(2026, 12, 1, 0, 0, 0, TimeSpan.Zero);
        store.Append(Snap(old));
        store.Append(Snap(old.AddSeconds(10)));
        Assert.Equal(2, store.FoldOldSamples(T0, TimeSpan.FromDays(7)));
        Assert.Equal(0, store.FoldOldSamples(T0, TimeSpan.FromDays(7)));
        Assert.Equal(2, Assert.Single(store.QueryBuckets(old.AddHours(-1), old.AddHours(1))).Count);
    }

    [Fact]
    public void Combined_buckets_join_folded_and_raw_data()
    {
        using var store = new SampleStore(Db);
        var old = new DateTimeOffset(2026, 12, 1, 8, 0, 0, TimeSpan.Zero);
        store.Append(Snap(old, soc: 80));
        store.Append(Snap(T0, soc: 50));
        store.Append(Snap(T0.AddSeconds(100), soc: 40));
        store.FoldOldSamples(T0, TimeSpan.FromDays(7));
        var all = store.QueryCombined5m(old.AddHours(-1), T0.AddHours(1));
        Assert.Equal(2, all.Count);
        Assert.Equal(80, all[0].SocAvg);
        Assert.Equal(45, all[1].SocAvg);
        Assert.Equal(2, all[1].Count);
    }

    [Fact] // T17
    public void Counters_are_stored_once_per_hour()
    {
        using var store = new SampleStore(Db);
        store.Append(Snap(T0));
        store.Append(Snap(T0.AddMinutes(10)));
        store.Append(Snap(T0.AddMinutes(61)));
        Assert.Equal(2, store.QueryCounters(T0.AddHours(-1), T0.AddHours(3)).Count);
    }

    [Fact]
    public void Data_survives_reopen()
    {
        using (var store = new SampleStore(Db)) store.Append(Snap(T0));
        using var again = new SampleStore(Db);
        Assert.Single(again.QueryRaw(T0.AddMinutes(-1), T0.AddMinutes(1)));
    }

    [Fact] // T16 (storage failure never reaches polling because consumers catch it; the store itself throws a clear error)
    public void Opening_a_bad_path_fails_fast()
    {
        Assert.ThrowsAny<Exception>(() => new SampleStore("/dev/null/nope/history.db"));
    }

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch { }
    }
}
