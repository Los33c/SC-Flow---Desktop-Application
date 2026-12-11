namespace SCFlow.Protocol.Device.V2;

public static class V2SoundCodec
{
    public const byte SenseGetCap = 0x70, SenseRetCap = 0x71, SenseGetStatus = 0x72, SenseRetStatus = 0x73, SenseSetStatus = 0x74,
        SenseNtfyStatus = 0x75, SenseGetParam = 0x76, SenseRetParam = 0x77, SenseSetParam = 0x78, SenseNtfyParam = 0x79;
    public const byte OptGetCap = 0x80, OptRetCap = 0x81, OptGetStatus = 0x82, OptRetStatus = 0x83, OptSetStatus = 0x84,
        OptNtfyStatus = 0x85, OptGetParam = 0x86, OptRetParam = 0x87, OptSetParam = 0x88, OptNtfyParam = 0x89;
    public const byte SarGetCap = 0xB0, SarRetCap = 0xB1, SarGetStatus = 0xB2, SarRetStatus = 0xB3, SarNtfyStatus = 0xB5,
        SarGetParam = 0xB6, SarRetParam = 0xB7, SarSetParam = 0xB8, SarNtfyParam = 0xB9;

    public const byte EqTurnKey = 0x32, EqCseSelect = 0x33, EqCseReset = 0x34, EqCseCustom = 0x35, EqCseExternal = 0x36,
        EqTurnKeyMgmt = 0x37, EqUltAssign = 0x40, EqLrBalance = 0x50, EqLrAdjust = 0x51;

    public const byte AudListeningAssign = 0x08, AudUpmix360Opt = 0x0C, AudUpmix360Ht = 0x0D;

    public const byte PlayMode = 0x40;
    public const byte SarSar = 0x00, SarAutoPlay = 0x01, SarIntegratedAutoPlay = 0x02, SarGatt = 0x10,
        SarOptCompassAccel = 0x20, SarOptAccel = 0x21;
    public const byte SenseAdaptive = 0x00, SenseAdaptiveWithParam = 0x01, SenseHrSetting = 0x02, SenseHrProfile = 0x03,
        SenseHrInfo = 0x06;
    public const byte OptNcPersonalBaro = 0x00, OptNcPersonal = 0x01, OptNcBaro = 0x02, OptSoundField = 0x30, OptTvBooster = 0x31;

    public const byte On = 0x00, Off = 0x01;

    public static byte[] Get(byte cmd, byte type) => [cmd, type];

    public static byte[]? CountedList(ReadOnlySpan<byte> p, int offset)
    {
        if (p.Length <= offset) return null;
        int n = p[offset];
        if (p.Length < offset + 1 + n) return null;
        return p.Slice(offset + 1, n).ToArray();
    }

    public static (bool Enabled, byte[] Reasons)? ParseStatusWithReasons(ReadOnlySpan<byte> p)
    {
        if (p.Length < 3) return null;
        bool enabled = p[2] == 0x00;
        if (p.Length < 4) return (enabled, []);
        int n = Math.Min(p[3], p.Length - 4);
        return (enabled, p.Slice(4, n).ToArray());
    }

    public static byte[] GetEqCap(byte type) =>
        type is EqCseSelect or EqUltAssign ? [V2Codec.EqGetCap, type] : [V2Codec.EqGetCap, type, V2Codec.EnglishLanguage];

    public static (byte[] Effects, byte[] Exclusive)? ParseSoundEffectCapability(ReadOnlySpan<byte> p)
    {
        if (p.Length < 4 || p[1] != V2Codec.EqSoundEffect) return null;
        var effects = CountedList(p, 2);
        if (effects == null) return null;
        var excl = CountedList(p, 3 + effects.Length) ?? [];
        return (effects, excl);
    }

    public static (bool Enabled, List<(byte Effect, bool Enabled)> Effects)? ParseSoundEffectStatus(ReadOnlySpan<byte> p)
    {
        if (p.Length < 3 || p[1] != V2Codec.EqSoundEffect) return null;
        var list = new List<(byte, bool)>();
        if (p.Length >= 4)
            for (int i = 0; i < p[3] && 5 + i * 2 < p.Length; i++) list.Add((p[4 + i * 2], p[5 + i * 2] == 0x00));
        return (p[2] == 0x00, list);
    }

