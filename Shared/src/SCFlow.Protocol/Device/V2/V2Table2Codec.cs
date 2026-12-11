using System.Text;

namespace SCFlow.Protocol.Device.V2;

public static class V2Table2Codec
{
    public const byte PowerGetCap = 0x20, PowerRetCap = 0x21, PowerGetStatus = 0x22, PowerRetStatus = 0x23,
        PowerNtfyStatus = 0x25, PowerNtfyParam = 0x29;
    public const byte PeriGetCap = 0x30, PeriRetCap = 0x31, PeriGetStatus = 0x32, PeriRetStatus = 0x33,
        PeriSetStatus = 0x34, PeriNtfyStatus = 0x35, PeriGetParam = 0x36, PeriRetParam = 0x37, PeriNtfyParam = 0x39,
        PeriSetExt = 0x3C, PeriNtfyExt = 0x3D;
    public const byte VgGetCap = 0x40, VgRetCap = 0x41, VgGetParam = 0x46, VgRetParam = 0x47, VgSetParam = 0x48, VgNtfyParam = 0x49;
    public const byte SlGetCap = 0x50, SlRetCap = 0x51, SlGetStatus = 0x52, SlRetStatus = 0x53, SlSetStatus = 0x54,
        SlNtfyStatus = 0x55, SlGetParam = 0x56, SlRetParam = 0x57, SlSetParam = 0x58, SlNtfyParam = 0x59,
        SlGetExt = 0x5A, SlRetExt = 0x5B;
    public const byte LeaGetCap = 0x60, LeaRetCap = 0x61, LeaGetStatus = 0x62, LeaRetStatus = 0x63, LeaNtfyStatus = 0x65,
        LeaGetParam = 0x66, LeaRetParam = 0x67, LeaSetParam = 0x68, LeaNtfyParam = 0x69;
    public const byte PartyGetCap = 0x70, PartyRetCap = 0x71, PartyGetStatus = 0x72, PartyRetStatus = 0x73,
        PartySetStatus = 0x74, PartyNtfyStatus = 0x75, PartyGetParam = 0x76, PartyRetParam = 0x77,
        PartySetParam = 0x78, PartyNtfyParam = 0x79, PartySetExt = 0x7C;
    public const byte SysGetCap = 0xF0, SysRetCap = 0xF1, SysGetStatus = 0xF2, SysRetStatus = 0xF3, SysSetStatus = 0xF4,
        SysNtfyStatus = 0xF5, SysGetParam = 0xF6, SysRetParam = 0xF7, SysSetParam = 0xF8, SysNtfyParam = 0xF9,
        SysGetExt = 0xFA, SysRetExt = 0xFB, SysSetExt = 0xFC, SysNtfyExt = 0xFD;

    public const byte PowerUsbSubmersion = 0x02, PowerUsbOverheat = 0x03;
    public const byte PeriClassic = 0x00, PeriSourceSwitch = 0x01, PeriClassicCod = 0x02, PeriClassicCodReason = 0x04;

    public static bool IsPeriCodType(byte t) => t is PeriClassicCod or PeriClassicCodReason;

    public static bool IsPeriListType(byte t) => t is PeriClassic || IsPeriCodType(t);
    public const byte SlHbs1 = 0x00, SlTws1 = 0x01, SlHbs2 = 0x02, SlTws2 = 0x03, SlSafeVolume = 0x04, SlMaxVolume = 0x05;
    public const byte LeaConnectionState = 0x00, LeaSwitchCompatibility = 0x01, LeaConnectionMode = 0x02, LeaIrk = 0x03,
        LeaPas = 0x04, LeaLinkAutoSwitchUnavailable = 0xFE;
    public const byte PartyDj = 0x00, PartyIllumination = 0x01, PartyKaraoke = 0x02, PartyDjWithReason = 0x03,
        PartyKaraokeWithReason = 0x04, PartyLiveKaraoke = 0x05;
    public const byte SysWearingStatus = 0x00, SysRepeatTap = 0x01, SysQuickAccessEasy = 0x02, SysAutoVolumeOptimizer = 0x03,
        SysAutoVolumeLimit = 0x04, SysSvaLanguage = 0x05, SysSvaCommand = 0x06, SysWearingDeviceInfo = 0x07,
        SysWearingPosition = 0x08, SysLinkSpeaker = 0x09, SysLinkHeadsets = 0x0A, SysMicOnOff = 0x0B,
        SysFunctionChange = 0x0C, SysUsbBrowser = 0x0D, SysLightingMode = 0x0E, SysVaSpecificSetup = 0x0F,
        SysLightingColorType = 0x10, SysLightingCustomColor = 0x11;

    public const byte On = 0x00, Off = 0x01;
    public const byte Enable = 0x00, Disable = 0x01;

    public static byte OnOff(bool on) => on ? On : Off;

    public static bool IsValidAddress(string? s)
    {
        if (s == null || s.Length != 17) return false;
        for (int i = 0; i < 17; i++)
        {
            char c = s[i];
            if (i % 3 == 2) { if (c != ':') return false; }
            else if (!Uri.IsHexDigit(c)) return false;
        }
        return true;
    }

