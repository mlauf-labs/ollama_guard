using System.IO;
using OllamaGuard.Abstractions;
using OllamaGuard.Models;
using OllamaGuard.Services;
using Xunit;

namespace OllamaGuard.Tests;

public class GuardEngineTests : IDisposable
{
    private readonly string _tempDir;
    private readonly LogService _log;
    private readonly List<string> _actions = new();
    private DateTimeOffset _now = new(2026, 6, 13, 0, 0, 0, TimeSpan.Zero);

    public GuardEngineTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "og-engine-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
        _log = new LogService(Path.Combine(_tempDir, "logs"));
    }

    private GuardEngine BuildEngine(GuardSettings settings, FakeOllama ollama, FakeFirewall firewall)
    {
        var settingsService = new SettingsService(Path.Combine(_tempDir, "settings.json"));
        settingsService.Save(settings);
        return new GuardEngine(ollama, firewall, new NoopAutostart(), settingsService, _log, () => _now);
    }

    [Fact]
    public async Task Pause_BlocksFirewallBeforeStoppingOllama()
    {
        var settings = NoDelay();
        var ollama = new FakeOllama(_actions);
        var firewall = new FakeFirewall(_actions);
        var engine = BuildEngine(settings, ollama, firewall);

        await engine.TickAsync(rawGamingSignal: true);

        Assert.Equal(GuardState.PausedGaming, engine.State);
        Assert.Equal(["block", "stop"], _actions);
    }

    [Fact]
    public async Task Resume_StartsOllamaBeforeUnblockingFirewall()
    {
        var settings = NoDelay();
        var ollama = new FakeOllama(_actions);
        var firewall = new FakeFirewall(_actions);
        var engine = BuildEngine(settings, ollama, firewall);

        await engine.TickAsync(true);   // pause
        _actions.Clear();
        await engine.TickAsync(false);  // resume

        Assert.Equal(GuardState.Online, engine.State);
        Assert.Equal(["start", "unblock"], _actions);
    }

    [Fact]
    public async Task FirewallDisabled_OnlyStopsProcess()
    {
        var settings = NoDelay();
        settings.UseFirewallGate = false;
        var ollama = new FakeOllama(_actions);
        var firewall = new FakeFirewall(_actions);
        var engine = BuildEngine(settings, ollama, firewall);

        await engine.TickAsync(true);

        Assert.Equal(["stop"], _actions);
    }

    [Fact]
    public async Task Hysteresis_DoesNotPauseUntilDelayElapsed()
    {
        var settings = NoDelay();
        settings.PauseDelaySeconds = 10;
        var ollama = new FakeOllama(_actions);
        var firewall = new FakeFirewall(_actions);
        var engine = BuildEngine(settings, ollama, firewall);

        await engine.TickAsync(true);                 // t=0, starts the timer
        Assert.Equal(GuardState.Online, engine.State);

        _now = _now.AddSeconds(5);
        await engine.TickAsync(true);                 // t=5, still below threshold
        Assert.Equal(GuardState.Online, engine.State);

        _now = _now.AddSeconds(6);
        await engine.TickAsync(true);                 // t=11, threshold passed
        Assert.Equal(GuardState.PausedGaming, engine.State);
    }

    [Fact]
    public async Task Hysteresis_TransientGamingSignal_DoesNotPause()
    {
        var settings = NoDelay();
        settings.PauseDelaySeconds = 10;
        var ollama = new FakeOllama(_actions);
        var firewall = new FakeFirewall(_actions);
        var engine = BuildEngine(settings, ollama, firewall);

        await engine.TickAsync(true);    // t=0
        _now = _now.AddSeconds(5);
        await engine.TickAsync(false);   // signal gone before threshold -> resets
        _now = _now.AddSeconds(20);
        await engine.TickAsync(false);

        Assert.Equal(GuardState.Online, engine.State);
        Assert.Empty(_actions);
    }

    [Fact]
    public async Task ManualForce_OverridesDetection()
    {
        var settings = NoDelay();
        settings.AutoGamingDetection = false; // auto off
        var ollama = new FakeOllama(_actions);
        var firewall = new FakeFirewall(_actions);
        var engine = BuildEngine(settings, ollama, firewall);

        await engine.SetManualForceAsync(true);
        Assert.Equal(GuardState.PausedManual, engine.State);
        Assert.Equal(["block", "stop"], _actions);

        _actions.Clear();
        await engine.SetManualForceAsync(false);
        Assert.Equal(GuardState.Online, engine.State);
        Assert.Equal(["start", "unblock"], _actions);
    }

    [Fact]
    public async Task AutoDetectionDisabled_GamingSignalIgnored()
    {
        var settings = NoDelay();
        settings.AutoGamingDetection = false;
        var ollama = new FakeOllama(_actions);
        var firewall = new FakeFirewall(_actions);
        var engine = BuildEngine(settings, ollama, firewall);

        await engine.TickAsync(true);

        Assert.Equal(GuardState.Online, engine.State);
        Assert.Empty(_actions);
    }

    private static GuardSettings NoDelay() => new()
    {
        AutoGamingDetection = true,
        UseFirewallGate = true,
        PauseDelaySeconds = 0,
        ResumeDelaySeconds = 0,
        DrainSeconds = 0,
    };

    public void Dispose()
    {
        _log.Dispose();
        try
        {
            Directory.Delete(_tempDir, recursive: true);
        }
        catch (IOException)
        {
            // Best effort.
        }
    }

    private sealed class FakeOllama(List<string> actions) : IOllamaController
    {
        public bool Running { get; private set; } = true;

        public void Stop()
        {
            actions.Add("stop");
            Running = false;
        }

        public void Start()
        {
            actions.Add("start");
            Running = true;
        }

        public bool IsRunning() => Running;

        public bool IsHealthy() => Running;
    }

    private sealed class FakeFirewall(List<string> actions) : IFirewallGate
    {
        public bool IsConfigured() => true;

        public void Block() => actions.Add("block");

        public void Unblock() => actions.Add("unblock");
    }

    private sealed class NoopAutostart : IAutostartService
    {
        public bool IsEnabled() => false;

        public void Apply(bool enabled) { }
    }
}