    public static byte[] SetSoundEffect(byte effect) => [V2Codec.EqSetParam, V2Codec.EqSoundEffect, effect];

    public static (int Bands, int Steps)? ParseCustomEqCapability(ReadOnlySpan<byte> p) =>
        p.Length >= 4 && p[1] == V2Codec.EqCustom ? (p[2], p[3]) : null;

    public static int[]? ParseBandLevels(ReadOnlySpan<byte> p, int offset)
    {
        if (p.Length <= offset) return null;
        int n = p[offset];
        if (p.Length < offset + 1 + n) return null;
        var levels = new int[n];
        for (int i = 0; i < n; i++) levels[i] = p[offset + 1 + i];
        return levels;
    }

    public static byte[] SetCustomEq(IReadOnlyList<int> levels)
    {
        var b = new List<byte> { V2Codec.EqSetParam, V2Codec.EqCustom, (byte)levels.Count };
        foreach (var l in levels) b.Add((byte)Math.Clamp(l, 0, 255));
        return b.ToArray();
    }

    public static (byte Preset, byte Ult, int[] Levels)? ParsePresetUltParam(ReadOnlySpan<byte> p)
    {
        if (p.Length < 5 || !V2Codec.HasUltByte(p[1])) return null;
        var levels = ParseBandLevels(p, 4);
        return levels == null ? null : (p[2], p[3], levels);
    }

    public static byte[] SetPresetUlt(byte preset, byte ult, IReadOnlyList<int> levels, byte type = V2Codec.EqPresetUlt)
    {
        var b = new List<byte> { V2Codec.EqSetParam, type, preset, ult, (byte)levels.Count };
        foreach (var l in levels) b.Add((byte)Math.Clamp(l, 0, 255));
        return b.ToArray();
    }

    public static (int A, int B, byte[] Effects)? ParseCseCapability(ReadOnlySpan<byte> p)
    {
        if (p.Length < 5 || p[1] != EqCseSelect) return null;
        var effects = p[5..].ToArray().Where(e => e is not (0xFF or 0xFE)).ToArray();
        return (p[2], p[3], effects);
    }

    public static (byte Selected, byte[] Exclusive, List<int[]> Blocks)? ParseCseSelectRet(ReadOnlySpan<byte> p)
    {
        if (p.Length < 5 || p[1] != EqCseSelect) return null;
        var excl = CountedList(p, 3);
        if (excl == null) return null;
        int pos = 4 + excl.Length;
        if (pos >= p.Length) return (p[2], excl, []);
        int m = p[pos++];
        var blocks = new List<int[]>();
        for (int i = 0; i < m; i++)
        {
            var b = ParseBandLevels(p, pos);
            if (b == null) break;
            blocks.Add(b);
            pos += 1 + b.Length;
        }
        return (p[2], excl, blocks);
    }

    public static (byte Selected, byte[] Exclusive)? ParseCseSelectNtfy(ReadOnlySpan<byte> p)
    {
        if (p.Length < 3 || p[1] != EqCseSelect) return null;
        return (p[2], CountedList(p, 3) ?? []);
    }

    public static (byte Effect, int[] Levels)? ParseCseLevelsNtfy(ReadOnlySpan<byte> p)
    {
        if (p.Length < 4 || p[1] is not (EqCseReset or EqCseCustom)) return null;
        var levels = ParseBandLevels(p, 3);
        return levels == null ? null : (p[2], levels);
    }

    public static (byte Effect, byte[] Exclusive, int[] Levels)? ParseCseExternalUpdate(ReadOnlySpan<byte> p)
    {
        if (p.Length < 5 || p[1] != EqCseExternal) return null;
        var excl = CountedList(p, 3);
        if (excl == null) return null;
        var levels = ParseBandLevels(p, 4 + excl.Length) ?? [];
        return (p[2], excl, levels);
    }