    public static string? ReadAddress(byte[] p, int offset)
    {
        if (offset < 0 || offset + 17 > p.Length) return null;
        string s = Encoding.ASCII.GetString(p, offset, 17);
        return IsValidAddress(s) ? s : null;
    }

    public static byte[]? AddressBytes(string address) =>
        IsValidAddress(address) ? Encoding.ASCII.GetBytes(address) : null;

    public sealed record PeriCapability(int MaxPaired, int MaxConnected, bool FileTransferInMultiConnection);

    public static PeriCapability? ParsePeriCapability(byte[] p)
    {
        if (p.Length < 5 || p[0] != PeriRetCap || !IsPeriListType(p[1])) return null;
        return new PeriCapability(p[2], p[3], p[4] == 0x00);
    }

    public static List<PeerDevice>? ParseDeviceList(byte[] p)
    {
        if (p.Length < 4 || p[0] is not (PeriRetParam or PeriNtfyParam) || !IsPeriListType(p[1])) return null;
        bool cod = IsPeriCodType(p[1]);
        int n = p[2], pos = 3;
        var raw = new List<(string Addr, byte Status, uint? Cod, string Name)>();
        for (int i = 0; i < n; i++)
        {
            string? addr = ReadAddress(p, pos);
            if (addr == null) return null;
            pos += 17;
            if (pos >= p.Length) return null;
            byte status = p[pos++];
            uint? classOfDevice = null;
            if (cod)
            {
                if (pos + 3 > p.Length) return null;
                classOfDevice = (uint)((p[pos] << 16) | (p[pos + 1] << 8) | p[pos + 2]);
                pos += 3;
            }
            if (pos >= p.Length) return null;
            int len = p[pos++];
            if (pos + len > p.Length) return null;
            string name = Encoding.UTF8.GetString(p, pos, len);
            pos += len;
            raw.Add((addr, status, classOfDevice, name));
        }
        byte playback = pos < p.Length ? p[pos] : (byte)0;
        return raw.Select(d => new PeerDevice(d.Addr, string.IsNullOrEmpty(d.Name) ? d.Addr : d.Name, d.Status != 0,
            d.Status != 0 && playback != 0 && d.Status == playback, d.Cod)).ToList();
    }

    public static byte[]? ManagePeer(byte type, PeerAction action, string address)
    {
        if (AddressBytes(address) is not { } a) return null;
        return [PeriSetExt, type, (byte)action, .. a];
    }

    public static byte[]? SourceSwitch(string address)
    {
        if (AddressBytes(address) is not { } a) return null;
        return [PeriSetExt, PeriSourceSwitch, .. a];
    }

    public sealed record PeriExtResult(byte Type, PeerAction? Action, byte Result, string Address)
    {
        public bool Success => Action == null ? Result == 0x00 : Result is 0x00 or 0x10 or 0x20 or 0x30;
    }

    public static PeriExtResult? ParsePeriExtNotify(byte[] p)
    {
        if (p.Length < 2 || p[0] != PeriNtfyExt) return null;
        if (IsPeriListType(p[1]))
        {
            if (p.Length < 21 || p[2] > 0x02 || ReadAddress(p, 4) is not { } a) return null;
            return new PeriExtResult(p[1], (PeerAction)p[2], p[3], a);
        }
        if (p[1] == PeriSourceSwitch)
        {
            if (p.Length < 20 || ReadAddress(p, 3) is not { } a) return null;
            return new PeriExtResult(p[1], null, p[2], a);
        }
        return null;
    }

    public sealed record PeriStatus(bool InquiryScan, bool Enabled, byte? DisableReason);

    public static PeriStatus? ParsePeriStatus(byte[] p)
    {
        if (p.Length < 4 || p[0] is not (PeriRetStatus or PeriNtfyStatus) || !IsPeriListType(p[1])) return null;
        byte? reason = p[1] == PeriClassicCodReason ? (p.Length >= 5 ? p[4] : null) : null;
        if (p[1] == PeriClassicCodReason && reason == null) return null;
        return new PeriStatus(p[2] == 0x01, p[3] == 0x00, reason);
    }

    public static byte[] SetPeriPairingMode(byte type, bool pairing) => [PeriSetStatus, type, pairing ? (byte)0x01 : (byte)0x00, 0x00];

    public static string PeriDisableReasonText(byte r) => r switch
    {
        0x00 => "Unavailable",
        0x01 => "Unavailable while Speaker Add is in use",
        0x02 => "Unavailable while Stereo Pair is in use",
        0x03 => "Unavailable while Party Connect is in use",
        0x04 => "Unavailable while Party Chain (sending) is in use",
        0x05 => "Unavailable while Party Chain (receiving) is in use",
        0x06 => "Unavailable while broadcasting with Auracast",
        0x07 => "Unavailable while receiving an Auracast broadcast",
        _ => $"Unavailable (reason 0x{r:X2})",
    };

    public static string PeriStatusText(PeriStatus s) =>
        !s.Enabled ? (s.DisableReason is { } r ? PeriDisableReasonText(r) : "Unavailable")
        : s.InquiryScan ? "Pairing mode: waiting for a new device" : "Available";

