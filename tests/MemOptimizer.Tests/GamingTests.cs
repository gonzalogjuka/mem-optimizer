using MemOptimizer.Core;
using MemOptimizer.Core.Analysis;
using MemOptimizer.Core.Native;
using static MemOptimizer.Tests.Fixtures;

namespace MemOptimizer.Tests;

public class GamingTests
{
    private static IReadOnlyList<Finding> Analyze(GamingInfo gaming, bool laptop = false) =>
        Analyzer.Analyze(Snapshot(hw: Hardware(laptop: laptop), gaming: gaming));

    [Fact]
    public void Good_settings_give_a_single_ok()
    {
        var games = Analyze(Gaming()).Where(f => f.Id.StartsWith("game")).ToList();
        Assert.Equal(Severity.Ok, Assert.Single(games).Severity);
    }

    [Theory]
    [InlineData(60, 144, true)]
    [InlineData(143, 144, false)]
    [InlineData(59, 60, false)]
    [InlineData(144, 144, false)]
    public void Refresh_rate_below_the_maximum_is_reported(int current, int max, bool reported) =>
        Assert.Equal(reported, Analyze(Gaming(current, max)).Any(f => f.Id == "game.refresh.Monitor 1" && f.Severity == Severity.Warning));

    [Fact]
    public void Each_bad_setting_has_its_own_finding()
    {
        var findings = Analyze(Gaming() with { PowerSaver = true, CpuMaxPercent = 99, GameMode = false, BackgroundRecording = true });
        Assert.Equal(Severity.Warning, findings.ById("game.power").Severity);
        Assert.Contains("99 %", findings.ById("game.cpulimit").Title);
        Assert.Equal(Severity.Info, findings.ById("game.mode").Severity);
        Assert.Equal(Severity.Info, findings.ById("game.recording").Severity);
        Assert.DoesNotContain(findings, f => f.Id == "game");
    }

    [Fact]
    public void Laptops_only_get_information() =>
        Assert.Equal(Severity.Info, Analyze(Gaming(60, 144), laptop: true).ById("game.refresh.Monitor 1").Severity);

    [Fact]
    public void An_unknown_processor_limit_is_not_reported() =>
        Assert.DoesNotContain(Analyze(Gaming() with { CpuMaxPercent = null }), f => f.Id == "game.cpulimit");

    [Theory]
    [InlineData("scan")]
    [InlineData("--elevated-child", "x", "1", "2", "C:\\")]
    [InlineData("--elevated-child", "1")]
    public void Ordinary_arguments_are_left_alone(params string[] original)
    {
        var args = original;
        Assert.False(ElevatedConsole.TryJoinCaller(ref args));
        Assert.Same(original, args);
    }
}
