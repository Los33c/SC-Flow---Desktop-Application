namespace SCFlow.Protocol.Device.V2;

public static class V2Codec
{
    public const byte EqGetCap = 0x50, EqRetCap = 0x51, EqGetStatus = 0x52, EqRetStatus = 0x53, EqNtfyStatus = 0x55,
        EqGetParam = 0x56, EqRetParam = 0x57, EqSetParam = 0x58, EqNtfyParam = 0x59, EqGetExt = 0x5A, EqRetExt = 0x5B;
    public const byte NcGetCap = 0x60, NcRetCap = 0x61, NcGetStatus = 0x62, NcRetStatus = 0x63, NcNtfyStatus = 0x65,
        NcGetParam = 0x66, NcRetParam = 0x67, NcSetParam = 0x68, NcNtfyParam = 0x69;
    public const byte PlayGetCap = 0xA0, PlayRetCap = 0xA1, PlayGetStatus = 0xA2, PlayRetStatus = 0xA3, PlaySetStatus = 0xA4,
        PlayNtfyStatus = 0xA5, PlayGetParam = 0xA6, PlayRetParam = 0xA7, PlaySetParam = 0xA8, PlayNtfyParam = 0xA9;
    public const byte GsGetCap = 0xD0, GsRetCap = 0xD1, GsGetStatus = 0xD2, GsRetStatus = 0xD3, GsNtfyStatus = 0xD5,
        GsGetParam = 0xD6, GsRetParam = 0xD7, GsSetParam = 0xD8, GsNtfyParam = 0xD9;
    public const byte AudGetCap = 0xE0, AudRetCap = 0xE1, AudGetStatus = 0xE2, AudRetStatus = 0xE3,
        AudNtfyStatus = 0xE5, AudGetParam = 0xE6, AudRetParam = 0xE7, AudSetParam = 0xE8, AudNtfyParam = 0xE9;

    public const byte EnglishLanguage = 0x01;

    public const byte NcOnOff = 0x01, NcOnOffAsmOnOff = 0x11, NcModeSwitchAsmOnOff = 0x12, NcOnOffAsmSeamless = 0x13,
        NcModeSwitchAsmSeamless = 0x14, ModeNcAsmAutoNc = 0x15, ModeNcAsmDualSingle = 0x16, ModeNcAsmDual = 0x17,
        ModeNcNcssAsmDual = 0x18, ModeNcAsmDualNa = 0x19, AsmOnOff = 0x21, AsmSeamless = 0x22, NcAmbToggle = 0x30;

    public static readonly (byte Function, byte Inquired)[] NcAsmFunctionMap =
    [
        (0x62, 0x11), (0x64, 0x13), (0x63, 0x12), (0x65, 0x14), (0x68, 0x15), (0x6A, 0x16), (0x6B, 0x17),
        (0x6C, 0x18), (0x6D, 0x19), (0x66, 0x21), (0x67, 0x22), (0x61, 0x01),
    ];

    public static NcAsmCapability ParseNcAsmCapability(byte type, ReadOnlySpan<byte> p)
    {
        int min = 0, max = 20, step = 1;
        bool voice = false;
        if (p.Length >= 3 && type is not (NcOnOff or NcAmbToggle))
        {
            var r = new PayloadReader(p, 2);
            int n = r.U8();
            bool ranged = type is not (NcModeSwitchAsmOnOff or NcOnOffAsmOnOff or AsmOnOff);
            bool first = true;
            for (int i = 0; i < n && !r.AtEnd; i++)
            {
                byte mode = r.U8();
                if (mode == 0x01) voice = true;
                if (ranged)
                {
                    int mn = r.U8(), mx = r.U8(), st = r.U8();
                    if (first) { min = mn; max = mx; step = Math.Max(1, st); first = false; }
                }
            }
        }
        bool ranges = type is NcOnOffAsmSeamless or NcModeSwitchAsmSeamless or ModeNcAsmAutoNc or ModeNcAsmDualSingle
            or ModeNcAsmDual or ModeNcNcssAsmDual or ModeNcAsmDualNa or AsmSeamless;
        return new NcAsmCapability(type, min, max, step,
            HasVoiceFocus: voice || type is not (NcOnOff),
            HasNcModeSelect: type is NcModeSwitchAsmOnOff or NcModeSwitchAsmSeamless or ModeNcAsmAutoNc or ModeNcAsmDualSingle,
            HasAutoNc: type == ModeNcAsmAutoNc,
            HasNcSs: type == ModeNcNcssAsmDual,
            HasNoiseAdaptive: type == ModeNcAsmDualNa,
            HasAmbientLevel: ranges,
            AmbientOnly: type is AsmOnOff or AsmSeamless,
            NcOnly: type == NcOnOff);
    }

    public static byte[] GetNcAsmParam(byte type) => [NcGetParam, type];