    public static string PeriResultText(byte r) => r switch
    {
        0x00 => "Disconnected", 0x01 => "Disconnection failed", 0x02 => "Disconnection in progress", 0x03 => "Disconnection busy",
        0x10 => "Connected", 0x11 => "Connection failed", 0x12 => "Connection in progress", 0x13 => "Connection busy",
        0x20 => "Unpaired", 0x21 => "Unpairing failed", 0x22 => "Unpairing in progress", 0x23 => "Unpairing busy",
        0x30 => "Paired", 0x31 => "Pairing failed", 0x32 => "Pairing in progress", 0x33 => "Pairing busy",
        _ => $"Result 0x{r:X2}",
    };

    public static string SourceSwitchResultText(byte r) => r switch
    {
        0x00 => "Switched", 0x01 => "Switch failed", 0x02 => "Cannot switch during a call",
        0x03 => "Device is not connected for audio (A2DP)", 0x04 => "Voice assistant has priority",
        _ => $"Result 0x{r:X2}",
    };

    public static string UsbSubmersionText(byte b) => b switch
    {
        0x00 => "Water detected in the USB port", 0x01 => "USB port is dry", _ => $"Unknown (0x{b:X2})",
    };

    public static string UsbOverheatText(byte b) => b switch
    {
        0x00 => "USB connector is overheating", 0x01 => "Normal temperature", _ => $"Unknown (0x{b:X2})",
    };

    public static string MonitoringCapabilityText(byte b) => b switch
    {
        0x00 => "Monitored while not charging", 0x01 => "Monitored while in the case", _ => $"0x{b:X2}",
    };

    public static string LanguageName(byte b) => b switch
    {
        0x00 => "Undefined", 0x01 => "English", 0x02 => "French", 0x03 => "German", 0x04 => "Spanish", 0x05 => "Italian",
        0x06 => "Portuguese", 0x07 => "Dutch", 0x08 => "Swedish", 0x09 => "Finnish", 0x0A => "Russian", 0x0B => "Japanese",
        0x0C => "Simplified Chinese", 0x0D => "Brazilian Portuguese", 0x0E => "Traditional Chinese", 0x0F => "Korean",
        0x10 => "Turkish", 0xF0 => "Chinese",
        _ => $"Language 0x{b:X2}",
    };

    public static (bool SupportsSwitch, byte[] Languages)? ParseVgLanguageCapability(byte[] p)
    {
        if (p.Length < 2 || p[0] != VgRetCap) return null;
        int sw, n;
        if (p[1] == 0x02) { sw = 2; n = 3; }
        else if (p[1] == 0x01) { sw = 6; n = 7; }
        else return null;
        if (p.Length <= n) return null;
        int count = p[n];
        if (p.Length < n + 1 + count) return null;
        return (p[sw] == 0x01, p.AsSpan(n + 1, count).ToArray());
    }

    public static (bool On, byte? Language)? ParseVgParam(byte[] p)
    {
        if (p.Length < 3 || p[0] is not (VgRetParam or VgNtfyParam) || p[1] is not (0x01 or 0x02)) return null;
        return (p[2] == On, p.Length >= 4 ? p[3] : null);
    }

    public static byte[] SetVgLanguage(bool on, byte language) => [VgSetParam, 0x02, OnOff(on), language];

    public sealed record SoundPressureEntry(byte Target, uint Timestamp, ushort RtcResetCounter, byte AccumulatedViewTime,
        uint AccumulatedSoundPressure, byte? AmbientTime);

    public sealed record SafeListeningStatus(byte Type, byte StatusLeftOrSingle, byte? StatusRight, IReadOnlyList<SoundPressureEntry> Entries);

    public static string LogStatusText(byte b) => b switch
    {
        0x00 => "Disconnected", 0x01 => "Sending", 0x02 => "Completed", 0x03 => "Not sending", 0x04 => "Error",
        _ => $"0x{b:X2}",
    };

    private static SoundPressureEntry? ReadEntry(byte[] p, int pos, bool withAmbient)
    {
        int len = withAmbient ? 13 : 12;
        if (pos < 0 || pos + len > p.Length || p[pos] > 0x02) return null;
        uint ts = (uint)((p[pos + 1] << 24) | (p[pos + 2] << 16) | (p[pos + 3] << 8) | p[pos + 4]);
        ushort rtc = (ushort)((p[pos + 5] << 8) | p[pos + 6]);
        byte view = p[pos + 7];
        uint sp = (uint)((p[pos + 8] << 24) | (p[pos + 9] << 16) | (p[pos + 10] << 8) | p[pos + 11]);
        return new SoundPressureEntry(p[pos], ts, rtc, view, sp, withAmbient ? p[pos + 12] : null);
    }

