using Marstek.Monitor.Core.Model;
using Microsoft.Data.Sqlite;

namespace Marstek.Monitor.Storage;

public sealed record StoredSample(
    DateTimeOffset TimestampUtc, double? Soc, double? RemainingWh, double? LoadW, double? GridW, double? PvW, double? TempC, int Flags);

public sealed record StoredBucket(
    DateTimeOffset BucketUtc, double? SocAvg, double? SocMin, double? LoadAvg, double? LoadMax, double? TempAvg, int Count);

public sealed record StoredCounters(DateTimeOffset TimestampUtc, double? PvWh, double? GridOutWh, double? GridInWh, double? LoadWh);

/// <summary>
/// Local history in SQLite. Raw samples are kept for a limited time, then folded into 5-minute buckets.
/// Only numbers are stored: no addresses, no identifiers.
/// </summary>
public sealed class SampleStore : IDisposable
{
    public const int SchemaVersion = 1;
    public const int BucketSeconds = 300;

    private readonly SqliteConnection _db;

    public SampleStore(string path)
    {
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        _db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = path, Pooling = false }.ToString());
        _db.Open();
        Exec("PRAGMA journal_mode=WAL;");
        Exec("""
            CREATE TABLE IF NOT EXISTS samples(
              ts_utc INTEGER PRIMARY KEY, soc REAL, remaining_wh REAL, load_w REAL, grid_w REAL, pv_w REAL, temp_c REAL, flags INTEGER NOT NULL);
            CREATE TABLE IF NOT EXISTS samples_5m(
              bucket_utc INTEGER PRIMARY KEY, soc_avg REAL, soc_min REAL, load_avg REAL, load_max REAL, temp_avg REAL, n INTEGER NOT NULL);
            CREATE TABLE IF NOT EXISTS counters(
              ts_utc INTEGER PRIMARY KEY, pv REAL, grid_out REAL, grid_in REAL, load REAL);
            CREATE TABLE IF NOT EXISTS meta(key TEXT PRIMARY KEY, value TEXT NOT NULL);
            """);
        Exec($"INSERT OR IGNORE INTO meta(key, value) VALUES('schema_version', '{SchemaVersion}');");
    }

    public void Append(StationSnapshot s)
    {
        using var tx = _db.BeginTransaction();
        var ts = s.TimestampUtc.ToUnixTimeSeconds();
        using (var cmd = _db.CreateCommand())
        {
            cmd.Transaction = tx;
            cmd.CommandText = "INSERT OR REPLACE INTO samples(ts_utc, soc, remaining_wh, load_w, grid_w, pv_w, temp_c, flags) VALUES($ts,$soc,$rem,$load,$grid,$pv,$temp,$flags)";
            cmd.Parameters.AddWithValue("$ts", ts);
            Bind(cmd, "$soc", s.SocPercent); Bind(cmd, "$rem", s.RemainingWh); Bind(cmd, "$load", s.LoadW);
            Bind(cmd, "$grid", s.GridW); Bind(cmd, "$pv", s.PvW); Bind(cmd, "$temp", s.BatteryTempC);
            cmd.Parameters.AddWithValue("$flags", (s.ChargeAllowed == true ? 1 : 0) | (s.DischargeAllowed == true ? 2 : 0));
            cmd.ExecuteNonQuery();
        }

        // counters once per hour
        var hour = ts / 3600 * 3600;
        using (var check = _db.CreateCommand())
        {
            check.Transaction = tx;
            check.CommandText = "SELECT COUNT(*) FROM counters WHERE ts_utc >= $h";
            check.Parameters.AddWithValue("$h", hour);
            if ((long)check.ExecuteScalar()! == 0)
            {
                using var ins = _db.CreateCommand();
                ins.Transaction = tx;
                ins.CommandText = "INSERT INTO counters(ts_utc, pv, grid_out, grid_in, load) VALUES($ts,$pv,$go,$gi,$ld)";
                ins.Parameters.AddWithValue("$ts", ts);
                Bind(ins, "$pv", s.Counters.PvWh); Bind(ins, "$go", s.Counters.GridOutWh);
                Bind(ins, "$gi", s.Counters.GridInWh); Bind(ins, "$ld", s.Counters.LoadWh);
                ins.ExecuteNonQuery();
            }
        }
        tx.Commit();
    }

    public IReadOnlyList<StoredSample> QueryRaw(DateTimeOffset from, DateTimeOffset to)
    {
        using var cmd = _db.CreateCommand();
        cmd.CommandText = "SELECT ts_utc, soc, remaining_wh, load_w, grid_w, pv_w, temp_c, flags FROM samples WHERE ts_utc >= $f AND ts_utc <= $t ORDER BY ts_utc";
        cmd.Parameters.AddWithValue("$f", from.ToUnixTimeSeconds());
        cmd.Parameters.AddWithValue("$t", to.ToUnixTimeSeconds());
        var list = new List<StoredSample>();
        using var r = cmd.ExecuteReader();
        while (r.Read())
            list.Add(new StoredSample(DateTimeOffset.FromUnixTimeSeconds(r.GetInt64(0)), D(r, 1), D(r, 2), D(r, 3), D(r, 4), D(r, 5), D(r, 6), r.GetInt32(7)));
        return list;
    }

    public IReadOnlyList<StoredBucket> QueryBuckets(DateTimeOffset from, DateTimeOffset to)
    {
        using var cmd = _db.CreateCommand();
        cmd.CommandText = "SELECT bucket_utc, soc_avg, soc_min, load_avg, load_max, temp_avg, n FROM samples_5m WHERE bucket_utc >= $f AND bucket_utc <= $t ORDER BY bucket_utc";
        cmd.Parameters.AddWithValue("$f", from.ToUnixTimeSeconds());
        cmd.Parameters.AddWithValue("$t", to.ToUnixTimeSeconds());
        var list = new List<StoredBucket>();
        using var r = cmd.ExecuteReader();
        while (r.Read())
            list.Add(new StoredBucket(DateTimeOffset.FromUnixTimeSeconds(r.GetInt64(0)), D(r, 1), D(r, 2), D(r, 3), D(r, 4), D(r, 5), r.GetInt32(6)));
        return list;
    }

    /// <summary>5-minute buckets for a range: stored buckets plus buckets computed from raw rows not yet folded.</summary>
    public IReadOnlyList<StoredBucket> QueryCombined5m(DateTimeOffset from, DateTimeOffset to)
    {
        var map = QueryBuckets(from, to).ToDictionary(b => b.BucketUtc);
        using var cmd = _db.CreateCommand();
        cmd.CommandText = """
            SELECT ts_utc / 300 * 300, AVG(soc), MIN(soc), AVG(load_w), MAX(load_w), AVG(temp_c), COUNT(*)
            FROM samples WHERE ts_utc >= $f AND ts_utc <= $t GROUP BY ts_utc / 300 ORDER BY 1
            """;
        cmd.Parameters.AddWithValue("$f", from.ToUnixTimeSeconds());
        cmd.Parameters.AddWithValue("$t", to.ToUnixTimeSeconds());
        using var r = cmd.ExecuteReader();
        while (r.Read())
        {
            var b = new StoredBucket(DateTimeOffset.FromUnixTimeSeconds(r.GetInt64(0)), D(r, 1), D(r, 2), D(r, 3), D(r, 4), D(r, 5), r.GetInt32(6));
            map[b.BucketUtc] = b;
        }
        return map.Values.OrderBy(b => b.BucketUtc).ToList();
    }

    public IReadOnlyList<StoredCounters> QueryCounters(DateTimeOffset from, DateTimeOffset to)
    {
        using var cmd = _db.CreateCommand();
        cmd.CommandText = "SELECT ts_utc, pv, grid_out, grid_in, load FROM counters WHERE ts_utc >= $f AND ts_utc <= $t ORDER BY ts_utc";
        cmd.Parameters.AddWithValue("$f", from.ToUnixTimeSeconds());
        cmd.Parameters.AddWithValue("$t", to.ToUnixTimeSeconds());
        var list = new List<StoredCounters>();
        using var r = cmd.ExecuteReader();
        while (r.Read()) list.Add(new StoredCounters(DateTimeOffset.FromUnixTimeSeconds(r.GetInt64(0)), D(r, 1), D(r, 2), D(r, 3), D(r, 4)));
        return list;
    }

    /// <summary>Folds raw rows older than <paramref name="keep"/> into 5-minute buckets and deletes them. Safe to run repeatedly.</summary>
    public int FoldOldSamples(DateTimeOffset nowUtc, TimeSpan keep)
    {
        var cutoff = (nowUtc - keep).ToUnixTimeSeconds() / BucketSeconds * BucketSeconds; // bucket aligned: no partial buckets
        using var tx = _db.BeginTransaction();
        int folded;
        using (var cmd = _db.CreateCommand())
        {
            cmd.Transaction = tx;
            cmd.CommandText = """
                INSERT OR REPLACE INTO samples_5m(bucket_utc, soc_avg, soc_min, load_avg, load_max, temp_avg, n)
                SELECT ts_utc / 300 * 300, AVG(soc), MIN(soc), AVG(load_w), MAX(load_w), AVG(temp_c), COUNT(*)
                FROM samples WHERE ts_utc < $cutoff GROUP BY ts_utc / 300
                """;
            cmd.Parameters.AddWithValue("$cutoff", cutoff);
            cmd.ExecuteNonQuery();
        }
        using (var del = _db.CreateCommand())
        {
            del.Transaction = tx;
            del.CommandText = "DELETE FROM samples WHERE ts_utc < $cutoff";
            del.Parameters.AddWithValue("$cutoff", cutoff);
            folded = del.ExecuteNonQuery();
        }
        tx.Commit();
        return folded;
    }

    public int ReadSchemaVersion()
    {
        using var cmd = _db.CreateCommand();
        cmd.CommandText = "SELECT value FROM meta WHERE key='schema_version'";
        return int.Parse((string)cmd.ExecuteScalar()!);
    }

    private void Exec(string sql)
    {
        using var cmd = _db.CreateCommand();
        cmd.CommandText = sql;
        cmd.ExecuteNonQuery();
    }

    private static void Bind(SqliteCommand cmd, string name, double? value)
        => cmd.Parameters.AddWithValue(name, value.HasValue ? value.Value : DBNull.Value);

    private static double? D(SqliteDataReader r, int i) => r.IsDBNull(i) ? null : r.GetDouble(i);

    public void Dispose() => _db.Dispose();
}
