namespace SCFlow.Protocol.Device.V1;

public static class V1Codec
{
    public const byte NcOnly = 0x01, NcAndAsm = 0x02, AsmOnly = 0x03;
    public const byte SetOnOff = 0x00, SetLevel = 0x01, SetDualSingleOff = 0x02;
    public const byte EffectOff = 0x00, EffectOn = 0x01, EffectDragging = 0x10, EffectDone = 0x11;

    public sealed record NcAsmCaps(byte Type, byte NcSettingType, byte AsmSettingType, int NormalSteps, int VoiceSteps, bool HasVoice);

    public static NcAsmCaps ParseNcAsmCaps(ReadOnlySpan<byte> p)
    {
        if (p.Length < 3) return new NcAsmCaps(p.Length > 1 ? p[1] : NcAndAsm, SetDualSingleOff, SetLevel, 20, 20, true);
        var r = new PayloadReader(p, 1);
        byte type = r.U8();
        if (type == NcOnly) return new NcAsmCaps(type, r.U8(), SetOnOff, 0, 0, false);
        byte ncType = SetOnOff;
        if (type == NcAndAsm) { ncType = r.U8(); r.U8(); }
        byte asmType = r.U8();
        int n = r.AtEnd ? 0 : r.U8();
        int normal = 0, voice = 0; bool hasVoice = false;
        for (int i = 0; i < n && !r.AtEnd; i++)
        {
            byte id = r.U8(); int step = r.U8();
            if (id == 0x00) normal = step;
            else if (id == 0x01) { voice = step; hasVoice = true; }
        }
        return new NcAsmCaps(type, ncType, asmType, normal, voice, hasVoice);
    }

    public static NcAsmCapability ToCapability(NcAsmCaps c)
    {
        bool level = c.AsmSettingType == SetLevel;
        int max = Math.Max(c.NormalSteps, c.VoiceSteps);
        return new NcAsmCapability(c.Type,
            AmbientMin: 1, AmbientMax: level ? Math.Max(max, 1) : 1, AmbientStep: 1,
            HasVoiceFocus: c.HasVoice,
            HasNcModeSelect: c.Type == NcAndAsm && c.NcSettingType == SetDualSingleOff,
            HasAutoNc: false, HasNcSs: false, HasNoiseAdaptive: false,
            HasAmbientLevel: c.Type != NcOnly && level,
            AmbientOnly: c.Type == AsmOnly, NcOnly: c.Type == NcOnly);
    }

    public static NcAsmState? ParseNcAsmParam(ReadOnlySpan<byte> p)
    {
        if (p.Length < 2) return null;
        switch (p[1])
        {
            case NcOnly when p.Length >= 4:
                return new NcAsmState { Enabled = p[3] == 0x01, Mode = p[3] == 0x01 ? NcAsmModeKind.NoiseCancelling : NcAsmModeKind.Off };
            case NcAndAsm when p.Length >= 8:
            {
                byte effect = p[2], ncValue = p[4], asmId = p[6], asmValue = p[7];
                bool on = effect != EffectOff;
                var mode = !on ? NcAsmModeKind.Off : ncValue != 0x00 ? NcAsmModeKind.NoiseCancelling : NcAsmModeKind.Ambient;
                return new NcAsmState
                {
                    Enabled = on, Mode = mode,
                    NcValue = ncValue != 0 ? ncValue : (byte)0x02,
                    VoiceFocus = asmId == 0x01,
                    AmbientLevel = Math.Max((int)asmValue, 1),
                };
            }
            case AsmOnly when p.Length >= 6:
            {
                bool on = p[2] != EffectOff && p[5] != 0x00;
                return new NcAsmState
                {
                    Enabled = on, Mode = on ? NcAsmModeKind.Ambient : NcAsmModeKind.Off,
                    VoiceFocus = p[4] == 0x01, AmbientLevel = Math.Max((int)p[5], 1),
                };
            }
            default: return null;
        }
    }

    public static byte[] SetNcAsmParam(NcAsmCaps c, NcAsmState s, bool committed)
    {
        bool off = s.Mode == NcAsmModeKind.Off;
        byte effect = off ? EffectOff : c.AsmSettingType != SetLevel ? EffectOn : committed ? EffectDone : EffectDragging;
        switch (c.Type)
        {
            case NcOnly:
                return [0x68, NcOnly, 0x00, s.Mode == NcAsmModeKind.NoiseCancelling ? (byte)1 : (byte)0];
            case AsmOnly:
                return [0x68, AsmOnly, effect, c.AsmSettingType, s.VoiceFocus ? (byte)1 : (byte)0, off ? (byte)0 : (byte)1];
            default:
            {
                bool nc = s.Mode == NcAsmModeKind.NoiseCancelling;
                byte ncValue = 0, asmId = 0, asmValue = 0;
                if (nc)
                    ncValue = c.NcSettingType == SetDualSingleOff ? (s.NcValue is 0x01 or 0x02 ? s.NcValue : (byte)0x02) : (byte)0x01;
                else if (!off)
                {
                    asmId = s.VoiceFocus && c.HasVoice ? (byte)1 : (byte)0;
                    int max = asmId == 1 ? c.VoiceSteps : c.NormalSteps;
                    asmValue = c.AsmSettingType == SetLevel ? (byte)Math.Clamp(s.AmbientLevel, 1, Math.Max(max, 1)) : (byte)1;
                }
                return [0x68, NcAndAsm, effect, c.NcSettingType, ncValue, c.AsmSettingType, asmId, asmValue];
            }
        }
    }

    public const byte EqPresetType = 0x01, EqEbbType = 0x02, EqNonCustomType = 0x03;

    public static byte[] GetEqCapability(byte type) => [0x50, type, 0x01 ];

    public static (int BandCount, int Steps, List<EqPreset> Presets) ParseEqCapability(ReadOnlySpan<byte> p)
    {
        var r = new PayloadReader(p, 2);
        int bands = r.U8(), steps = r.U8(), n = r.U8();
        var presets = new List<EqPreset>();
        for (int i = 0; i < n && !r.AtEnd; i++)
        {
            byte id = r.U8();
            int len = r.AtEnd ? 0 : r.U8();
            string name = "";
            if (len is > 0 and <= 128)
            {
                try { name = System.Text.Encoding.UTF8.GetString(r.Bytes(len)); } catch (FormatException) { break; }
            }
            presets.Add(new EqPreset(id, string.IsNullOrWhiteSpace(name) ? Labels.EqPresetName(id) : name));
        }
        return (bands, steps, presets);
    }

    public static (byte Preset, int[] Levels)? ParseEqParam(ReadOnlySpan<byte> p)
    {
        if (p.Length < 4 || p[1] is not (EqPresetType or EqNonCustomType)) return null;
        int n = p[3];
        if (p.Length < 4 + n) return null;
        var levels = new int[n];
        for (int i = 0; i < n; i++) levels[i] = p[4 + i];
        return (p[2], levels);
    }

    public static byte[] SetEqPreset(byte type, byte preset) => [0x58, type, preset, 0x00];

    public static byte[] SetEqBands(IReadOnlyList<int> levels)
    {
        var b = new byte[4 + levels.Count];
        b[0] = 0x58; b[1] = EqPresetType; b[2] = 0xFF; b[3] = (byte)levels.Count;
        for (int i = 0; i < levels.Count; i++) b[4 + i] = (byte)Math.Clamp(levels[i], 0, 255);
        return b;
    }

    public static byte[] SetEbb(int level) => [0x58, EqEbbType, unchecked((byte)(sbyte)Math.Clamp(level, -127, 127))];
}