    public static SafeListeningStatus? ParseSafeListeningStatus(byte[] p)
    {
        if (p.Length < 3 || p[0] is not (SlRetStatus or SlNtfyStatus) || p[1] > SlTws2) return null;
        byte type = p[1];
        bool tws = type is SlTws1 or SlTws2, amb = type is SlHbs2 or SlTws2;
        int size = amb ? 13 : 12;
        int head = tws ? 4 : 3;
        if (p.Length < head) return null;
        byte? right = tws ? p[3] : null;
        var list = new List<SoundPressureEntry>();
        if (p[0] == SlRetStatus)
        {
            int count = tws ? 2 : 1;
            if (p.Length != head + count * size) return null;
            for (int i = 0; i < count; i++)
                if (ReadEntry(p, head + i * size, amb) is { } e) list.Add(e); else return null;
        }
        else
        {
            if (p.Length < head + 1) return null;
            int n = p[head];
            if (p.Length != head + 1 + n * size) return null;
            for (int i = 0; i < n; i++)
                if (ReadEntry(p, head + 1 + i * size, amb) is { } e) list.Add(e); else return null;
        }
        return new SafeListeningStatus(type, p[2], right, list);
    }

    public static (int? Db, byte Cause)? ParseCurrentLevel(byte[] p)
    {
        if (p.Length < 4 || p[0] != SlRetExt || p[1] > SlTws2) return null;
        return (p[2] == 0xFF ? null : p[2], p[3]);
    }

    public static string CurrentLevelText(int? db, byte cause) => cause switch
    {
        0x00 => "Not playing",
        0x01 => "In a call",
        0x02 => "Headphones not worn",
        _ => db is { } v ? $"{v} dB" : "Unavailable",
    };

    public static byte[] SetSafeVolumeControl(bool limitingActive, bool enabled) =>
        [SlSetParam, SlSafeVolume, OnOff(limitingActive), OnOff(enabled)];

    public static (bool LimitingActive, bool Enabled)? ParseSafeVolumeNotify(byte[] p)
    {
        if (p.Length < 4 || p[0] != SlNtfyParam || p[1] != SlSafeVolume) return null;
        return (p[2] == On, p[3] == On);
    }

    public static byte[] SetWhoStandardLevel(byte level) => [SlSetStatus, SlSafeVolume, level];

    public static (byte Pattern, byte Value)? ParseMaxVolumeCapability(byte[] p) =>
        p.Length >= 4 && p[0] == SlRetCap && p[1] == SlMaxVolume && p[2] <= 0x01 ? (p[2], p[3]) : null;

    public static byte[] SetMaxVolumeLimitOnOff(bool on) => [SlSetStatus, SlMaxVolume, OnOff(on)];
    public static byte[] SetMaxVolumeLevel(int level) => [SlSetParam, SlMaxVolume, (byte)Math.Clamp(level, 0, 4)];

    public static string LeaModeName(byte b) => b switch
    {
        0x00 => "High reliability", 0x01 => "Low latency", 0x02 => "Low latency (EQ restricted)", _ => $"Mode 0x{b:X2}",
    };

    public static string LeaResultText(byte b) => b switch
    {
        0x00 => "Connected", 0x01 => "Left earbud connection error", 0x02 => "Right earbud connection error", _ => $"0x{b:X2}",
    };

    public static string UnavailableReasonText(byte b) => b switch
    {
        0x00 => "Unavailable while LE Audio has priority", 0x01 => "Unavailable",
        0x02 => "Unavailable while the LE Audio switch is on", _ => $"0x{b:X2}",
    };

    public static byte[]? ParseLeaModes(byte[] p)
    {
        if (p.Length < 3 || p[0] != LeaRetCap || p[1] != LeaConnectionMode || p.Length < 3 + p[2]) return null;
        return p.AsSpan(3, p[2]).ToArray();
    }

    public static string DjEffectName(byte b) => b switch
    {
        0x00 => "Off", 0x01 => "Isolator", 0x02 => "Flanger", 0x03 => "Sampler: drums", 0x04 => "Sampler: audience",
        0x05 => "Sampler: phaser", 0x06 => "Sampler: rhyzm", 0x07 => "Sampler: scratch", 0x08 => "Sampler: voice",
        0x09 => "Sampler: reggae horn", 0x0A => "Sampler: robot", 0x0B => "Custom EQ", 0x0C => "Sampler: drum roll",
        0x0D => "Sampler: explosion", 0x0E => "Sampler: clap", 0x0F => "Sampler: drums (7 sounds)",
        _ => $"Effect 0x{b:X2}",
    };

    public static string IlluminationName(byte b) => b switch
    {
        0x00 => "Reset", 0x01 => "Party flash", 0x02 => "Custom colour", _ => $"Item 0x{b:X2}",
    };

    public static string SamplerName(byte b) => b switch
    {
        0x00 => "Hand clap", 0x01 => "Voice: \"Let's go\"", 0x02 => "Reggae horn", 0x03 => "Voice: \"Come on\"",
        _ => $"Sampler 0x{b:X2}",
    };

    public static string VocalName(byte b) => b switch
    {
        0x00 => "Vocal fader off", 0x01 => "Guide vocal", 0x02 => "Vocal fader on", _ => $"0x{b:X2}",
    };

    public static string VoiceChangerName(byte b) => b switch
    {
        0x00 => "Off", 0x01 => "Double tracking", 0x02 => "Munchkin", 0x03 => "Mouse", 0x04 => "Radio", _ => $"0x{b:X2}",
    };