    public static byte[] SetCseSelect(byte effect) => [V2Codec.EqSetParam, EqCseSelect, effect];
    public static byte[] SetCseReset(byte effect) => [V2Codec.EqSetParam, EqCseReset, effect];

    public static byte[] SetCseCustom(byte effect, IReadOnlyList<int> levels, byte enable = On)
    {
        var b = new List<byte> { V2Codec.EqSetParam, EqCseCustom, enable, effect, (byte)levels.Count };
        foreach (var l in levels) b.Add((byte)Math.Clamp(l, 0, 255));
        return b.ToArray();
    }

    public static (int Min, int Max)? ParseUltAssignCapability(ReadOnlySpan<byte> p) =>
        p.Length >= 4 && p[1] == EqUltAssign ? (p[2], Math.Max(p[2], p[3])) : null;

    public static List<(byte Effect, bool Enabled)>? ParseUltAssign(ReadOnlySpan<byte> p)
    {
        if (p.Length < 3 || p[1] != EqUltAssign) return null;
        int n = p[2];
        if (p.Length < 3 + 2 * n) return null;
        var list = new List<(byte, bool)>();
        for (int i = 0; i < n; i++) list.Add((p[3 + 2 * i], p[4 + 2 * i] == 0x00));
        return list;
    }

    public static byte[] SetUltAssign(IReadOnlyList<(byte Effect, bool Enabled)> list)
    {
        var b = new List<byte> { V2Codec.EqSetParam, EqUltAssign, (byte)list.Count };
        foreach (var (e, en) in list) { b.Add(e); b.Add(en ? On : Off); }
        return b.ToArray();
    }

    public static byte[] SetLrBalance(bool on) => [V2Codec.EqSetParam, EqLrBalance, on ? On : Off];

    public static (int Steps, int Min, int Max)? ParseLrAdjustCapability(ReadOnlySpan<byte> p)
    {
        if (p.Length < 5 || p[1] != EqLrAdjust) return null;
        int min = p[3], max = p[4];
        if (min > max && (sbyte)p[3] <= (sbyte)p[4]) { min = (sbyte)p[3]; max = (sbyte)p[4]; }
        return (p[2], min, max);
    }

    public static (byte Phase, List<(int Step, byte Value)> Entries)? ParseLrAdjustParam(ReadOnlySpan<byte> p)
    {
        if (p.Length < 4 || p[1] != EqLrAdjust) return null;
        int n = p[3];
        if (p.Length < 4 + 2 * n) return null;
        var list = new List<(int, byte)>();
        for (int i = 0; i < n; i++) list.Add((p[4 + 2 * i], p[5 + 2 * i]));
        return (p[2], list);
    }

    public const byte LrPhaseStart = 0x00, LrPhaseTemporal = 0x01, LrPhaseCancel = 0x02, LrPhaseComplete = 0x03, LrPhaseApply = 0x04;

    public static byte[] SetLrAdjust(byte phase, IReadOnlyList<(int Step, int Value)> entries)
    {
        var b = new List<byte> { V2Codec.EqSetParam, EqLrAdjust, phase, (byte)entries.Count };
        foreach (var (s, v) in entries) { b.Add((byte)s); b.Add(unchecked((byte)v)); }
        return b.ToArray();
    }

    public static byte[] DeleteTurnKeyPreset(byte preset) => [V2Codec.EqSetParam, EqTurnKeyMgmt, preset];
    public static byte[] InstallTurnKeyPreset(byte[] blob) =>
        blob.Length is > 0 and <= 255 ? [V2Codec.EqSetParam, EqTurnKey, (byte)blob.Length, .. blob]
            : throw new ArgumentException("A turn-key EQ blob is 1–255 bytes.", nameof(blob));

    public static (bool Flexible, List<(byte Item, bool Mandatory)> Items)? ParseListeningAssignCapability(ReadOnlySpan<byte> p)
    {
        if (p.Length < 4 || p[1] != AudListeningAssign) return null;
        var list = new List<(byte, bool)>();
        for (int i = 0; i < p[3] && 5 + 2 * i < p.Length; i++)
        {
            byte item = p[4 + 2 * i];
            if (!list.Exists(x => x.Item1 == item)) list.Add((item, p[5 + 2 * i] == 0x00));
        }
        return (p[2] == 0x01, list);
    }

