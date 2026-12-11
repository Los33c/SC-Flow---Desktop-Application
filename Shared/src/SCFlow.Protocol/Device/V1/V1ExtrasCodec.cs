using System.Text;

namespace SCFlow.Protocol.Device.V1;

public static class V1ExtrasCodec
{
    public const byte StatusEnable = 0x00, StatusDisable = 0x01;

    public static (byte Type, byte Status)? ParseUpscalingIndicator(ReadOnlySpan<byte> p) =>
        p.Length >= 4 && p[0] is 0x15 or 0x17 ? (p[2], p[3]) : null;

    public static string UpscalingName(byte type) => type switch
    {
        0x00 => "DSEE HX", 0x01 => "DSEE", 0x02 => "DSEE Extreme", _ => "DSEE",
    };

    public static string UpscalingIndicatorText(byte type, byte status) => UpscalingName(type) + ": " + status switch
    {
        0x00 => "Off",
        0x01 => "Active",
        0x02 => "Not active (not available for the current audio)",
        _ => $"Unknown (0x{status:X2})",
    };

    public static string CodecText(string codec) => string.IsNullOrEmpty(codec) ? "Not streaming" : codec;

    public static (bool Left, bool Right)? ParseLeftRightConnection(ReadOnlySpan<byte> p) =>
        p.Length >= 4 && p[0] is 0x25 or 0x27 && p[1] == 0x01 ? (p[2] == 0x01, p[3] == 0x01) : null;

    public static string LeftRightConnectionText(bool left, bool right) =>
        $"Left: {(left ? "connected" : "not connected")}, Right: {(right ? "connected" : "not connected")}";

    public static (byte Type, string Value)? ParseBluetoothDeviceInfo(ReadOnlySpan<byte> p)
    {
        if (p.Length < 2 || p[0] != 0x1D) return null;
        string value = "";
        if (p.Length >= 3)
        {
            int len = Math.Min((int)p[2], 128);
            len = Math.Min(len, p.Length - 3);
            if (len > 0) value = DecodeUtf8(p.Slice(3, len));
        }
        if (p[1] == 0x00 && !IsBdAddress(value)) value = "";
        return (p[1], value);
    }

    public static bool IsBdAddress(string s)
    {
        if (s.Length != 17) return false;
        for (int i = 0; i < 17; i++)
        {
            char c = s[i];
            if (i % 3 == 2) { if (c != ':') return false; }
            else if (!Uri.IsHexDigit(c)) return false;
        }
        return true;
    }

    public const byte VptType = 0x01, SoundPositionType = 0x02;

    public static byte[] GetVptCapability(byte type) => [0x40, type, 0x01 ];

    public static List<Choice>? ParseVptCapability(ReadOnlySpan<byte> p)
    {
        if (p.Length < 3 || p[0] != 0x41 || p[1] != VptType) return null;
        var list = new List<Choice>();
        int n = p[2], pos = 3;
        for (int i = 0; i < n && pos < p.Length; i++)
        {
            byte id = p[pos++];
            string name = "";
            if (pos < p.Length)
            {
                int len = p[pos++];
                if (len > 128) len = 0;
                if (pos + len > p.Length) len = p.Length - pos;
                if (len > 0) name = DecodeUtf8(p.Slice(pos, len));
                pos += len;
            }
            if (list.Exists(c => c.Value == id)) continue;
            list.Add(new Choice(id, string.IsNullOrWhiteSpace(name) ? VptPresetName(id) : name));
        }
        return list;
    }

    public static string VptPresetName(byte id) => id switch
    {
        0x00 => "Off", 0x01 => "Outdoor stage", 0x02 => "Arena", 0x03 => "Concert hall", 0x04 => "Club",
        _ => $"Preset {id}",
    };

    public static IReadOnlyList<Choice> SoundPositionChoices { get; } =
    [
        new(0x00, "Off"), new(0x01, "Front left"), new(0x02, "Front right"), new(0x03, "Front"),
        new(0x11, "Rear left"), new(0x12, "Rear right"),
    ];

    public static (byte Type, bool Enabled)? ParseVptStatus(ReadOnlySpan<byte> p) =>
        p.Length >= 3 && p[0] is 0x43 or 0x45 ? (p[1], p[2] != StatusDisable) : null;

    public static (byte Type, byte Preset)? ParseVptParam(ReadOnlySpan<byte> p) =>
        p.Length >= 3 && p[0] is 0x47 or 0x49 && p[1] is VptType or SoundPositionType ? (p[1], p[2]) : null;