    public static string StatusDisableReasonText(byte b) => b switch
    {
        0x00 => "TV Sound Booster is on", 0x01 => "Demo mode", 0x02 => "Speaking", _ => $"0x{b:X2}",
    };

    public static byte[]? ParseDjCapability(byte[] p)
    {
        if (p.Length < 4 || p[0] != PartyRetCap || p[1] is not (PartyDj or PartyDjWithReason)) return null;
        int n = p[2];
        if (n == 0 || p.Length != n + 5) return null;
        return p.AsSpan(3, n).ToArray();
    }

    public static (byte Effect, byte[] Params)? ParseDjParam(byte[] p)
    {
        if (p.Length < 5 || p[0] is not (PartyRetParam or PartyNtfyParam) || p[1] is not (PartyDj or PartyDjWithReason)) return null;
        if (p.Length != p[3] + 4) return null;
        return (p[2], p.AsSpan(4, p[3]).ToArray());
    }

    public static byte[] SetDjParam(byte type, byte effect, IReadOnlyList<byte> parameters) =>
        [PartySetParam, type, effect, (byte)parameters.Count, .. parameters];

    public static byte[]? ParseIlluminationCapability(byte[] p)
    {
        if (p.Length < 6 || p[0] != PartyRetCap || p[1] != PartyIllumination) return null;
        int n = p[2];
        if (n == 0 || p.Length != n * 3 + 3) return null;
        var items = new byte[n];
        for (int i = 0; i < n; i++) items[i] = p[3 + i * 3];
        return items;
    }

    public static byte[] SetIllumination(byte item) => [PartySetParam, PartyIllumination, item];

    public static (byte[] Items, byte[] Samplers)? ParseKaraokeCapability(byte[] p)
    {
        if (p.Length < 4 || p[0] != PartyRetCap || p[1] is not (PartyKaraoke or PartyKaraokeWithReason)) return null;
        int n = p[2];
        if (n == 0 || p.Length <= n + 3) return null;
        int m = p[n + 3];
        if (p.Length != n + 4 + m) return null;
        return (p.AsSpan(3, n).ToArray(), p.AsSpan(n + 4, m).ToArray());
    }

    public static byte[] KaraokeValueItems(byte[] capabilityItems) =>
        capabilityItems.Where(i => i is not (0x04 or 0x05)).ToArray();

    public static (byte[] Values, int? Score)? ParseKaraokeParam(byte[] p)
    {
        if (p.Length < 4 || p[0] is not (PartyRetParam or PartyNtfyParam) || p[1] is not (PartyKaraoke or PartyKaraokeWithReason)) return null;
        int n = p[2];
        if (p.Length != n + 4) return null;
        byte score = p[n + 3];
        return (p.AsSpan(3, n).ToArray(), score == 0xFF ? null : score);
    }

    public static byte[] SetKaraokeParam(byte type, IReadOnlyList<byte> values) =>
        [PartySetParam, type, (byte)values.Count, .. values];

    public const byte KaraokeEcho = 0x00, KaraokeKey = 0x01, KaraokeVocal = 0x02, KaraokeVoiceChanger = 0x03,
        KaraokeBass = 0x06, KaraokeHigh = 0x07;

    public static bool IsKaraokeSlider(byte item) => item is KaraokeEcho or KaraokeKey or KaraokeBass or KaraokeHigh;

    public static (int Min, int Max) KaraokeSliderRange(byte item) => item switch
    {
        KaraokeEcho => (0, 3),
        KaraokeKey => (-6, 6),
        KaraokeBass or KaraokeHigh => (-5, 5),
        _ => (0, 0),
    };

    public static int? KaraokeSliderFromRaw(byte item, byte raw)
    {
        int v = item switch
        {
            KaraokeKey => (sbyte)raw,
            KaraokeBass or KaraokeHigh => raw - 5,
            _ => raw,
        };
        var (min, max) = KaraokeSliderRange(item);
        return IsKaraokeSlider(item) && v >= min && v <= max ? v : null;
    }

    public static byte KaraokeSliderToRaw(byte item, int value)
    {
        var (min, max) = KaraokeSliderRange(item);
        int v = Math.Clamp(value, min, max);
        return item switch
        {
            KaraokeKey => unchecked((byte)(sbyte)v),
            KaraokeBass or KaraokeHigh => (byte)(v + 5),
            _ => (byte)v,
        };
    }

    public static string KaraokeSliderLabel(byte item, int value) => item switch
    {
        KaraokeEcho => value == 0 ? "0 (minimum)" : $"{value} of 3",
        KaraokeKey => value == 0 ? "Original key" : $"{value:+0;-0} key steps",
        _ => value == 0 ? "0 (flat)" : $"{value:+0;-0}",
    };

    public static byte[] SetScoring(byte type, bool start) => [PartySetStatus, type, start ? (byte)0x01 : (byte)0x00];

    public static byte[] PlaySampler(byte type, byte sampler) => [PartySetExt, type, sampler];

