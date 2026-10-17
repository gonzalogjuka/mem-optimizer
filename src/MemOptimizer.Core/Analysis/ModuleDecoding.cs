using System.Globalization;
using System.Text.RegularExpressions;

namespace MemOptimizer.Core.Analysis;

/// <summary>
/// Derives the advertised (XMP/EXPO) speed from enthusiast-kit part numbers. WMI only reports the JEDEC
/// SPD speed, so a DDR4-3200 kit running at its 2666 fallback looks "correct" without this.
/// </summary>
public static partial class PartNumberDecoder
{
    private static readonly uint[] KnownSpeeds =
    [
        2133, 2400, 2666, 2800, 2933, 3000, 3200, 3333, 3466, 3600, 3733, 3800, 4000, 4133, 4266, 4400, 4600,
        4800, 5200, 5600, 6000, 6200, 6400, 6600, 6800, 7000, 7200, 7600, 8000, 8200, 8400, 8800,
    ];

    // Each pattern captures the speed code: 4 digits = MT/s, 3 digits = MT/s / 10, 2 digits = MT/s / 100.
    private static readonly Regex[] Patterns =
    [
        CrucialBallistixDdr4(), // BLS8G4D32AESEK, BLS2K8G4D32AESEK
        CrucialBallistix(),     // BL8G32C16U4B, BL2K16G36C16U4B
        GSkill(),               // F4-3200C16D-16GVKB, F5-6000J3038F16GX2-TZ5RK
        Corsair(),              // CMK16GX4M2B3200C16, CMK32GX5M2B5600C36
        KingstonFury(),         // KF432C16BB/8, KF556C40BBK2-32, HX426C16FB3/8
        Patriot(),              // PVS416G320C6K, PVB416G360C8K
        Adata(),                // AX4U32008G16A-SB10
        TeamGroup(),            // TF3D416G3200HC16F, FF3D516G6000HC38A
        GenericDdr(),           // "DDR4-3200", "DDR5 6000"
    ];

    public static uint? TryGetRatedSpeed(string partNumber)
    {
        if (string.IsNullOrWhiteSpace(partNumber))
            return null;
        string pn = partNumber.Trim();
        foreach (var regex in Patterns)
        {
            var match = regex.Match(pn);
            if (match.Success)
                return Normalize(match.Groups["speed"].Value);
        }
        return null;
    }

    private static uint? Normalize(string code)
    {
        uint value = uint.Parse(code, CultureInfo.InvariantCulture);
        uint divisor = code.Length switch { 2 => 100, 3 => 10, _ => 1 };
        // "26" is 2666 and "293" is 2933: pick the known speed whose leading digits match the code.
        uint speed = KnownSpeeds.FirstOrDefault(s => s / divisor == value);
        if (speed == 0)
            speed = value * divisor;
        return speed is >= 1600 and <= 10000 ? speed : null;
    }

    [GeneratedRegex(@"^BL[A-Z]?\d*K?\d+G4D(?<speed>\d{2})", RegexOptions.IgnoreCase)]
    private static partial Regex CrucialBallistixDdr4();

    [GeneratedRegex(@"^BL\d*K?\d+G(?<speed>\d{2})C\d{2}", RegexOptions.IgnoreCase)]
    private static partial Regex CrucialBallistix();

    [GeneratedRegex(@"^F[45]-(?<speed>\d{4})[A-Z]", RegexOptions.IgnoreCase)]
    private static partial Regex GSkill();

    [GeneratedRegex(@"^CM[A-Z0-9]*X[45]M\d[A-Z]?(?<speed>\d{4})C\d{2}", RegexOptions.IgnoreCase)]
    private static partial Regex Corsair();

    [GeneratedRegex(@"^(?:KF|HX)[45](?<speed>\d{2})C\d{2}", RegexOptions.IgnoreCase)]
    private static partial Regex KingstonFury();

    [GeneratedRegex(@"^PV[A-Z]?[45]\d+G(?<speed>\d{3})C\d", RegexOptions.IgnoreCase)]
    private static partial Regex Patriot();

    [GeneratedRegex(@"^AX[45]U(?<speed>\d{4})", RegexOptions.IgnoreCase)]
    private static partial Regex Adata();

    [GeneratedRegex(@"^[A-Z]{2}\d[A-Z]\d+G(?<speed>\d{4})H?C\d{2}", RegexOptions.IgnoreCase)]
    private static partial Regex TeamGroup();

    [GeneratedRegex(@"DDR[45][\s-]?(?<speed>\d{4})", RegexOptions.IgnoreCase)]
    private static partial Regex GenericDdr();
}

/// <summary>Extracts the memory channel letter from SMBIOS slot labels.</summary>
public static partial class ChannelParser
{
    public static char? TryGetChannel(MemoryModule module)
    {
        foreach (var regex in new[] { ChannelWord(), DimmLetter(), SlotOnly() })
        {
            foreach (var label in new[] { module.DeviceLocator, module.BankLabel })
            {
                var match = regex.Match(label);
                if (match.Success)
                    return char.ToUpperInvariant(match.Groups["ch"].Value[0]);
            }
        }
        return null;
    }

    // "ChannelA-DIMM2" (Intel), "P0 CHANNEL A" (AMD), "Channel B DIMM 0"
    [GeneratedRegex(@"CHANNEL\s*(?<ch>[A-H])(?![A-Z])", RegexOptions.IgnoreCase)]
    private static partial Regex ChannelWord();

    // "DIMM_A1", "DIMM A2", "DIMMB1"
    [GeneratedRegex(@"DIMM[_\s-]?(?<ch>[A-H])\d", RegexOptions.IgnoreCase)]
    private static partial Regex DimmLetter();

    // "A1", "B2"
    [GeneratedRegex(@"^(?<ch>[A-H])\d$", RegexOptions.IgnoreCase)]
    private static partial Regex SlotOnly();
}