    public static byte[]? ParseListeningAssignParam(ReadOnlySpan<byte> p) =>
        p.Length >= 3 && p[1] == AudListeningAssign ? CountedList(p, 2) : null;

    public static byte[] SetListeningAssign(IReadOnlyList<byte> items) =>
        [V2Codec.AudSetParam, AudListeningAssign, (byte)items.Count, .. items];

    public static byte[]? ParseUpmix360Capability(ReadOnlySpan<byte> p)
    {
        if (p.Length < 3) return null;
        return p[1] switch
        {
            AudUpmix360Opt => CountedList(p, 3),
            AudUpmix360Ht => CountedList(p, 2),
            _ => null,
        };
    }

    public static List<(byte Item, bool On)>? ParseUpmix360Param(ReadOnlySpan<byte> p)
    {
        if (p.Length < 3 || p[1] is not (AudUpmix360Opt or AudUpmix360Ht)) return null;
        int n = p[2];
        if (p.Length < 3 + 2 * n) return null;
        var list = new List<(byte, bool)>();
        for (int i = 0; i < n; i++) list.Add((p[3 + 2 * i], p[4 + 2 * i] == On));
        return list;
    }

    public static byte[] SetUpmix360(byte type, byte item, bool on) => [V2Codec.AudSetParam, type, item, on ? On : Off];

    public static (byte Type, int Volume, bool? Muted)? ParseVolumeParam(ReadOnlySpan<byte> p)
    {
        if (p.Length < 3 || p[1] is not (V2Codec.MusicVolume or V2Codec.CallVolume or V2Codec.MusicVolumeMute or V2Codec.CallVolumeMute)) return null;
        bool? muted = p[1] is V2Codec.MusicVolumeMute or V2Codec.CallVolumeMute && p.Length >= 4 ? p[3] == On : null;
        return (p[1], p[2], muted);
    }

    public static byte[] SetPlayMode(byte mode) => [V2Codec.PlaySetParam, PlayMode, mode];

    public static byte[] SetGattConnectable(bool on) => [SarSetParam, SarGatt, on ? On : Off];
    public static byte[] SetSarCalibration(byte type, byte state) => [SarSetParam, type, state];

    public const byte CalAccelStart = 0x00, CalCompassStart = 0x03, CalFinish = 0x06;

    public static int SenseItemBodyLength(byte function) => function switch
    {
        0x00 or 0x01 or 0x02 or 0x03 or 0x06 or 0x07 => 5,
        0x04 or 0x05 => 6,
        0x08 => 7,
        0x10 or 0x20 => 1,
        _ => -1,
    };

    public static byte SenseFunctionForNcType(byte ncType) => ncType switch
    {
        0x11 => 0x00, 0x12 => 0x01, 0x13 => 0x02, 0x14 => 0x03, 0x15 => 0x04, 0x16 => 0x05,
        0x17 => 0x06, 0x18 => 0x07, 0x19 => 0x08, _ => 0xFF,
    };

    public static byte[]? BuildSenseNcItem(byte ncType, NcAsmState s)
    {
        byte f = SenseFunctionForNcType(ncType);
        if (f == 0xFF) return null;
        const byte changed = 0x01;
        byte effect = s.Mode != NcAsmModeKind.Off ? (byte)1 : (byte)0;
        bool nc = s.Mode == NcAsmModeKind.NoiseCancelling;
        bool asm = s.Mode == NcAsmModeKind.Ambient;
        byte ncOn = nc ? (byte)1 : (byte)0, asmOn = asm ? (byte)1 : (byte)0;
        byte amb = s.VoiceFocus ? (byte)1 : (byte)0;
        byte lvl = (byte)Math.Clamp(s.AmbientLevel, 0, 255);
        byte ncValue = nc ? (s.NcValue == 0 ? (byte)0x02 : s.NcValue) : (byte)0x00;
        byte mode = s.Mode switch { NcAsmModeKind.Ambient => 1, NcAsmModeKind.NcSs => 2, _ => 0 };
        return f switch
        {
            0x00 => [f, changed, effect, ncOn, amb, asmOn],
            0x01 => [f, changed, effect, ncValue, amb, asmOn],
            0x02 => [f, changed, effect, ncOn, amb, lvl],
            0x03 => [f, changed, effect, ncValue, amb, lvl],
            0x04 or 0x05 => [f, changed, effect, Math.Min(mode, (byte)1), nc ? ncValue : s.NcValue, amb, lvl],
            0x06 => [f, changed, effect, Math.Min(mode, (byte)1), amb, lvl],
            0x07 => [f, changed, effect, mode, amb, lvl],
            0x08 => [f, changed, effect, Math.Min(mode, (byte)1), amb, lvl, s.NoiseAdaptive ? (byte)0x00 : (byte)0x01, s.NoiseAdaptiveSensitivity],
            _ => null,
        };
    }