    public static NcAsmState? ParseNcAsmParam(ReadOnlySpan<byte> p)
    {
        if (p.Length < 4) return null;
        byte type = p[1];
        if (type == NcAmbToggle) return null;
        var r = new PayloadReader(p, 3);
        bool total = r.U8() == 0x01;
        var s = new NcAsmState { Enabled = total };
        switch (type)
        {
            case NcOnOff:
                return s with { Mode = r.U8() == 0x01 && total ? NcAsmModeKind.NoiseCancelling : NcAsmModeKind.Off };
            case NcOnOffAsmOnOff:
            {
                bool nc = r.U8() == 0x01; bool voice = r.U8() == 0x01; bool asm = r.U8() == 0x01;
                return s with { Mode = !total ? NcAsmModeKind.Off : nc ? NcAsmModeKind.NoiseCancelling : asm ? NcAsmModeKind.Ambient : NcAsmModeKind.Off, VoiceFocus = voice };
            }
            case NcModeSwitchAsmOnOff:
            {
                byte nc = r.U8(); bool voice = r.U8() == 0x01; bool asm = r.U8() == 0x01;
                return s with { Mode = !total ? NcAsmModeKind.Off : nc != 0 ? NcAsmModeKind.NoiseCancelling : asm ? NcAsmModeKind.Ambient : NcAsmModeKind.Off, NcValue = nc, VoiceFocus = voice };
            }
            case NcOnOffAsmSeamless:
            {
                bool nc = r.U8() == 0x01; bool voice = r.U8() == 0x01; int lvl = r.U8();
                return s with { Mode = !total ? NcAsmModeKind.Off : nc ? NcAsmModeKind.NoiseCancelling : NcAsmModeKind.Ambient, VoiceFocus = voice, AmbientLevel = lvl };
            }
            case NcModeSwitchAsmSeamless:
            {
                byte nc = r.U8(); bool voice = r.U8() == 0x01; int lvl = r.U8();
                return s with { Mode = !total ? NcAsmModeKind.Off : nc != 0 ? NcAsmModeKind.NoiseCancelling : NcAsmModeKind.Ambient, NcValue = nc, VoiceFocus = voice, AmbientLevel = lvl };
            }
            case ModeNcAsmAutoNc or ModeNcAsmDualSingle:
            {
                byte mode = r.U8(); byte nc = r.U8(); bool voice = r.U8() == 0x01; int lvl = r.U8();
                return s with { Mode = !total ? NcAsmModeKind.Off : mode == 0 ? NcAsmModeKind.NoiseCancelling : NcAsmModeKind.Ambient, NcValue = nc, VoiceFocus = voice, AmbientLevel = lvl };
            }
            case ModeNcAsmDual:
            {
                byte mode = r.U8(); bool voice = r.U8() == 0x01; int lvl = r.U8();
                return s with { Mode = !total ? NcAsmModeKind.Off : mode == 0 ? NcAsmModeKind.NoiseCancelling : NcAsmModeKind.Ambient, VoiceFocus = voice, AmbientLevel = lvl };
            }
            case ModeNcNcssAsmDual:
            {
                byte mode = r.U8(); bool voice = r.U8() == 0x01; int lvl = r.U8();
                return s with { Mode = !total ? NcAsmModeKind.Off : mode switch { 0 => NcAsmModeKind.NoiseCancelling, 2 => NcAsmModeKind.NcSs, _ => NcAsmModeKind.Ambient }, VoiceFocus = voice, AmbientLevel = lvl };
            }
            case ModeNcAsmDualNa:
            {
                byte mode = r.U8(); bool voice = r.U8() == 0x01; int lvl = r.U8(); bool na = r.U8() == 0x01; byte sens = r.U8();
                return s with { Mode = !total ? NcAsmModeKind.Off : mode == 0 ? NcAsmModeKind.NoiseCancelling : NcAsmModeKind.Ambient, VoiceFocus = voice, AmbientLevel = lvl, NoiseAdaptive = na, NoiseAdaptiveSensitivity = sens };
            }
            case AsmOnOff:
            {
                bool voice = r.U8() == 0x01; bool asm = r.U8() == 0x01;
                return s with { Mode = total && asm ? NcAsmModeKind.Ambient : NcAsmModeKind.Off, VoiceFocus = voice };
            }
            case AsmSeamless:
            {
                bool voice = r.U8() == 0x01; int lvl = r.U8();
                return s with { Mode = total ? NcAsmModeKind.Ambient : NcAsmModeKind.Off, VoiceFocus = voice, AmbientLevel = lvl };
            }
            default:
                return null;
        }
    }