    public sealed record KaraokeStatus(byte? Enabled, byte? SamplersStatus, byte Mic, byte Scoring, byte[] DisableReasons);

    public static KaraokeStatus? ParseKaraokeStatus(byte[] p)
    {
        if (p.Length < 5 || p[0] is not (PartyRetStatus or PartyNtfyStatus)) return null;
        if (p[1] == PartyKaraoke) return p.Length == 5 ? new KaraokeStatus(p[2], null, p[3], p[4], []) : null;
        if (p[1] == PartyKaraokeWithReason)
        {
            if (p.Length < 6 || p.Length != p[5] + 6) return null;
            return new KaraokeStatus(null, p[2], p[3], p[4], p.AsSpan(6, p[5]).ToArray());
        }
        return null;
    }

    public static string WearingStatusText(byte b) => b switch
    {
        0x00 => "Worn correctly", 0x01 => "Not worn correctly", 0x02 => "Left side not worn", 0x03 => "Right side not worn",
        0x04 => "Neither side worn", _ => $"0x{b:X2}",
    };

    public static string PlaybackFunctionName(byte b) => b switch
    {
        0x00 => "Audio in", 0x01 => "USB", 0x02 => "Bluetooth audio", 0x03 => "Optical", 0x04 => "RCA", 0x05 => "XLR",
        0x06 => "USB-C", _ => $"Function 0x{b:X2}",
    };

    public static string LightingModeName(byte b) => b switch
    {
        0x00 => "Light off", 0x01 => "Delightful", 0x02 => "Rave", 0x03 => "Chill", 0x04 => "Strobe", 0x05 => "Gradation",
        0x07 => "Party: all flashing", 0x08 => "Party: random", 0x09 => "Party: circle", 0x0A => "Beat", 0x0B => "Wave",
        0x0C => "Mellow", 0x0D => "Hot", 0x0E => "Cool", 0x0F => "Cute", 0x10 => "Fresh", 0x11 => "Calm daylight",
        _ => $"Mode 0x{b:X2}",
    };

    public static string LightingColorTypeName(byte b) => b switch
    {
        0x00 => "Multi-colour", 0x01 => "White", 0x02 => "Custom colour", _ => $"Type 0x{b:X2}",
    };

    public static string WearingPositionCodeText(byte b) => b switch
    {
        0x00 => "none", 0x01 => "unknown", 0x02 => "front/back", 0x03 => "up/down", 0x04 => "left/right", 0x05 => "tilted",
        _ => $"0x{b:X2}",
    };

    public static byte[]? ParseSystemList(byte[] p, byte type)
    {
        if (p.Length < 3 || p[0] != SysRetCap || p[1] != type) return null;
        int n = p[2];
        if (p.Length < 3 + n) return null;
        if (type == SysLightingMode) { if (p.Length < 4 + n || p.Length != 4 + n + p[3 + n]) return null; }
        else if (p.Length != 3 + n) return null;
        return p.AsSpan(3, n).ToArray();
    }

    public static byte[]? ParseSvaLanguages(byte[] p)
    {
        if (p.Length < 7 || p[0] != SysRetCap || p[1] != SysSvaLanguage || p.Length != 7 + p[6]) return null;
        return p.AsSpan(7, p[6]).ToArray();
    }

    public static (bool MicControl, bool MicOffSound)? ParseMicOnOff(byte[] p)
    {
        if (p.Length != 4 || p[0] is not (SysRetParam or SysNtfyParam) || p[1] != SysMicOnOff) return null;
        return (p[2] == On, p[3] == On);
    }

    public static byte[] SetMicOnOff(bool micControl, bool micOffSound) =>
        [SysSetParam, SysMicOnOff, OnOff(micControl), OnOff(micOffSound)];

    public static (bool On, bool LimitedBySafeVolume)? ParseAutoVolumeLimit(byte[] p)
    {
        if (p.Length < 4 || p[0] is not (SysRetParam or SysNtfyParam) || p[1] != SysAutoVolumeLimit || p.Length != 4 + p[3]) return null;
        return (p[2] == On, p.AsSpan(4).Contains((byte)0x00));
    }

    public static (bool On, ushort Value, string Address)? ParseLinkHeadsets(byte[] p)
    {
        if (p.Length != 22 || p[0] is not (SysRetParam or SysNtfyParam) || p[1] != SysLinkHeadsets) return null;
        string addr = Encoding.UTF8.GetString(p, 5, 17);
        return (p[2] == On, (ushort)((p[3] << 8) | p[4]), addr);
    }

    public static byte[] SetLinkHeadsets(bool on, ushort value) =>
        [SysSetParam, SysLinkHeadsets, OnOff(on), (byte)(value >> 8), (byte)value];

    public static List<string>? ParseLinkSpeakerList(byte[] p)
    {
        if (p.Length < 3 || p[0] is not (SysRetParam or SysNtfyParam) || p[1] != SysLinkSpeaker) return null;
        int n = p[2];
        if (n > 8 || p.Length != 3 + 17 * n) return null;
        var list = new List<string>();
        for (int i = 0; i < n; i++) list.Add(Encoding.UTF8.GetString(p, 3 + 17 * i, 17));
        return list;
    }

