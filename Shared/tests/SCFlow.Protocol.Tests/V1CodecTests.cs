using SCFlow.Protocol.Device;
using SCFlow.Protocol.Device.V1;
using Xunit;

namespace SCFlow.Protocol.Tests;

public class V1CodecTests
{
    private static readonly byte[] XmCap = [0x61, 0x02, 0x02, 0x02, 0x01, 0x02, 0x00, 0x14, 0x01, 0x14];

    [Fact]
    public void NcAsmCapability_DualSingleWithLevels()
    {
        var c = V1Codec.ParseNcAsmCaps(XmCap);
        Assert.Equal(V1Codec.SetDualSingleOff, c.NcSettingType);
        Assert.Equal(V1Codec.SetLevel, c.AsmSettingType);
        Assert.True(c.HasVoice);
        var cap = V1Codec.ToCapability(c);
        Assert.True(cap.HasNcModeSelect);
        Assert.True(cap.HasAmbientLevel);
        Assert.Equal(20, cap.AmbientMax);
    }

    [Theory]
    [InlineData(NcAsmModeKind.NoiseCancelling, 0x02, false, 0, "68 02 11 02 02 01 00 00")]
    [InlineData(NcAsmModeKind.NoiseCancelling, 0x01, false, 0, "68 02 11 02 01 01 00 00")]
    [InlineData(NcAsmModeKind.Ambient, 0x02, false, 10, "68 02 11 02 00 01 00 0A")]
    [InlineData(NcAsmModeKind.Ambient, 0x02, true, 10, "68 02 11 02 00 01 01 0A")]
    [InlineData(NcAsmModeKind.Off, 0x02, false, 10, "68 02 00 02 00 01 00 00")]
    public void NcAsmSet_MatchesSpecExamples(NcAsmModeKind mode, byte ncValue, bool voice, int level, string expected)
    {
        var c = V1Codec.ParseNcAsmCaps(XmCap);
        var s = new NcAsmState { Mode = mode, NcValue = ncValue, VoiceFocus = voice, AmbientLevel = level };
        Assert.Equal(expected, Convert.ToHexString(V1Codec.SetNcAsmParam(c, s, true)).Chunk(2).Select(x => new string(x)).Aggregate((a, b) => a + " " + b));
    }

    [Fact]
    public void NcAsmParam_RoundTrips()
    {
        var c = V1Codec.ParseNcAsmCaps(XmCap);
        var s = new NcAsmState { Mode = NcAsmModeKind.Ambient, VoiceFocus = true, AmbientLevel = 7 };
        var wire = V1Codec.SetNcAsmParam(c, s, true);
        wire[0] = 0x67;
        var back = V1Codec.ParseNcAsmParam(wire)!;
        Assert.Equal(NcAsmModeKind.Ambient, back.Mode);
        Assert.True(back.VoiceFocus);
        Assert.Equal(7, back.AmbientLevel);

        var nc = V1Codec.ParseNcAsmParam([0x69, 0x02, 0x11, 0x02, 0x01, 0x01, 0x00, 0x00])!;
        Assert.Equal(NcAsmModeKind.NoiseCancelling, nc.Mode);
        Assert.Equal(0x01, nc.NcValue);
    }

    [Fact]
    public void NcOnlyAndAsmOnly()
    {
        var nc = V1Codec.ParseNcAsmCaps([0x61, 0x01, 0x00]);
        Assert.True(V1Codec.ToCapability(nc).NcOnly);
        Assert.Equal(new byte[] { 0x68, 0x01, 0x00, 0x01 }, V1Codec.SetNcAsmParam(nc, new NcAsmState { Mode = NcAsmModeKind.NoiseCancelling }, true));

        var asm = V1Codec.ParseNcAsmCaps([0x61, 0x03, 0x00, 0x02, 0x00, 0x00, 0x01, 0x00]);
        Assert.True(V1Codec.ToCapability(asm).AmbientOnly);
        Assert.Equal(new byte[] { 0x68, 0x03, 0x01, 0x00, 0x01, 0x01 },
            V1Codec.SetNcAsmParam(asm, new NcAsmState { Mode = NcAsmModeKind.Ambient, VoiceFocus = true }, true));

        var onOff = V1Codec.ParseNcAsmCaps([0x61, 0x02, 0x00, 0x01, 0x00, 0x01, 0x00, 0x00]);
        Assert.Equal(new byte[] { 0x68, 0x02, 0x01, 0x00, 0x01, 0x00, 0x00, 0x00 },
            V1Codec.SetNcAsmParam(onOff, new NcAsmState { Mode = NcAsmModeKind.NoiseCancelling }, true));
    }

    [Fact]
    public void EqCapabilityAndParam()
    {
        byte[] cap = [0x51, 0x01, 0x06, 0x15, 0x02, 0x00, 0x00, 0x10, 0x06, (byte)'B', (byte)'r', (byte)'i', (byte)'g', (byte)'h', (byte)'t'];
        var (bands, steps, presets) = V1Codec.ParseEqCapability(cap);
        Assert.Equal(6, bands);
        Assert.Equal(21, steps);
        Assert.Equal(2, presets.Count);
        Assert.Equal("Bright", presets[1].Name);

        var p = V1Codec.ParseEqParam([0x57, 0x01, 0xA0, 0x06, 10, 10, 12, 10, 8, 10])!.Value;
        Assert.Equal(0xA0, p.Preset);
        Assert.Equal(new[] { 10, 10, 12, 10, 8, 10 }, p.Levels);

        Assert.Equal(new byte[] { 0x58, 0x01, 0x10, 0x00 }, V1Codec.SetEqPreset(0x01, 0x10));
        Assert.Equal(new byte[] { 0x58, 0x01, 0xFF, 0x02, 0x05, 0x0F }, V1Codec.SetEqBands([5, 15]));
        Assert.Equal(new byte[] { 0x58, 0x02, 0xFE }, V1Codec.SetEbb(-2));
    }

    [Fact]
    public void GeneralSetting_V1LayoutHasStringBeforeType()
    {
        byte[] p = [0xD1, 0xD1, 0x00, 0x05, (byte)'T', (byte)'i', (byte)'t', (byte)'l', (byte)'e', 0x00, 0x01];
        var gs = V1Headset.ParseV1GeneralSetting(p)!;
        Assert.Equal("Title", gs.Title);
        Assert.Equal(GeneralSettingKind.Boolean, gs.Kind);
    }

    [Fact]
    public void V2GeneralSetting_MultipointUsesSonyWording()
    {
        var p = Convert.FromHexString("D1D20001124D554C5449504F494E545F53455454494E471A4D554C5449504F494E545F53455454494E475F53554D4D415259");
        var gs = SCFlow.Protocol.Device.V2.V2Codec.ParseGeneralSettingCapability(p);
        Assert.Equal(Labels.MultipointTitle, gs.Title);
        Assert.Equal(GeneralSettingKind.Boolean, gs.Kind);
        Assert.Contains("two devices", gs.Summary);
    }

    [Theory]
    [InlineData("SIDETONE_SETTING", "Hear your own voice during calls")]
    [InlineData("TAP_SENSITIVITY_SETTING_ELEM_HIGH", "High")]
    [InlineData("ASSIGNABLE_KEY_ELEM_VR_SUM", "")]
    [InlineData("SOME_FUTURE_SETTING", "Some future setting")]
    [InlineData("SOME_FUTURE_SETTING_SUMMARY", "")]
    public void GsName_MapsSonyNames(string raw, string expected) => Assert.Equal(expected, Labels.GsName(raw));
}
