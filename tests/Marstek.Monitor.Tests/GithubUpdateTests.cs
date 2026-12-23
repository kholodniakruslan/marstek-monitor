using System.Net;
using System.Security.Cryptography;
using System.Text;
using Marstek.Monitor.App.Services;

namespace Marstek.Monitor.Tests;

public class GithubUpdateTests
{
    private const string Zip = "MarstekMonitor-osx-x64.zip";

    private static string Release(string tag, bool withSums = true, bool prerelease = false) => $$"""
        {"tag_name":"{{tag}}","draft":false,"prerelease":{{prerelease.ToString().ToLowerInvariant()}},"assets":[
          {"name":"{{Zip}}","browser_download_url":"https://x/zip"},
          {"name":"MarstekMonitor-win-Setup.exe","browser_download_url":"https://x/exe"}
          {{(withSums ? ",{\"name\":\"SHA256SUMS.txt\",\"browser_download_url\":\"https://x/sums\"}" : "")}}
        ]}
        """;

    [Theory]
    [InlineData("v0.1.3", "0.1.2", true)]
    [InlineData("v0.1.2", "0.1.2", false)]
    [InlineData("v0.1.1", "0.1.2", false)]
    [InlineData("v0.2.0", "0.1.9", true)]
    [InlineData("v0.10.0", "0.9.0", true)]
    [InlineData("v0.1.3", "0.0.0-dev", true)]
    public void Only_a_newer_version_is_offered(string tag, string current, bool offered)
        => Assert.Equal(offered, ReleaseLogic.Parse(Release(tag), current, Zip) is not null);

    [Fact]
    public void Offer_carries_the_payload_and_checksum_urls()
    {
        var o = ReleaseLogic.Parse(Release("v0.2.0"), "0.1.0", Zip)!;
        Assert.Equal("0.2.0", o.Version);
        Assert.Equal("https://x/zip", o.AssetUrl);
        Assert.Equal("https://x/sums", o.SumsUrl);
    }

    [Fact]
    public void A_release_without_checksums_or_a_prerelease_is_ignored()
    {
        Assert.Null(ReleaseLogic.Parse(Release("v0.2.0", withSums: false), "0.1.0", Zip));
        Assert.Null(ReleaseLogic.Parse(Release("v0.2.0", prerelease: true), "0.1.0", Zip));
        Assert.Null(ReleaseLogic.Parse(Release("v0.2.0"), "0.1.0", "missing.zip"));
    }

    [Fact]
    public void Checksum_is_found_by_file_name()
    {
        var h1 = new string('a', 64); var h2 = new string('B', 64);
        var sums = $"{h1}  other.dmg\n{h2} *{Zip}\n";
        Assert.Equal(new string('b', 64), ReleaseLogic.FindChecksum(sums, Zip));
        Assert.Null(ReleaseLogic.FindChecksum(sums, "none.zip"));
    }

    private sealed class Fake(Dictionary<string, byte[]> files) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var url = request.RequestUri!.ToString();
            return Task.FromResult(files.TryGetValue(url, out var body)
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(body) }
                : new HttpResponseMessage(HttpStatusCode.NotFound));
        }
    }

    private static (GithubUpdateSource src, string dir) Make(byte[] payload, string sumHash)
    {
        var files = new Dictionary<string, byte[]>
        {
            ["https://api.github.com/repos/kholodniakruslan/marstek-monitor/releases/latest"] = Encoding.UTF8.GetBytes(Release("v9.9.9")),
            ["https://x/zip"] = payload,
            ["https://x/exe"] = payload,
            ["https://x/sums"] = Encoding.UTF8.GetBytes($"{sumHash}  {Zip}\n{sumHash}  MarstekMonitor-win-Setup.exe\n"),
        };
        var dir = Path.Combine(Path.GetTempPath(), "mm-upd-" + Guid.NewGuid().ToString("N"));
        return (new GithubUpdateSource(new HttpClient(new Fake(files)), "0.1.0", dir), dir);
    }

    [Fact]
    public async Task Download_with_a_matching_checksum_is_kept()
    {
        var data = Encoding.UTF8.GetBytes("payload");
        var (src, dir) = Make(data, Convert.ToHexString(SHA256.HashData(data)).ToLowerInvariant());
        Assert.Equal("9.9.9", await src.CheckAsync(default));
        await src.DownloadAsync(default);
        Assert.Single(Directory.GetFiles(dir, "9.9.9-*"));
        Directory.Delete(dir, true);
    }

    [Fact]
    public async Task Download_with_a_wrong_checksum_is_rejected_and_removed()
    {
        var (src, dir) = Make(Encoding.UTF8.GetBytes("payload"), new string('0', 64));
        await src.CheckAsync(default);
        await Assert.ThrowsAsync<InvalidOperationException>(() => src.DownloadAsync(default));
        Assert.Empty(Directory.GetFiles(dir));
        Directory.Delete(dir, true);
    }
}
