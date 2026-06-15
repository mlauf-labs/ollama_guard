using OllamaGuard.Services;
using Xunit;

namespace OllamaGuard.Tests;

public class SleepInhibitPolicyTests
{
    private DateTimeOffset _now = new(2026, 6, 13, 0, 0, 0, TimeSpan.Zero);

    private SleepInhibitPolicy NewPolicy() => new(() => _now);

    [Fact]
    public void Busy_WhenOnlineAndEnabled_KeepsAwake()
    {
        var policy = NewPolicy();
        Assert.True(policy.ShouldKeepAwake(serverOnline: true, enabled: true, busyNow: true, graceSeconds: 60));
    }

    [Fact]
    public void IdleWithNoPriorActivity_DoesNotKeepAwake()
    {
        var policy = NewPolicy();
        Assert.False(policy.ShouldKeepAwake(true, true, busyNow: false, graceSeconds: 60));
    }

    [Fact]
    public void StaysAwake_WithinGraceAfterActivity_ThenReleases()
    {
        var policy = NewPolicy();
        Assert.True(policy.ShouldKeepAwake(true, true, busyNow: true, graceSeconds: 60));

        _now = _now.AddSeconds(30);
        Assert.True(policy.ShouldKeepAwake(true, true, busyNow: false, graceSeconds: 60));

        _now = _now.AddSeconds(31); // 61s since last activity, past the grace window
        Assert.False(policy.ShouldKeepAwake(true, true, busyNow: false, graceSeconds: 60));
    }

    [Fact]
    public void Disabled_NeverKeepsAwake()
    {
        var policy = NewPolicy();
        Assert.False(policy.ShouldKeepAwake(true, enabled: false, busyNow: true, graceSeconds: 60));
    }

    [Fact]
    public void Offline_NeverKeepsAwake()
    {
        var policy = NewPolicy();
        Assert.False(policy.ShouldKeepAwake(serverOnline: false, enabled: true, busyNow: true, graceSeconds: 60));
    }
}
