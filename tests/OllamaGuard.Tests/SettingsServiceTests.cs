using System.IO;
using OllamaGuard.Models;
using OllamaGuard.Services;
using Xunit;

namespace OllamaGuard.Tests;

public class SettingsServiceTests : IDisposable
{
    private readonly string _tempDir;
    private readonly string _path;

    public SettingsServiceTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "og-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
        _path = Path.Combine(_tempDir, "settings.json");
    }

    [Fact]
    public void Load_WhenMissing_ReturnsDefaults()
    {
        var service = new SettingsService(_path);
        GuardSettings s = service.Load();

        Assert.True(s.AutoGamingDetection);
        Assert.True(s.UseFirewallGate);
        Assert.Equal(11434, s.OllamaPort);
        Assert.Equal(10, s.PauseDelaySeconds);
        Assert.Empty(s.GameProcessNames);
    }

    [Fact]
    public void SaveThenLoad_RoundTripsValues()
    {
        var service = new SettingsService(_path);
        var original = new GuardSettings
        {
            AutoGamingDetection = false,
            UseFirewallGate = false,
            PauseDelaySeconds = 3,
            ResumeDelaySeconds = 42,
            DrainSeconds = 7,
            OllamaPort = 22222,
            OllamaAppPath = @"C:\custom\ollama app.exe",
            GameProcessNames = ["cyberpunk2077", "witcher3"],
            StartWithWindows = true,
        };

        service.Save(original);
        GuardSettings loaded = service.Load();

        Assert.False(loaded.AutoGamingDetection);
        Assert.False(loaded.UseFirewallGate);
        Assert.Equal(3, loaded.PauseDelaySeconds);
        Assert.Equal(42, loaded.ResumeDelaySeconds);
        Assert.Equal(7, loaded.DrainSeconds);
        Assert.Equal(22222, loaded.OllamaPort);
        Assert.Equal(@"C:\custom\ollama app.exe", loaded.OllamaAppPath);
        Assert.Equal(["cyberpunk2077", "witcher3"], loaded.GameProcessNames);
        Assert.True(loaded.StartWithWindows);
    }

    [Fact]
    public void Clone_IsDeep_ForWatchlist()
    {
        var s = new GuardSettings { GameProcessNames = ["a", "b"] };
        GuardSettings clone = s.Clone();
        clone.GameProcessNames[0] = "changed";

        Assert.Equal("a", s.GameProcessNames[0]);
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(_tempDir, recursive: true);
        }
        catch (IOException)
        {
            // Best effort.
        }
    }
}