    public static byte[] SetVptParam(byte type, byte preset) => [0x48, type, preset];

    public static byte[] SenseStart() => [0x74, 0x01, StatusEnable, 0x01];

    public static byte[] OptimizerControl(bool start) => [0x84, 0x01, StatusEnable, start ? (byte)0x01 : (byte)0x00];

    public sealed record OptimizerCapability(int OptimizationTime, bool HasPersonal, int PersonalTime, bool HasBarometric, int BarometricTime);

    public static OptimizerCapability? ParseOptimizerCapability(ReadOnlySpan<byte> p) =>
        p.Length >= 7 && p[0] == 0x81 && p[1] == 0x01
            ? new OptimizerCapability(p[2], p[3] == 0x01, p[4], p[5] == 0x01, p[6])
            : null;

    public static (bool Enabled, byte Status)? ParseOptimizerStatus(ReadOnlySpan<byte> p) =>
        p.Length >= 4 && p[0] is 0x83 or 0x85 && p[1] == 0x01 ? (p[2] == StatusEnable, p[3]) : null;

    public static string OptimizerStatusText(byte status) => status switch
    {
        0x00 => "Idle",
        0x01 => "Measuring your wearing condition...",
        0x02 => "Measuring air pressure...",
        0x10 => "Optimizing...",
        0x11 => "Optimization finished",
        _ => $"Unknown (0x{status:X2})",
    };

    public static bool OptimizerRunning(byte status) => status is 0x01 or 0x02 or 0x10;

    public static (bool HasPersonal, byte Personal, bool HasBarometric, byte Barometric)? ParseOptimizerResult(ReadOnlySpan<byte> p) =>
        p.Length >= 6 && p[0] is 0x87 or 0x89 && p[1] == 0x01 ? (p[2] == 0x01, p[3], p[4] == 0x01, p[5]) : null;

    public static string OptimizerResultText(bool hasPersonal, byte personal, bool hasBarometric, byte barometric)
    {
        var parts = new List<string>();
        if (hasPersonal)
            parts.Add("Personal: " + personal switch { 0x00 => "not measured", 0x01 => "measured", _ => $"unknown (0x{personal:X2})" });
        if (hasBarometric)
            parts.Add("Air pressure: " + barometric switch
            {
                0x00 => "not measured",
                >= 0x07 and <= 0x0A => $"{barometric / 10.0:0.0} atm".Replace(',', '.'),
                _ => $"unknown (0x{barometric:X2})",
            });
        return parts.Count == 0 ? "No measurement" : string.Join(", ", parts);
    }

    public const byte AlertFixedMessage = 0x01, AlertVibrator = 0x02;
    public const byte AlertConfirmationOnly = 0x00, AlertPositiveNegative = 0x01;

    public static byte[] EnableFixedMessageAlerts() => [0x94, AlertFixedMessage, StatusEnable];

    public static byte[] AlertReply(byte messageType, bool positive) => [0x98, AlertFixedMessage, messageType, positive ? (byte)0x01 : (byte)0x00];

    public static byte[] VibratorAlert() => [0x98, AlertVibrator, 0x00];

    public static (byte Message, byte ActionType)? ParseAlert(ReadOnlySpan<byte> p) =>
        p.Length >= 4 && p[0] == 0x99 && p[1] == AlertFixedMessage ? (p[2], p[3]) : null;

    public static (string Title, string Message) AlertText(byte message, bool ask)
    {
        string q = ask ? " Do you want to continue?" : "";
        return message switch
        {
            0x01 => ("Bluetooth connection quality",
                "The headset will disconnect briefly to change the Bluetooth connection quality setting." + q),
            0x02 => ("Button assignment",
                "The headset will disconnect briefly to apply the new button / touch sensor assignment." + q),
            0x03 => ("Firmware update",
                "The headset must disconnect from other devices to update its firmware." + q),
            0x04 => ("Google Assistant",
                "Google Assistant is now available on this headset."),
            0x05 => ("Voice assistant",
                "A voice assistant can't be assigned to both sides at the same time." + q),
            0x06 => ("Multipoint connection",
                "The headset will disconnect briefly to turn on connection to two devices at once." + q),
            0x07 => ("Multipoint connection",
                "The headset will disconnect briefly to turn off connection to two devices at once." + q),
            0x08 => ("Battery life",
                "Using the equalizer together with DSEE upscaling increases battery consumption." + q),
            _ => ("Headset message", $"The headset sent a notification (code 0x{message:X2})." + q),
        };
    }