    public static byte[] SetNcAsmParam(byte type, NcAsmState s, bool committed = true)
    {
        bool total = s.Mode != NcAsmModeKind.Off;
        byte vcs = committed ? (byte)1 : (byte)0;
        byte on = total ? (byte)1 : (byte)0;
        byte voice = s.VoiceFocus ? (byte)1 : (byte)0;
        byte lvl = (byte)Math.Clamp(s.AmbientLevel, 0, 255);
        bool nc = s.Mode == NcAsmModeKind.NoiseCancelling;
        bool asm = s.Mode == NcAsmModeKind.Ambient;
        byte modeByte = s.Mode switch { NcAsmModeKind.Ambient => 1, NcAsmModeKind.NcSs => 2, _ => 0 };
        byte ncValue = nc ? (s.NcValue == 0 ? (byte)0x02 : s.NcValue) : (byte)0x00;
        return type switch
        {
            NcOnOff => [NcSetParam, type, vcs, on, nc ? (byte)1 : (byte)0],
            NcOnOffAsmOnOff => [NcSetParam, type, vcs, on, nc ? (byte)1 : (byte)0, voice, asm ? (byte)1 : (byte)0],
            NcModeSwitchAsmOnOff => [NcSetParam, type, vcs, on, ncValue, voice, asm ? (byte)1 : (byte)0],
            NcOnOffAsmSeamless => [NcSetParam, type, vcs, on, nc ? (byte)1 : (byte)0, voice, lvl],
            NcModeSwitchAsmSeamless => [NcSetParam, type, vcs, on, ncValue, voice, lvl],
            ModeNcAsmAutoNc or ModeNcAsmDualSingle => [NcSetParam, type, vcs, on, modeByte, nc ? ncValue : s.NcValue, voice, lvl],
            ModeNcAsmDual or ModeNcNcssAsmDual => [NcSetParam, type, vcs, on, modeByte, voice, lvl],
            ModeNcAsmDualNa => [NcSetParam, type, vcs, on, (byte)Math.Min(modeByte, (byte)1), voice, lvl, s.NoiseAdaptive ? (byte)1 : (byte)0, s.NoiseAdaptiveSensitivity],
            AsmOnOff => [NcSetParam, type, vcs, on, voice, asm ? (byte)1 : (byte)0],
            AsmSeamless => [NcSetParam, type, vcs, on, voice, lvl],
            _ => throw new NotSupportedException($"NC/ASM type 0x{type:X2} cannot be set"),
        };
    }

    public const byte EqPreset = 0x00, EqEbb = 0x01, EqPresetNonCustom = 0x02, EqPresetUlt = 0x03, EqPresetErr = 0x04,
        EqPresetUltB = 0x05,
        EqSoundEffect = 0x30, EqCustom = 0x31;

    public static readonly (byte Function, byte Inquired)[] EqFunctionMap =
        [(0x5C, EqPresetUltB), (0x50, EqPreset), (0x57, EqPresetErr), (0x53, EqPresetUlt), (0x52, EqPresetNonCustom)];

    public static bool HasUltByte(byte type) => type is EqPresetUlt or EqPresetUltB;

    public static byte[] GetEqCapability(byte type) => [EqGetCap, type, EnglishLanguage];

    public static (int BandCount, int Steps, List<EqPreset> Presets) ParseEqPresetCapability(ReadOnlySpan<byte> p)
    {
        var r = new PayloadReader(p, 1);
        byte type = r.U8();
        int bands = r.U8(), steps = r.U8();
        if (type == EqPresetUlt) r.U8();
        int count = r.U8();
        var presets = new List<EqPreset>();
        for (int i = 0; i < count && !r.AtEnd; i++)
        {
            byte id = r.U8();
            string name = r.Str();
            presets.Add(new EqPreset(id, string.IsNullOrWhiteSpace(name) ? Labels.EqPresetName(id) : name));
        }
        return (bands, steps, presets);
    }

    public static (int Min, int Max) ParseEbbCapability(ReadOnlySpan<byte> p) => ((sbyte)p[2], (sbyte)p[3]);

    public static List<EqBand> ParseEqExtendedInfo(ReadOnlySpan<byte> p)
    {
        var r = new PayloadReader(p, 2);
        int n = r.U8();
        var bands = new List<EqBand>();
        for (int i = 0; i < n; i++)
        {
            byte kind = r.U8();
            ushort v = r.U16();
            bands.Add(kind switch
            {
                0x01 or 0x21 => new EqBand(v >= 1000 && v % 1000 == 0 ? $"{v / 1000}k" : v >= 1000 ? $"{v / 1000.0:0.#}k" : $"{v}", false),
                0x02 or 0x22 => new EqBand($"{v}k", false),
                0x10 when v == 1 => new EqBand("Clear Bass", true),
                _ => new EqBand($"Band {i + 1}", false),
            });
        }
        return bands;
    }

    public static byte[] GetEqParam(byte type) => [EqGetParam, type];