    public static (byte R, byte G, byte B)? ParseCustomColor(byte[] p) =>
        p.Length == 5 && (p[0] is SysRetParam or SysNtfyParam) && p[1] == SysLightingCustomColor ? (p[2], p[3], p[4]) : null;

    public static byte[] SetCustomColor(byte r, byte g, byte b, bool on = true) =>
        [SysSetParam, SysLightingCustomColor, OnOff(on), r, g, b];

    public sealed record WearingPositionResult(bool Success, IReadOnlyList<(byte Code, bool Ok)> First,
        IReadOnlyList<(byte Code, bool Ok)> Second);

    public static WearingPositionResult? ParseWearingPosition(byte[] p)
    {
        if (p.Length < 4 || p[0] != SysNtfyParam || p[1] != SysWearingPosition) return null;
        int n = p[3];
        if (p.Length != 4 + 4 * n + 12) return null;
        var a = new List<(byte, bool)>();
        var b = new List<(byte, bool)>();
        for (int i = 0; i < n; i++) a.Add((p[4 + 2 * i], p[5 + 2 * i] == 0x00));
        for (int i = 0; i < n; i++) b.Add((p[4 + 2 * n + 2 * i], p[5 + 2 * n + 2 * i] == 0x00));
        return new WearingPositionResult(p[2] == 0x00, a, b);
    }

    public static string FormatWearingPosition(WearingPositionResult r)
    {
        static string Side(IReadOnlyList<(byte Code, bool Ok)> l) =>
            l.Count == 0 ? "-" : string.Join(", ", l.Select(x => $"{WearingPositionCodeText(x.Code)} {(x.Ok ? "OK" : "needs adjusting")}"));
        string head = r.Success ? "Check completed" : "Check did not complete";
        return r.First.Count == 0 ? head : $"{head}. Left: {Side(r.First)}. Right: {Side(r.Second)}";
    }

    public static byte[] QuickAccessEasySetting(bool gattOn, IReadOnlyList<byte> presets, IReadOnlyList<byte> functions) =>
        [SysSetParam, SysQuickAccessEasy, OnOff(gattOn), (byte)presets.Count, .. presets, (byte)functions.Count, .. functions];

    public static byte? ParseQuickAccessEasyResult(byte[] p) =>
        p.Length == 3 && p[0] == SysNtfyParam && p[1] == SysQuickAccessEasy ? p[2] : null;

    public static string QuickAccessEasyResultText(byte b) => b switch
    {
        0x00 => "Done", 0x01 => "Cancelled on the headset", _ => $"Result 0x{b:X2}",
    };

    public static bool IsQuickAccessPreset(byte preset) => preset is 0x35 or 0x36 or 0x42 or 0x43 or 0x46;

    public static byte? PickQuickAccessPreset(IEnumerable<byte> available, byte current)
    {
        var set = available.ToHashSet();
        if (IsQuickAccessPreset(current) && set.Contains(current)) return current;
        foreach (byte b in new byte[] { 0x35, 0x46, 0x36, 0x43, 0x42 })
            if (set.Contains(b)) return b;
        return null;
    }

    public static int PickQuickAccessSlot(IReadOnlyList<byte> current, byte function)
    {
        int i = IndexOf(current, function);
        if (i >= 0) return i;
        i = IndexOf(current, 0x00);
        return i >= 0 ? i : 0;

        static int IndexOf(IReadOnlyList<byte> l, byte b) { for (int k = 0; k < l.Count; k++) if (l[k] == b) return k; return -1; }
    }

    public const byte UsbCmdBrowseDirectories = 0x00, UsbCmdBrowseFiles = 0x01, UsbCmdPlayItem = 0x02;
    public const byte UsbInfoSize = 0x00, UsbInfoDirectory = 0x01, UsbInfoFile = 0x02, UsbInfoDirectoryStatus = 0x03,
        UsbInfoCurrentDirectoryStatus = 0x04;
    public const byte UsbLayerPlaying = 0x00, UsbLayerSelected = 0x01, UsbLayerNotSelected = 0x02;

    private static byte Hi(int v) => (byte)((v >> 8) & 0xFF);
    private static byte Lo(int v) => (byte)(v & 0xFF);
    private static int U16(byte[] p, int i) => (p[i] << 8) | p[i + 1];

    public static byte[] UsbBrowseDirectories() => [SysSetParam, SysUsbBrowser, UsbCmdBrowseDirectories];

    public static byte[] UsbBrowseFiles(int folder) => [SysSetParam, SysUsbBrowser, UsbCmdBrowseFiles, Hi(folder), Lo(folder)];

    public static byte[] UsbPlayItem(int file) => [SysSetParam, SysUsbBrowser, UsbCmdPlayItem, Hi(file), Lo(file)];

    public static byte[] UsbGetInfo(byte info) => [SysGetExt, SysUsbBrowser, info];

    public static byte[] UsbRequestItems(int start) => [SysSetExt, SysUsbBrowser, Hi(start), Lo(start)];