    public const byte TrainingType1 = 0x01, TrainingType2 = 0x02;
    public const byte ExReset = 0x01, ExNcAsm = 0x10, ExNcAsmActual = 0x11, ExAsm = 0x12, ExAsmActual = 0x13, ExEq = 0x20, ExEqActual = 0x21;

    public static byte? ParseTrainingCapability(ReadOnlySpan<byte> p) =>
        p.Length >= 4 && p[0] == 0xB1 && p[1] == 0x01 ? p[3] : null;

    public static bool? ParseTrainingStatus(ReadOnlySpan<byte> p) =>
        p.Length >= 3 && p[0] is 0xB3 or 0xB5 && p[1] == 0x01 ? p[2] != StatusDisable : null;

    public static bool? ParseTrainingParam(ReadOnlySpan<byte> p) =>
        p.Length >= 4 && p[0] is 0xB7 or 0xB9 && p[1] == 0x01 ? p[3] == 0x01 : null;

    public static byte[] SetTrainingMode(bool on) => [0xB8, 0x01, 0x00, on ? (byte)0x01 : (byte)0x00];
    public static byte[] GetTrainingEx(byte exType) => [0xBA, 0x01, exType];
    public static byte[] TrainingReset() => [0xBC, 0x01, ExReset];
    public static byte[] SetTrainingEq(byte preset) => [0xBC, 0x01, ExEq, preset, 0x00];

    public sealed record TrainingNcAsm(byte Effect, byte NcSettingType, byte NcLevel, byte AsmSettingType, byte AsmId, byte AsmLevel);

    public static (byte ExType, TrainingNcAsm? NcAsm, byte? EqPreset)? ParseTrainingEx(ReadOnlySpan<byte> p)
    {
        if (p.Length < 3 || p[0] is not (0xBB or 0xBD) || p[1] != 0x01) return null;
        byte ex = p[2];
        switch (ex)
        {
            case ExNcAsm or ExNcAsmActual when p.Length >= 9:
                return (ex, new TrainingNcAsm(p[3], p[4], p[5], p[6], p[7], p[8]), null);
            case ExAsm or ExAsmActual when p.Length >= 7:
                return (ex, new TrainingNcAsm(p[3], 0, 0, p[4], p[5], p[6]), null);
            case ExEq or ExEqActual when p.Length >= 4:
                return (ex, null, p[3]);
            default:
                return (ex, null, null);
        }
    }

    public const byte TmOff = 0x00, TmNc = 0x01, TmAmbient = 0x02, TmAmbientVoice = 0x03;

    public static List<Choice> TrainingNcAsmChoices(bool withNc, bool withVoice)
    {
        var l = new List<Choice> { new(TmOff, "Off") };
        if (withNc) l.Add(new(TmNc, "Noise cancelling"));
        l.Add(new(TmAmbient, "Ambient sound"));
        if (withVoice) l.Add(new(TmAmbientVoice, "Ambient sound (focus on voice)"));
        return l;
    }

    public static byte TrainingNcAsmValue(TrainingNcAsm s) =>
        s.Effect == 0x00 ? TmOff : s.NcLevel != 0x00 ? TmNc : s.AsmId == 0x01 ? TmAmbientVoice : TmAmbient;

    public static byte[] SetTrainingNcAsm(bool ncAsmLayout, TrainingNcAsm cur, byte choice, byte defaultLevel)
    {
        bool off = choice == TmOff, nc = choice == TmNc && ncAsmLayout;
        byte effect = off ? (byte)0x00 : cur.AsmSettingType == V1Codec.SetLevel ? V1Codec.EffectDone : V1Codec.EffectOn;
        byte asmLevel = cur.AsmLevel != 0 ? cur.AsmLevel : defaultLevel;
        if (cur.AsmSettingType != V1Codec.SetLevel) asmLevel = 0x01;
        byte asmId = choice == TmAmbientVoice ? (byte)0x01 : (byte)0x00;
        if (ncAsmLayout)
        {
            byte ncLevel = 0;
            if (nc) ncLevel = cur.NcSettingType == V1Codec.SetDualSingleOff ? (byte)0x02 : (byte)0x01;
            if (off) { ncLevel = cur.NcLevel; asmId = cur.AsmId; asmLevel = cur.AsmLevel; }
            else if (nc) { asmId = 0; asmLevel = 0; }
            return [0xBC, 0x01, ExNcAsm, effect, cur.NcSettingType, ncLevel, cur.AsmSettingType, asmId, asmLevel];
        }
        if (off) { asmId = cur.AsmId; asmLevel = cur.AsmLevel; }
        return [0xBC, 0x01, ExAsm, effect, cur.AsmSettingType, asmId, asmLevel];
    }

