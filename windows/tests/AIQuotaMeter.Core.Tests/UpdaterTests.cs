using AIQuotaMeter.Core;

namespace AIQuotaMeter.Core.Tests;

public class UpdaterTests
{
    [Fact]
    public void ReadsReleaseFromLatestTagPage()
    {
        var release = Updater.ReleaseFromPage(new Uri("https://github.com/RomainDick/ai-quota-meter/releases/tag/v0.5.0"))!;
        Assert.Equal("0.5.0", release.Version);
        Assert.Equal("https://github.com/RomainDick/ai-quota-meter/releases/download/v0.5.0/AIQuotaMeter-windows-x64.zip", release.ZipUrl.ToString());
        Assert.EndsWith("AIQuotaMeter-windows-x64.zip.sha256", release.ChecksumUrl.ToString());
        Assert.Null(Updater.ReleaseFromPage(new Uri("https://github.com/RomainDick/ai-quota-meter/releases")));
    }

    [Theory]
    [InlineData("0.5.0", "0.4.3", true)]
    [InlineData("0.4.10", "0.4.9", true)]
    [InlineData("0.4.3", "0.4.3", false)]
    [InlineData("1.0", "1.0.0", false)]
    [InlineData("0.4.2", "0.4.3", false)]
    [InlineData("0.5.0", "dev", false)]
    public void ComparesVersionsNumerically(string latest, string current, bool newer)
    {
        var release = new ReleaseInfo(latest, new Uri("https://example.invalid"), new Uri("https://example.invalid"), new Uri("https://example.invalid"));
        Assert.Equal(newer, Updater.IsNewer(release, current));
    }
}
