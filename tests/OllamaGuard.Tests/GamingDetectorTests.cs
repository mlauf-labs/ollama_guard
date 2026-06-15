using OllamaGuard.Services;
using Xunit;

namespace OllamaGuard.Tests;

public class GamingDetectorTests
{
    [Fact]
    public void MatchesWatchlist_EmptyWatchlist_NeverMatches()
    {
        Assert.False(GamingDetector.MatchesWatchlist(["cyberpunk2077", "chrome"], []));
    }

    [Fact]
    public void MatchesWatchlist_IgnoresExeSuffixAndCase()
    {
        string[] watchlist = ["Cyberpunk2077.exe", "  witcher3  "];
        Assert.True(GamingDetector.MatchesWatchlist(["cyberpunk2077"], watchlist));
        Assert.True(GamingDetector.MatchesWatchlist(["WITCHER3"], watchlist));
    }

    [Fact]
    public void MatchesWatchlist_NoOverlap_ReturnsFalse()
    {
        Assert.False(GamingDetector.MatchesWatchlist(["chrome", "code", "explorer"], ["game"]));
    }

    [Fact]
    public void MatchesWatchlist_BlankEntries_AreIgnored()
    {
        Assert.False(GamingDetector.MatchesWatchlist(["", " "], ["", "   "]));
    }
}
