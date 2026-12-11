using System.Text;

namespace SCFlow.Protocol.Device;

public enum ProtocolGeneration { V1, V2 }

public sealed record DeviceInfo(
    ProtocolGeneration Generation,
    uint ProtocolVersion,
    string ModelName,
    string FirmwareVersion,
    byte Series,
    byte Color,
    string UniqueId)
{
    public string ProtocolVersionText => Generation == ProtocolGeneration.V2
        ? $"{ProtocolVersion >> 24}.{(ProtocolVersion >> 16) & 0xFF}.{ProtocolVersion & 0xFFFF:X4}"
        : $"{ProtocolVersion:X4}";
}

public sealed record BatteryLevel(int Percent, bool Charging);

public sealed record BatteryState(BatteryLevel? Single, BatteryLevel? Left, BatteryLevel? Right, BatteryLevel? Case);

public enum NcAsmModeKind { Off, NoiseCancelling, Ambient, NcSs }

public sealed record NcAsmState
{
    public bool Enabled { get; init; }
    public NcAsmModeKind Mode { get; init; }
    public byte NcValue { get; init; }
    public bool VoiceFocus { get; init; }
    public int AmbientLevel { get; init; }
    public bool NoiseAdaptive { get; init; }
    public byte NoiseAdaptiveSensitivity { get; init; }
    public byte WindReduction { get; init; }
}

public sealed record NcAsmCapability(
    byte InquiredType,
    int AmbientMin,
    int AmbientMax,
    int AmbientStep,
    bool HasVoiceFocus,
    bool HasNcModeSelect,
    bool HasAutoNc,
    bool HasNcSs,
    bool HasNoiseAdaptive,
    bool HasAmbientLevel,
    bool AmbientOnly,
    bool NcOnly);

public sealed record EqPreset(byte Id, string Name);

public sealed record EqBand(string Label, bool IsClearBass);

public sealed record EqCapability(
    byte InquiredType,
    int BandCount,
    int LevelSteps,
    IReadOnlyList<EqPreset> Presets,
    IReadOnlyList<EqBand> Bands,
    int? ClearBassMin,
    int? ClearBassMax);

public sealed record EqState(byte PresetId, IReadOnlyList<int> BandLevels, int? ClearBass);

public enum GeneralSettingKind : byte { Boolean = 0, List = 1 }

public sealed record GeneralSettingItem(string Name, string Description);

public sealed record GeneralSetting(
    byte InquiredType,
    GeneralSettingKind Kind,
    string Title,
    string Summary,
    IReadOnlyList<GeneralSettingItem> Items)
{
    public bool Enabled { get; init; } = true;
    public int Value { get; init; }
}

public sealed record Choice(byte Value, string Label)
{
    public override string ToString() => Label;
}

public static class Labels
{
    public const string MultipointTitle = "Connect to 2 devices simultaneously";