    public static byte[] SetSenseAdaptive(byte type, bool on, IReadOnlyList<byte[]> items)
    {
        var b = new List<byte> { SenseSetParam, type, on ? On : Off, (byte)items.Count };
        foreach (var i in items) b.AddRange(i);
        return b.ToArray();
    }

    public static List<(byte Function, bool Accepted)>? ParseSenseAdaptiveNtfy(ReadOnlySpan<byte> p)
    {
        if (p.Length < 3) return null;
        if (p[1] == SenseAdaptive) return [(0xFF, p[2] == 0x00)];
        if (p[1] != SenseAdaptiveWithParam) return null;
        var list = new List<(byte, bool)>();
        int pos = 3;
        for (int i = 0; i < p[2]; i++)
        {
            if (pos + 1 >= p.Length) return null;
            bool ok = p[pos] == 0x00;
            byte f = p[pos + 1];
            int len = SenseItemBodyLength(f);
            if (len < 0 || pos + 2 + len > p.Length) return null;
            list.Add((f, ok));
            pos += 2 + len;
        }
        return list;
    }

    public static byte[] SetSenseOnOff(byte type, bool on) => [SenseSetParam, type, on ? On : Off];

    public static byte[] OptimizerControl(byte type, bool start) => [OptSetStatus, type, 0x00, start ? (byte)0x01 : (byte)0x00];
    public static byte[] SetSoundField(bool on) => [OptSetParam, OptSoundField, on ? On : Off];
    public static byte[] SetTvBooster(bool on, byte sync) => [OptSetParam, OptTvBooster, on ? On : Off, (byte)Math.Min(sync, (byte)5)];

    public static (bool? Personal, byte? Barometric)? ParseOptimizerResult(ReadOnlySpan<byte> p)
    {
        if (p.Length < 3) return null;
        return p[1] switch
        {
            OptNcPersonalBaro when p.Length >= 4 => (p[2] == 0x01, p[3]),
            OptNcPersonal => (p[2] == 0x01, null),
            OptNcBaro => (null, p[2]),
            _ => null,
        };
    }

    public static string SoundEffectLabel(byte v) => v switch
    {
        0x00 => "Off", 0x01 => "ULT", 0x02 => "ULT 1", 0x03 => "ULT 2", 0x04 => "Custom", 0x05 => "Flat", 0x06 => "Live",
        0xFF => "None", _ => $"Effect 0x{v:X2}",
    };

    public static string AudioDisableReason(byte v) => v switch
    {
        0x00 => "a call is in progress", 0x01 => "demo mode is on", 0x02 => "LE Audio is connected",
        0x03 => "music is playing over LE Audio", 0x04 => "an app is connected over Bluetooth LE",
        0x05 => "Google Assistant is in use", 0x06 => "Sony's voice assistant is in use", 0x07 => "Tencent Xiaowei is in use",
        0x08 => "Cinema upmix is on", 0x09 => "Game upmix is on", 0x0A => "Music upmix is on",
        0x0B => "the listening mode is not Standard", 0xFE => "another function is active", _ => $"reason 0x{v:X2}",
    };

    public static string EqDisableReason(byte v) => v switch
    {
        0x00 => "a call is in progress", 0x01 => "demo mode is on", 0x02 => "a listening mode is active",
        0xFE => "another function is active", _ => $"reason 0x{v:X2}",
    };

