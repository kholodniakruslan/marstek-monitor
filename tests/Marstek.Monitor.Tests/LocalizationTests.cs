using System.Text.RegularExpressions;
using Marstek.Monitor.App.Localization;
using Marstek.Monitor.App.Settings;

namespace Marstek.Monitor.Tests;

public class LocalizationTests
{
    [Fact] // T25
    public void Every_key_exists_in_all_three_languages()
    {
        var en = Loc.Load("en"); var uk = Loc.Load("uk"); var ru = Loc.Load("ru");
        Assert.Empty(en.Keys.Except(uk.Keys)); Assert.Empty(uk.Keys.Except(en.Keys));
        Assert.Empty(en.Keys.Except(ru.Keys)); Assert.Empty(ru.Keys.Except(en.Keys));
        Assert.All(new[] { en, uk, ru }, d => Assert.All(d, kv => Assert.False(string.IsNullOrWhiteSpace(kv.Value), kv.Key)));
    }

    [Theory]
    [InlineData("system", "uk", "uk")]
    [InlineData("system", "ru", "ru")]
    [InlineData("system", "en", "en")]
    [InlineData("system", "de", "en")]
    [InlineData("system", "", "en")]
    [InlineData("ru", "uk", "ru")]
    [InlineData("xx", "uk", "en")]
    public void Language_follows_system_when_supported_else_english(string setting, string system, string expected)
        => Assert.Equal(expected, Loc.Resolve(setting, system));

    [Fact] // T25
    public void Placeholders_match_between_languages()
    {
        var en = Loc.Load("en");
        foreach (var lang in new[] { "uk", "ru" })
        {
            var other = Loc.Load(lang);
            foreach (var (key, value) in en)
                Assert.True(Placeholders(value).SequenceEqual(Placeholders(other[key])), $"{lang}:{key}");
        }
    }

    [Fact] // T25
    public void Every_key_used_in_the_app_exists()
    {
        var keys = Loc.Load("en").Keys.ToHashSet();
        var root = ProtocolTests.FindRepoRoot();
        var used = new HashSet<string>();
        foreach (var file in Directory.EnumerateFiles(Path.Combine(root, "src", "Marstek.Monitor.App"), "*.*", SearchOption.AllDirectories)
                     .Where(f => (f.EndsWith(".axaml") || f.EndsWith(".cs")) && !f.Contains("/obj/") && !f.Contains("/bin/")))
        {
            var text = File.ReadAllText(file);
            foreach (Match m in Regex.Matches(text, @"\{loc:T ([\w.]+)\}")) used.Add(m.Groups[1].Value);
            foreach (Match m in Regex.Matches(text, @"(?:Instance|\bl)\[""([\w.]+)""\]")) used.Add(m.Groups[1].Value);
            foreach (Match m in Regex.Matches(text, @"Loc\.F\(""([\w.]+)""")) used.Add(m.Groups[1].Value);
        }
        Assert.NotEmpty(used);
        Assert.Empty(used.Where(k => !keys.Contains(k)));
    }

    private static string[] Placeholders(string s) => Regex.Matches(s, @"\{\d+\}").Select(m => m.Value).OrderBy(x => x).ToArray();
}

public class SettingsTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "marstek-settings-" + Guid.NewGuid().ToString("N"));

    [Fact] // T23
    public void Round_trip_keeps_values()
    {
        var store = new SettingsStore(Path.Combine(_dir, "s.json"));
        store.Save(new AppSettings { StationAddress = "192.168.1.50", Theme = "dark", Language = "uk", PollIntervalSeconds = 15 });
        var loaded = store.Load();
        Assert.Equal("192.168.1.50", loaded.StationAddress);
        Assert.Equal("dark", loaded.Theme);
        Assert.Equal("uk", loaded.Language);
        Assert.Equal(15, loaded.PollIntervalSeconds);
    }

    [Fact] // T23
    public void Corrupt_file_gives_defaults_and_is_rewritten()
    {
        Directory.CreateDirectory(_dir);
        var path = Path.Combine(_dir, "s.json");
        File.WriteAllText(path, "{ not json");
        var loaded = new SettingsStore(path).Load();
        Assert.Equal(10, loaded.PollIntervalSeconds);
        Assert.Contains("PollIntervalSeconds", File.ReadAllText(path));
    }

    [Fact]
    public void Out_of_range_values_are_clamped()
    {
        var s = new AppSettings { PollIntervalSeconds = 1, StationPort = 0, Theme = "purple", LowChargeThresholdPercent = 500 }.Normalised();
        Assert.Equal(5, s.PollIntervalSeconds);
        Assert.Equal(30000, s.StationPort);
        Assert.Equal("system", s.Theme);
        Assert.Equal(95, s.LowChargeThresholdPercent);
    }

    public void Dispose() { try { Directory.Delete(_dir, true); } catch { } }
}
