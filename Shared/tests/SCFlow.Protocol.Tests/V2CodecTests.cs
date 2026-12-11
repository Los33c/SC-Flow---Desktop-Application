using SCFlow.Protocol.Device;
using SCFlow.Protocol.Device.V2;

namespace SCFlow.Protocol.Tests;

public class V2CodecTests
{
    [Fact]
    public void LdacStatus_parses_reply_and_notification()
    {
        Assert.Equal((true, true), V2Codec.ParseLdacStatus([0xE3, 0x02, 0x00, 0x00]));
        Assert.Equal((false, false), V2Codec.ParseLdacStatus([0xE5, 0x02, 0x01, 0x01]));
        Assert.Equal((true, false), V2Codec.ParseLdacStatus([0xE5, 0x02, 0x00, 0x01]));
    }

    [Fact]
    public void LdacStatus_rejects_other_types_and_bad_bytes()
    {
        Assert.Null(V2Codec.ParseLdacStatus([0xE3, 0x00, 0x00, 0x00]));
        Assert.Null(V2Codec.ParseLdacStatus([0xE3, 0x02, 0x00]));
        Assert.Null(V2Codec.ParseLdacStatus([0xE3, 0x02, 0x00, 0x05]));
        Assert.Null(V2Codec.ParseLdacStatus([0xE7, 0x02, 0x00, 0x00]));
    }

    [Fact]
    public void NcAsm_type17_parse_matches_spec_example()
    {
        var s = V2Codec.ParseNcAsmParam([0x67, 0x17, 0x01, 0x01, 0x00, 0x00, 0x14])!;
        Assert.True(s.Enabled);
        Assert.Equal(NcAsmModeKind.NoiseCancelling, s.Mode);
        Assert.False(s.VoiceFocus);
        Assert.Equal(20, s.AmbientLevel);
    }

    [Fact]
    public void NcAsm_type17_set_ambient_voice_matches_spec_example()
    {
        var bytes = V2Codec.SetNcAsmParam(0x17, new NcAsmState { Mode = NcAsmModeKind.Ambient, VoiceFocus = true, AmbientLevel = 10 });
        Assert.Equal(new byte[] { 0x68, 0x17, 0x01, 0x01, 0x01, 0x01, 0x0A }, bytes);
    }

    [Fact]
    public void NcAsm_off_clears_total_effect()
    {
        var bytes = V2Codec.SetNcAsmParam(0x17, new NcAsmState { Mode = NcAsmModeKind.Off, AmbientLevel = 10 });
        Assert.Equal(new byte[] { 0x68, 0x17, 0x01, 0x00, 0x00, 0x00, 0x0A }, bytes);
    }

    [Theory]
    [InlineData((byte)0x15)] [InlineData((byte)0x16)] [InlineData((byte)0x18)] [InlineData((byte)0x19)]
    [InlineData((byte)0x12)] [InlineData((byte)0x13)] [InlineData((byte)0x14)] [InlineData((byte)0x22)] [InlineData((byte)0x01)]
    public void NcAsm_set_then_parse_round_trips(byte type)
    {
        var mode = type is 0x22 ? NcAsmModeKind.Ambient : NcAsmModeKind.NoiseCancelling;
        var state = new NcAsmState { Mode = mode, NcValue = 0x02, VoiceFocus = type != 0x01, AmbientLevel = type is 0x12 or 0x01 ? 0 : 7 };
        var set = V2Codec.SetNcAsmParam(type, state);
        set[0] = V2Codec.NcRetParam;
        var back = V2Codec.ParseNcAsmParam(set)!;
        Assert.Equal(mode, back.Mode);
        Assert.Equal(state.AmbientLevel, back.AmbientLevel);
    }

    [Fact]
    public void Eq_preset_capability_and_param()
    {
        byte[] cap = [0x51, 0x00, 5, 21, 2, 0x01, 4, (byte)'R', (byte)'o', (byte)'c', (byte)'k', 0xA0, 0];
        var (bands, steps, presets) = V2Codec.ParseEqPresetCapability(cap);
        Assert.Equal(5, bands);
        Assert.Equal(21, steps);
        Assert.Equal(["Rock", "Custom"], presets.Select(p => p.Name));

        var set = V2Codec.SetEqPreset(0x00, 0xA0, [10, 12, 10, 8, 10]);
        Assert.Equal(new byte[] { 0x58, 0x00, 0xA0, 5, 10, 12, 10, 8, 10 }, set);
        set[0] = V2Codec.EqRetParam;
        var (preset, levels) = V2Codec.ParseEqPresetParam(set)!.Value;
        Assert.Equal(0xA0, preset);
        Assert.Equal([10, 12, 10, 8, 10], levels);
    }

    [Fact]
    public void Eq_extended_info_marks_clear_bass()
    {
        byte[] p = [0x5B, 0x00, 3, 0x10, 0x00, 0x01, 0x01, 0x01, 0x90, 0x02, 0x00, 0x10];
        var bands = V2Codec.ParseEqExtendedInfo(p);
        Assert.True(bands[0].IsClearBass);
        Assert.Equal("400", bands[1].Label);
        Assert.Equal("16k", bands[2].Label);
    }

    [Fact]
    public void General_setting_list_capability_and_inverted_boolean()
    {
        byte[] cap = [0xD1, 0xD2, 0x01, 0x00, 2, (byte)'H', (byte)'i', 0, 2, 0x00, 1, (byte)'A', 0, 0x00, 1, (byte)'B', 0];
        var gs = V2Codec.ParseGeneralSettingCapability(cap);
        Assert.Equal(GeneralSettingKind.List, gs.Kind);
        Assert.Equal("Hi", gs.Title);
        Assert.Equal(["A", "B"], gs.Items.Select(i => i.Name));

        Assert.Equal(new byte[] { 0xD8, 0xD1, 0x00, 0x00 }, V2Codec.SetGeneralSetting(0xD1, GeneralSettingKind.Boolean, 1));
        Assert.Equal(1, V2Codec.ParseGeneralSettingParam([0xD9, 0xD1, 0x00, 0x00])!.Value.Value);
    }
}