    public static int? ParseUsbItemsPerRequest(byte[] p) =>
        p.Length >= 4 && p[0] == SysRetCap && p[1] == SysUsbBrowser ? U16(p, 2) : null;

    public sealed record UsbCommandResult(byte Command, bool Accepted, int? Index);

    public static UsbCommandResult? ParseUsbCommandResult(byte[] p)
    {
        if (p.Length < 4 || p[0] != SysNtfyParam || p[1] != SysUsbBrowser || p[3] > 0x01) return null;
        return p[2] switch
        {
            UsbCmdBrowseDirectories when p.Length == 4 => new UsbCommandResult(p[2], p[3] == 0x00, null),
            UsbCmdBrowseFiles or UsbCmdPlayItem when p.Length == 6 => new UsbCommandResult(p[2], p[3] == 0x00, U16(p, 4)),
            _ => null,
        };
    }

    public static int? ParseUsbSize(byte[] p) =>
        p.Length == 5 && p[0] == SysRetExt && p[1] == SysUsbBrowser && p[2] == UsbInfoSize ? U16(p, 3) : null;

    public sealed record UsbLayerState(byte Info, byte Layer, int Folder, int? File);

    public static UsbLayerState? ParseUsbLayerState(byte[] p)
    {
        if (p.Length < 6 || p[0] is not (SysRetExt or SysNtfyExt) || p[1] != SysUsbBrowser || p[3] > UsbLayerNotSelected) return null;
        if (p[2] == UsbInfoDirectoryStatus && p.Length == 6) return new UsbLayerState(p[2], p[3], U16(p, 4), null);
        if (p[2] == UsbInfoCurrentDirectoryStatus && p.Length == 8) return new UsbLayerState(p[2], p[3], U16(p, 4), U16(p, 6));
        return null;
    }

    public sealed record UsbItemList(bool IsFiles, bool Accepted, IReadOnlyList<UsbItem> Items);

    public static UsbItemList? ParseUsbItemList(byte[] p)
    {
        if (p.Length < 5 || p[0] != SysNtfyExt || p[1] != SysUsbBrowser || p[2] is not (UsbInfoDirectory or UsbInfoFile) || p[3] > 0x01)
            return null;
        bool files = p[2] == UsbInfoFile;
        int n = p[4], pos = 5;
        var items = new List<UsbItem>(n);
        for (int i = 0; i < n; i++)
        {
            int head = files ? 4 : 2;
            if (pos + head + 1 > p.Length) return null;
            int folder = U16(p, pos);
            int index = files ? U16(p, pos + 2) : folder;
            int len = p[pos + head];
            pos += head + 1;
            if (pos + len > p.Length) return null;
            string name = Encoding.UTF8.GetString(p, pos, len);
            pos += len;
            items.Add(new UsbItem(index, folder, name, !files));
        }
        return new UsbItemList(files, p[3] == 0x00, items);
    }

    public static string UsbLayerText(byte layer) => layer switch
    {
        UsbLayerPlaying => "Playing", UsbLayerSelected => "Selected", UsbLayerNotSelected => "Nothing selected",
        _ => $"0x{layer:X2}",
    };

    public static string UsbCommandName(byte cmd) => cmd switch
    {
        UsbCmdBrowseDirectories => "list folders", UsbCmdBrowseFiles => "open folder", UsbCmdPlayItem => "play file",
        _ => $"command 0x{cmd:X2}",
    };

    public sealed class UsbListCollector
    {
        private readonly SortedDictionary<int, UsbItem> _items = new();

        public UsbListCollector(bool files, int folder, int size, int batch)
        {
            IsFiles = files;
            Folder = folder;
            Size = Math.Max(0, size);
            Batch = Math.Max(1, batch);
        }

        public bool IsFiles { get; }
        public int Folder { get; }
        public int Size { get; }
        public int Batch { get; }
        public bool Failed { get; private set; }
        public int Received => _items.Count;
        public bool IsComplete => !Failed && _items.Count == Size;
        public (int First, int Last)? Pending { get; private set; }

        public IReadOnlyList<UsbItem> Items => _items.Values.Where(i => i.Name.Length > 0).ToList();

        public int? NextRequest()
        {
            if (Failed || IsComplete) { Pending = null; return null; }
            for (int i = 0; i < Size; i++)
                if (!_items.ContainsKey(i))
                {
                    Pending = (i, Math.Min(i + Batch - 1, Size - 1));
                    return i;
                }
            Pending = null;
            return null;
        }

        public bool Accept(UsbItemList chunk)
        {
            if (chunk.IsFiles != IsFiles || Failed) return false;
            if (!chunk.Accepted) { Failed = true; return true; }
            foreach (var item in chunk.Items)
            {
                if (IsFiles && item.Folder != Folder) continue;
                if (item.Index < 0) continue;
                _items.TryAdd(item.Index, item);
            }
            if (_items.Count > Size) { Failed = true; return true; }
            if (IsComplete) return true;
            if (Pending is { } r)
            {
                for (int i = r.First; i <= r.Last; i++)
                    if (!_items.ContainsKey(i)) return false;
                return true;
            }
            return false;
        }
    }
}