    public static string ReasonsText(bool enabled, IReadOnlyList<byte> reasons, Func<byte, string> label) =>
        enabled ? "Available" : reasons.Count == 0 ? "Unavailable" : "Unavailable because " + string.Join(", ", reasons.Select(label));

    public static string ListeningItemLabel(byte v) => v switch
    {
        0x00 => "Standard", 0x01 => "Background music (BGM)", 0x02 => "Cinema", 0x03 => "Game", 0x04 => "Music", _ => $"Item 0x{v:X2}",
    };

    public static string UpmixItemLabel(byte v) => v switch
    {
        0x00 => "Off", 0x01 => "Cinema", 0x02 => "Game", 0x03 => "Music", _ => $"Upmix 0x{v:X2}",
    };

    public static string PlayModeLabel(byte v) => v switch
    {
        0x00 => "Normal", 0x01 => "Play folder", 0x02 => "Repeat all", 0x03 => "Repeat folder", 0x04 => "Repeat track",
        0x05 => "Shuffle all", _ => $"Mode 0x{v:X2}",
    };

    public static string SarServiceLabel(byte v) => v switch { 0x00 => "Locatone", 0x01 => "Sound AR (SSCP)", _ => $"0x{v:X2}" };
    public static string AutoPlayServiceLabel(byte v) => v switch { 0x00 => "MS", 0x01 => "Spotify", 0x02 => "Endel", _ => $"0x{v:X2}" };

    public static string CalibrationStateLabel(byte v) => v switch
    {
        0x00 => "Measuring motion (accelerometer)...", 0x01 => "Accelerometer measurement failed",
        0x02 => "Accelerometer measurement succeeded", 0x03 => "Measuring direction (compass)...",
        0x04 => "Compass measurement failed", 0x05 => "Compass measurement succeeded", 0x06 => "Calibration finished",
        0x07 => "Calibration interrupted", 0x08 => "Failed: left and right are reversed",
        0x09 => "Failed: head swing angle too small", 0x0A => "Failed: hold the swing peak longer",
        0x0B => "Interrupted: left earbud disconnected", 0x0C => "Interrupted: right earbud disconnected",
        _ => $"State 0x{v:X2}",
    };

    public static string SenseFunctionLabel(byte v) => v switch
    {
        <= 0x08 => "Noise cancelling / ambient sound", 0x10 => "Equalizer preset", 0x20 => "Speak-to-Chat", _ => $"0x{v:X2}",
    };

    public static string HeartRateReason(byte v) => v switch
    {
        0x00 => "the sensor setting is off", 0x01 => "the battery is low", _ => $"reason 0x{v:X2}",
    };

    public static string HeartRateStatusLabel(byte v) => v switch
    {
        0x00 => "Running", 0x01 => "Stopped", 0x02 => "Stopped (low battery)", _ => $"0x{v:X2}",
    };

    public static string OptimizerStatusLabel(byte v) => v switch
    {
        0x00 => "Idle", 0x01 => "Measuring your personal characteristics...", 0x02 => "Measuring atmospheric pressure...",
        0x10 => "Optimizing...", 0x11 => "Optimization finished", _ => $"0x{v:X2}",
    };

    public static string BarometricLabel(byte v) => v switch
    {
        0x00 => "not measured", 0x07 => "0.7 atm", 0x08 => "0.8 atm", 0x09 => "0.9 atm", 0x0A => "1.0 atm", _ => $"0x{v:X2}",
    };

    public static string OptExclusiveLabel(byte v) => v switch
    {
        0x00 => "none", 0x01 => "custom sound effect", 0x02 => "sound field optimization", 0x03 => "Stamina mode",
        0x04 => "stereo pair", 0x05 => "TV Sound Booster", 0x06 => "Party Connect", 0x07 => "hands-free call",
        0x08 => "Party Chain (transmitter)", 0x09 => "Party Chain (receiver)", 0x0A => "Auracast (transmitter)",
        0x0B => "Auracast (receiver)", _ => $"0x{v:X2}",
    };
}