    public static (byte Preset, int[] Levels)? ParseEqPresetParam(ReadOnlySpan<byte> p)
    {
        if (p.Length < 4) return null;
        var r = new PayloadReader(p, 1);
        byte type = r.U8();
        if (type is not (EqPreset or EqPresetNonCustom or EqPresetErr or EqPresetUlt or EqPresetUltB)) return null;
        byte preset = r.U8();
        if (HasUltByte(type)) r.U8();
        int n = r.U8();
        var levels = new int[n];
        for (int i = 0; i < n; i++) levels[i] = r.U8();
        return (preset, levels);
    }

    public static byte[] SetEqPreset(byte type, byte preset, IReadOnlyList<int>? levels = null, byte ult = 0x00)
    {
        var list = new List<byte> { EqSetParam, type, preset };
        if (HasUltByte(type)) list.Add(ult);
        levels ??= [];
        list.Add((byte)levels.Count);
        foreach (var l in levels) list.Add((byte)Math.Clamp(l, 0, 255));
        return list.ToArray();
    }

    public static byte[] SetEbb(int level) => [EqSetParam, EqEbb, unchecked((byte)(sbyte)Math.Clamp(level, -127, 127))];

    public const byte AudConnectionMode = 0x00, AudUpscaling = 0x01, AudConnectionModeLdac = 0x02, AudBgm = 0x03,
        AudUpmixCinema = 0x04, AudClassicLe = 0x05, AudVoiceContents = 0x06, AudSoundLeakage = 0x07,
        AudBgmErr = 0x09, AudUpmixSeries = 0x0A, AudUpscalingErr = 0x0B;

    public static byte[] GetAudioParam(byte type) => [AudGetParam, type];
    public static byte[] GetAudioCapability(byte type) => [AudGetCap, type];

    public static (bool SettingEnabled, bool LdacOn)? ParseLdacStatus(byte[] p)
    {
        if (p is not { Length: 4 } || p[0] is not (AudRetStatus or AudNtfyStatus) || p[1] != AudConnectionModeLdac) return null;
        if (p[2] > 0x01 || p[3] > 0x01) return null;
        return (p[2] == 0x00, p[3] == 0x00);
    }

    public const byte PlayCtlCallVol = 0x01, PlayCtlCallVolFn = 0x02, PlayCtlFn = 0x03, MusicVolume = 0x20,
        CallVolume = 0x21, MusicVolumeMute = 0x30, CallVolumeMute = 0x31;

    public static byte[] PlaybackControl(byte type, byte control) => [PlaySetStatus, type, 0x00, control];
    public static byte[] SetVolume(byte type, int volume) => [PlaySetParam, type, (byte)Math.Clamp(volume, 0, 255)];

    public static (string Track, string Album, string Artist)? ParseTrackInfo(ReadOnlySpan<byte> p)
    {
        try
        {
            var r = new PayloadReader(p, 2);
            var names = new string[4];
            for (int i = 0; i < 4; i++)
            {
                byte status = r.U8();
                string s = r.Str();
                names[i] = status == 0x02 ? s : "";
            }
            return (names[0], names[1], names[2]);
        }
        catch (FormatException) { return null; }
    }

    public static byte[] GetGeneralSettingCapability(byte type) => [GsGetCap, type, EnglishLanguage];

    public static GeneralSetting ParseGeneralSettingCapability(ReadOnlySpan<byte> p)
    {
        var r = new PayloadReader(p, 1);
        byte type = r.U8();
        var kind = (GeneralSettingKind)r.U8();
        var (title, summary) = ReadGsName(ref r);
        var items = new List<GeneralSettingItem>();
        if (kind == GeneralSettingKind.List)
        {
            int n = r.U8();
            for (int i = 0; i < n; i++)
            {
                var (name, desc) = ReadGsName(ref r);
                items.Add(new GeneralSettingItem(name, desc));
            }
        }
        return new GeneralSetting(type, kind, title, summary, items);
    }

    private static (string, string) ReadGsName(ref PayloadReader r)
    {
        byte format = r.U8();
        string a = r.Str(), b = r.Str();
        if (format == 0x01) { a = Labels.GsName(a); b = Labels.GsName(b); }
        return (a, b);
    }

    public static (byte Type, GeneralSettingKind Kind, int Value)? ParseGeneralSettingParam(ReadOnlySpan<byte> p)
    {
        if (p.Length < 4) return null;
        var kind = (GeneralSettingKind)p[2];
        int v = kind == GeneralSettingKind.Boolean ? (p[3] == 0x00 ? 1 : 0) : p[3];
        return (p[1], kind, v);
    }

    public static byte[] SetGeneralSetting(byte type, GeneralSettingKind kind, int value) =>
        [GsSetParam, type, (byte)kind, kind == GeneralSettingKind.Boolean ? (value != 0 ? (byte)0x00 : (byte)0x01) : (byte)value];
}
