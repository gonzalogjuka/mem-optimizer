using MemOptimizer.Core;
using MemOptimizer.Core.Analysis;
using MemOptimizer.Core.Probes;
using static MemOptimizer.Tests.Fixtures;

namespace MemOptimizer.Tests;

public class StartupConfigTests
{
    [Theory]
    [InlineData(new byte[] { 0x02, 0, 0, 0 }, true)]
    [InlineData(new byte[] { 0x06, 0, 0, 0 }, true)]
    [InlineData(new byte[] { 0x03, 0, 0, 0 }, false)]
    [InlineData(new byte[] { 0x07, 0, 0, 0 }, false)] // SecurityHealth disabled by policy
    [InlineData(new byte[0], true)]
    public void ApprovalFlagLowBitMeansDisabled(byte[] value, bool enabled)
    {
        Assert.Equal(enabled, StartupConfig.IsEnabled(value));
    }

    [Fact]
    public void MissingApprovalValueMeansEnabled()
    {
        Assert.True(StartupConfig.IsEnabled(null));
    }

    [Fact]
    public void DisabledValueMatchesTaskManagerFormatAndRoundTrips()
    {
        var when = new DateTime(2026, 10, 16, 12, 0, 0, DateTimeKind.Utc);

        var disabled = StartupConfig.ApprovalValue(enabled: false, when);
        var enabled = StartupConfig.ApprovalValue(enabled: true, when);

        Assert.Equal(12, disabled.Length);
        Assert.False(StartupConfig.IsEnabled(disabled));
        Assert.Equal(when.ToFileTimeUtc(), BitConverter.ToInt64(disabled, 4));
        Assert.Equal(new byte[] { 0x02, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 }, enabled);
        Assert.True(StartupConfig.IsEnabled(enabled));
    }

    [Theory]
    [InlineData(@"""C:\Program Files (x86)\Steam\steam.exe"" -silent", "steam")]
    [InlineData(@"C:\Program Files (x86)\Skillbrains\lightshot\Lightshot.exe", "Lightshot")] // unquoted path with spaces
    [InlineData(@"C:\WINDOWS\system32\SecurityHealthSystray.exe", "SecurityHealthSystray")]
    [InlineData(@"""C:\Users\u\AppData\Local\Discord\Update.exe"" --processStart Discord.exe --process-start-args ""--start-inactive""", "Discord")]
    [InlineData(@"rundll32.exe shell32.dll,Control_RunDLL", "rundll32")]
    [InlineData(@"""C:\Tools\app""", "app")]
    public void ExecutableNameMatchesTheProcessThatRuns(string command, string expected)
    {
        Assert.Equal(expected, StartupConfig.ExecutableName(command));
    }
}

public class StartupAndServiceRuleTests
{
    [Fact]
    public void EnabledStartupEntriesAreListedByMemoryAndDisabledOnesIgnored()
    {
        var startup = new[]
        {
            Startup("Small", memory: 50 * ByteSize.MiB),
            Startup("Off", enabled: false, memory: 3 * GB),
            Startup("Big", memory: GB),
            Startup("NotRunning"),
        };

        var f = Analyzer.Analyze(Snapshot(startup: startup)).ById("startup");

        Assert.Equal(Severity.Info, f.Severity);
        Assert.StartsWith("3 programa(s)", f.Title);
        Assert.DoesNotContain("Off", f.Detail);
        var lines = f.Detail.Split(Environment.NewLine);
        Assert.StartsWith("Big:", lines[0]);
        Assert.Equal("NotRunning: no está en ejecución", lines[^1]);
    }

    [Fact]
    public void NoEnabledStartupEntriesIsOk()
    {
        var f = Analyzer.Analyze(Snapshot(startup: [Startup("Off", enabled: false)])).ById("startup");

        Assert.Equal(Severity.Ok, f.Severity);
    }

    [Theory]
    [InlineData(ServiceState.Disabled)]
    [InlineData(ServiceState.Stopped)]
    public void SysMainNotRunningOffersFix(ServiceState state)
    {
        var f = Analyzer.Analyze(Snapshot(sysMain: state)).ById("sysmain");

        Assert.Equal(Severity.Info, f.Severity);
        Assert.Equal(FixAction.EnableSysMain, f.Fix);
    }

    [Fact]
    public void SysMainRunningIsOk()
    {
        Assert.Equal(Severity.Ok, Analyzer.Analyze(Snapshot(sysMain: ServiceState.Running)).ById("sysmain").Severity);
    }

    [Theory]
    [InlineData(ServiceState.Missing)]
    [InlineData(ServiceState.Unknown)]
    public void SysMainAbsentOrUnknownIsNotReported(ServiceState state)
    {
        Assert.DoesNotContain(Analyzer.Analyze(Snapshot(sysMain: state)), f => f.Id == "sysmain");
    }

    [Fact]
    public void MemoryTestErrorsAreCriticalAndListedFirst()
    {
        var findings = Analyzer.Analyze(Snapshot(memoryTest: new MemoryTestResult(DateTimeOffset.UnixEpoch, ErrorsFound: true)));

        Assert.Equal("ram.memtest", findings[0].Id);
        Assert.Equal(Severity.Critical, findings[0].Severity);
    }

    [Fact]
    public void CleanMemoryTestIsOk()
    {
        var f = Analyzer.Analyze(Snapshot(memoryTest: new MemoryTestResult(DateTimeOffset.UnixEpoch, ErrorsFound: false))).ById("ram.memtest");

        Assert.Equal(Severity.Ok, f.Severity);
    }

    [Fact]
    public void NoMemoryTestHistoryIsNotReported()
    {
        Assert.DoesNotContain(Analyzer.Analyze(Snapshot()), f => f.Id == "ram.memtest");
    }
}