    public static string GsName(string name) => name switch
    {
        "MULTIPOINT_SETTING" => MultipointTitle,
        "MULTIPOINT_SETTING_SUMMARY" =>
            "Lets the headphones stay connected to two devices, such as a phone and a PC, at the same time. " +
            "The headphones disconnect briefly when you change this.",
        "TOUCH_PANEL_SETTING" => "Touch sensor control panel",
        "TOUCH_PANEL_SETTING_SUMMARY" => "Turn off to ignore taps and swipes on the touch sensor.",
        "SIDETONE_SETTING" => "Hear your own voice during calls",
        "SIDETONE_SETTING_SUMMARY" => "Plays your voice back through the headphones while you talk on a call (sidetone).",
        "TAP_SENSITIVITY_SETTING" => "Tap sensitivity",
        "TAP_SENSITIVITY_SETTING_SUMMARY" => "How firmly you need to tap for a tap to register.",
        "TAP_SENSITIVITY_SETTING_ELEM_HIGH" => "High",
        "TAP_SENSITIVITY_SETTING_ELEM_HIGH_SUMMARY" => "Light taps are enough.",
        "TAP_SENSITIVITY_SETTING_ELEM_LOW" => "Low",
        "TAP_SENSITIVITY_SETTING_ELEM_LOW_SUMMARY" => "Fewer accidental taps.",
        "FACETAP_SETTING" or "SELECTABLE_FACETAP_SETTING" => "Wide area tap",
        "FACETAP_SETTING_SUMMARY" => "Tap the skin just in front of your ear instead of the earbud itself.",
        "SELECTABLE_FACETAP_ELEM_OFF" => "Off",
        "SELECTABLE_FACETAP_ELEM_HIGH" => "On (high sensitivity)",
        "SELECTABLE_FACETAP_ELEM_LOW" => "On (low sensitivity)",
        "TWS_ONE_SIDE_USE" or "TWS_ONE_SIDE_USE_NCASM_SETTING" => "Noise cancelling with one earbud",
        "TWS_ONE_SIDE_USE_NCASM_SETTING_SUMMARY" => "Keeps noise cancelling or ambient sound working when you wear only one earbud.",
        "ASM_ONE_SIDE_SETTING" => "Ambient sound with one earbud",
        "KEY_ON_OFF_SETTING" => "Buttons",
        "ASSIGNABLE_KEY_SETTING" => "Custom button function",
        "ASSIGNABLE_KEY_ELEM_NC" => "Noise cancelling",
        "ASSIGNABLE_KEY_ELEM_NCASM" => "Noise cancelling / Ambient sound",
        "ASSIGNABLE_KEY_ELEM_PLAYBACK_CONTROL" => "Playback control",
        "ASSIGNABLE_KEY_ELEM_GOOGLE_ASSISTANT" => "Google Assistant",
        "ASSIGNABLE_KEY_ELEM_AMAZON_ALEXA" => "Amazon Alexa",
        "ASSIGNABLE_KEY_ELEM_TENCENT_XIAOWEI" => "Tencent Xiaowei",
        "ASSIGNABLE_KEY_ELEM_VR" => "Voice assistant on your phone",
        "ASSIGNABLE_KEY_ELEM_NONE" => "Not assigned",
        _ when name.StartsWith("ASSIGNABLE_KEY_ELEM_", StringComparison.Ordinal) => "",
        _ when name.EndsWith("_SUMMARY", StringComparison.Ordinal) => "",
        _ => Humanize(name),
    };

    public static string Humanize(string name)
    {
        if (string.IsNullOrEmpty(name)) return name;
        string words;
        if (name.Contains('_'))
        {
            words = name.Replace('_', ' ').ToLowerInvariant();
        }
        else
        {
            var sb = new StringBuilder();
            for (int i = 0; i < name.Length; i++)
            {
                if (i > 0 && char.IsUpper(name[i]) && !char.IsUpper(name[i - 1])) sb.Append(' ');
                sb.Append(char.ToLowerInvariant(name[i]));
            }
            words = sb.ToString();
        }
        return char.ToUpperInvariant(words[0]) + words[1..];
    }

    public static string Of<TEnum>(byte value) where TEnum : struct, Enum
    {
        foreach (var v in Enum.GetValues<TEnum>())
            if (Convert.ToByte(v) == value) return Humanize(v.ToString());
        return $"0x{value:X2}";
    }

    public static string EqPresetName(byte id) => id switch
    {
        0x00 => "Off", 0x01 => "Rock", 0x02 => "Pop", 0x03 => "Jazz", 0x04 => "Dance", 0x05 => "EDM",
        0x06 => "R&B / Hip-Hop", 0x07 => "Acoustic", 0x10 => "Bright", 0x11 => "Excited", 0x12 => "Mellow",
        0x13 => "Relaxed", 0x14 => "Vocal", 0x15 => "Treble Boost", 0x16 => "Bass Boost", 0x17 => "Speech",
        0x20 => "Gaming", 0x21 => "FPS 1", 0x22 => "FPS 2", 0x23 => "FPS 3",
        0x30 => "Heavy", 0x31 => "Clear", 0x32 => "Hard", 0x33 => "Soft",
        0xA0 => "Custom", >= 0xA1 and <= 0xA5 => $"User Setting {id - 0xA0}",
        >= 0xB0 and <= 0xBB => $"Artist Collab {id - 0xAF}",
        0xFF => "Unspecified",
        _ => $"Preset 0x{id:X2}",
    };
}