    public static (int MaxPaired, int MaxConnected)? ParsePeripheralCapability(ReadOnlySpan<byte> p) =>
        p.Length >= 4 && p[0] == 0x31 && p[1] == 0x01 ? (p[2], p[3]) : null;

    public static List<PeerDevice>? ParsePeripheralDeviceList(ReadOnlySpan<byte> p)
    {
        if (p.Length < 3 || p[0] is not (0x37 or 0x39) || p[1] != 0x01) return null;
        int n = p[2], pos = 3;
        var raw = new List<(string Addr, byte Status, string Name)>();
        for (int i = 0; i < n; i++)
        {
            if (pos + 19 > p.Length) return null;
            string addr = Encoding.ASCII.GetString(p.Slice(pos, 17));
            byte status = p[pos + 17];
            int len = p[pos + 18];
            pos += 19;
            if (pos + len > p.Length) return null;
            string name = len > 0 ? DecodeUtf8(p.Slice(pos, Math.Min(len, 128))) : "";
            pos += len;
            raw.Add((addr, status, name));
        }
        byte playback = pos < p.Length ? p[pos] : (byte)0;
        return raw.Select(d => new PeerDevice(d.Addr, string.IsNullOrEmpty(d.Name) ? d.Addr : d.Name, d.Status != 0,
                                              d.Status != 0 && playback != 0 && d.Status == playback)).ToList();
    }

    public static byte[] GetPairedDevices() => [0x36, 0x01];

    public static byte[] ManagePeer(string address, PeerAction action)
    {
        if (!IsBdAddress(address)) throw new ArgumentException($"'{address}' is not a Bluetooth address.", nameof(address));
        var b = new byte[21];
        b[0] = 0x3C; b[1] = 0x01; b[2] = 0x00; b[3] = (byte)action;
        Encoding.ASCII.GetBytes(address.ToUpperInvariant(), 0, 17, b, 4);
        return b;
    }

    public static (byte Result, string Address)? ParsePeripheralResult(ReadOnlySpan<byte> p)
    {
        if (p.Length < 4 || p[0] != 0x3D || p[1] != 0x01) return null;
        string addr = p.Length >= 21 ? Encoding.ASCII.GetString(p.Slice(4, 17)) : "";
        return (p[3], addr);
    }

    public static bool PeripheralResultIsSuccess(byte result) => (result & 0x0F) == 0x00 && result <= 0x30;

    public static string PeripheralResultText(byte result)
    {
        string op = (result >> 4) switch { 0 => "Disconnect", 1 => "Connect", 2 => "Unpair", 3 => "Pairing", _ => "Operation" };
        string outcome = (result & 0x0F) switch { 0 => "succeeded", 1 => "failed", 2 => "in progress", 3 => "busy", _ => $"result 0x{result:X2}" };
        return result > 0x33 ? $"Unknown peripheral result 0x{result:X2}" : $"{op} {outcome}";
    }

    public static List<byte>? ParseVoiceGuidanceLanguages(ReadOnlySpan<byte> p)
    {
        if (p.Length < 4 || p[0] != 0x41 || p[1] != 0x01 || p[3] != 0x01) return null;
        var l = new List<byte>();
        if (p.Length < 5) return l;
        for (int i = 0; i < p[4] && 5 + i < p.Length; i++) l.Add(p[5 + i]);
        return l;
    }

    public static byte? ParseVoiceGuidanceLanguage(ReadOnlySpan<byte> p) =>
        p.Length >= 4 && p[0] == 0x47 && p[1] == 0x01 && p[2] == 0x02 ? p[3] : null;

    public static string LanguageName(byte code) => code switch
    {
        0x00 => "Undefined", 0x01 => "English", 0x02 => "French", 0x03 => "German", 0x04 => "Spanish",
        0x05 => "Italian", 0x06 => "Portuguese", 0x07 => "Dutch", 0x08 => "Swedish", 0x09 => "Finnish",
        0x0A => "Russian", 0x0B => "Japanese", 0x0C => "Simplified Chinese", 0x0D => "Brazilian Portuguese",
        0x0E => "Traditional Chinese", 0x0F => "Korean", 0x10 => "Turkish", 0xF0 => "Chinese",
        _ => $"Language 0x{code:X2}",
    };

    private static string DecodeUtf8(ReadOnlySpan<byte> b)
    {
        try { return Encoding.UTF8.GetString(b).TrimEnd('\0'); }
        catch (ArgumentException) { return ""; }
    }
}
