using MemOptimizer.Core.Actions;
using MemOptimizer.Core.Analysis;
using MemOptimizer.Core.Probes;
using static MemOptimizer.Tests.Fixtures;

namespace MemOptimizer.Tests;

public class PartNumberDecoderTests
{
    [Theory]
    [InlineData("BLS8G4D32AESEK.M8FE1", 3200u)]  // Crucial Ballistix Sport LT
    [InlineData("BLS2K8G4D32AESEK", 3200u)]
    [InlineData("BL8G32C16U4B", 3200u)]          // Crucial Ballistix
    [InlineData("BL2K16G36C16U4B", 3600u)]
    [InlineData("F4-3200C16D-16GVKB", 3200u)]    // G.Skill
    [InlineData("F5-6000J3038F16GX2-TZ5RK", 6000u)]
    [InlineData("CMK16GX4M2B3200C16", 3200u)]    // Corsair
    [InlineData("CMK32GX5M2B5600C36", 5600u)]
    [InlineData("KF432C16BB/8", 3200u)]          // Kingston FURY
    [InlineData("HX426C16FB3/8", 2666u)]         // HyperX: "26" is 2666, not 2600
    [InlineData("KF556C40BBK2-32", 5600u)]
    [InlineData("PVS416G320C6K", 3200u)]         // Patriot
    [InlineData("PVS416G266C6", 2666u)]
    [InlineData("AX4U32008G16A-SB10", 3200u)]    // ADATA XPG
    [InlineData("TF3D416G3200HC16F", 3200u)]     // TeamGroup
    [InlineData("Generic DDR5-6400 kit", 6400u)]
    public void DecodesAdvertisedSpeed(string partNumber, uint expected)
    {
        Assert.Equal(expected, PartNumberDecoder.TryGetRatedSpeed(partNumber));
    }

    [Theory]
    [InlineData("M378A1K43EB2-CWE")] // Samsung JEDEC module: WMI already reports its rating
    [InlineData("CT8G4DFRA32A")]     // Crucial JEDEC module
    [InlineData("")]
    [InlineData("   ")]
    public void ReturnsNullForJedecOrUnknownParts(string partNumber)
    {
        Assert.Null(PartNumberDecoder.TryGetRatedSpeed(partNumber));
    }
}

public class ChannelParserTests
{
    [Theory]
    [InlineData("ChannelA-DIMM2", "BANK 1", 'A')]   // Intel
    [InlineData("ChannelB-DIMM0", "BANK 2", 'B')]
    [InlineData("DIMM 1", "P0 CHANNEL A", 'A')]     // AMD: channel only in the bank label
    [InlineData("DIMM_B2", "BANK 3", 'B')]          // ASUS
    [InlineData("A1", "", 'A')]
    public void ParsesChannel(string locator, string bank, char expected)
    {
        Assert.Equal(expected, ChannelParser.TryGetChannel(Module(locator, bank: bank)));
    }

    [Theory]
    [InlineData("DIMM1", "BANK 0")]         // Dell-style labels carry no channel
    [InlineData("ChannelAB-DIMM0", "")]     // letter run is not a single channel letter
    [InlineData("", "")]
    public void ReturnsNullWhenNoChannelIsEncoded(string locator, string bank)
    {
        Assert.Null(ChannelParser.TryGetChannel(Module(locator, bank: bank)));
    }
}

public class PagefileConfigTests
{
    [Fact]
    public void ParsesFixedSizes()
    {
        var (automatic, settings) = PagefileConfig.Parse([@"c:\pagefile.sys 24576 49152"]);

        Assert.False(automatic);
        var s = Assert.Single(settings);
        Assert.Equal(@"c:\pagefile.sys", s.Path);
        Assert.Equal(24576u, s.InitialMb);
        Assert.Equal(49152u, s.MaximumMb);
        Assert.False(s.SystemManagedSize);
    }

    [Fact]
    public void QuestionMarkDriveMeansAutomaticallyManaged()
    {
        var (automatic, settings) = PagefileConfig.Parse([@"?:\pagefile.sys"]);

        Assert.True(automatic);
        Assert.True(Assert.Single(settings).SystemManagedSize);
    }

    [Fact]
    public void ZeroSizesOrMissingSizesMeanSystemManagedSizeOnThatDrive()
    {
        var (automatic, settings) = PagefileConfig.Parse([@"c:\pagefile.sys 0 0", @"d:\pagefile.sys", ""]);

        Assert.False(automatic);
        Assert.Equal(2, settings.Count);
        Assert.All(settings, s => Assert.True(s.SystemManagedSize));
    }

    [Fact]
    public void EmptyValueMeansNoPagefile()
    {
        var (automatic, settings) = PagefileConfig.Parse([]);

        Assert.False(automatic);
        Assert.Empty(settings);
    }

    [Theory]
    [InlineData(@"c:\pagefile.sys 24576 49152", true)]
    [InlineData(@"?:\pagefile.sys", true)]
    [InlineData(@"D:\pagefile.sys 0 0", true)]
    [InlineData(@"c:\windows\system32\config\SAM", false)]
    [InlineData(@"\\server\share\pagefile.sys", false)]
    [InlineData(@"c:\pagefile.sys 1 2 3", false)]
    [InlineData(@"c:\pagefile.sys; del", false)]
    [InlineData("", false)]
    public void BackupValidationOnlyAcceptsPagefileEntries(string entry, bool valid)
    {
        Assert.Equal(valid, PagefileManager.IsValid([entry]));
    }

    [Fact]
    public void BackupOfDisabledPagefileIsValid()
    {
        Assert.True(PagefileManager.IsValid([]));
    }
}
