using System.Text;

namespace SCFlow.Protocol.Device.V2;

public static class V2PlatformCodec
{
    public const byte CommonGetCap = 0x10, CommonRetCap = 0x11, CommonGetStatus = 0x12, CommonRetStatus = 0x13,
        CommonNtfyStatus = 0x15, CommonSetParam = 0x18, CommonNtfyParam = 0x19;
    public const byte LeaGetCap = 0x40, LeaRetCap = 0x41, LeaGetStatus = 0x42, LeaRetStatus = 0x43, LeaNtfyStatus = 0x45,
        LeaGetParam = 0x46, LeaRetParam = 0x47, LeaSetParam = 0x48, LeaNtfyParam = 0x49,
        LeaRetExt = 0x4B, LeaNtfyExt = 0x4D;
    public const byte AlertGetStatus = 0x92, AlertRetStatus = 0x93, AlertSetStatus = 0x94, AlertNtfyStatus = 0x95,
        AlertSetParam = 0x98, AlertNtfyParam = 0x99;
    public const byte LogSetStatus = 0xC4, LogNtfyParam = 0xC9;

    public const byte ComConcierge = 0x00, ComConnectionStatus = 0x01, ComAudioCodec = 0x02, ComUpscaling = 0x03,
        ComBleSetup = 0x04, ComEstablishedTime = 0x05, ComSpecialMode = 0x06, ComPhoneAndDevice = 0x07,
        ComReconnectRequest = 0x08, ComDisplayFw = 0x09, ComDisconnectGatt = 0x0A;

    public const byte LeaTws = 0x00, LeaHbs = 0x01, LeaTwsLegacy = 0x02, LeaClassicOnlySetting = 0x0C,
        LeaExecuteTargetChange = 0x0D, LeaChangeProfile = 0x0E, LeaNotifyDisconnecting = 0x0F, LeaQuickAccessCantBeUsed = 0xFC;
    public const byte LeaChangeSettingOnly = 0x01;

    public const byte AlFixedMessage = 0x00, AlVibrator = 0x01, AlFixedMessageLr = 0x02, AlVoiceAssistant = 0x03,
        AlAppForeground = 0x04, AlLeAudio = 0x05, AlFlexible = 0x06;

    public const byte SysWearingDetector = 0x06, SysCallSettings = 0x08, SysReset = 0x09, SysQuickAccess = 0x0D,
        SysHeadGestureTraining = 0x10;

    public static string CodecName(byte v) => v switch
    {
        0x00 => "Not decided yet", 0x01 => "SBC", 0x02 => "AAC", 0x10 => "LDAC", 0x20 => "aptX", 0x21 => "aptX HD",
        0x30 => "LC3 (LE Audio)", 0xFF => "Other", _ => $"Unknown (0x{v:X2})",
    };

    public static string UpscalingName(byte v) => v switch
    {
        0x00 => "DSEE HX", 0x01 => "DSEE", 0x02 => "DSEE Extreme", 0x03 => "DSEE Ultimate", _ => "DSEE",
    };

    public static string UpscalingStatusText(byte type, byte status) => status switch
    {
        0x00 => $"{UpscalingName(type)}: off",
        0x01 => $"{UpscalingName(type)}: active (upscaling the current audio)",
        0x02 => $"{UpscalingName(type)}: on, but not active for the current audio",
        _ => $"{UpscalingName(type)}: unknown state (0x{status:X2})",
    };

    public static string ConnectionStatusText(byte left, byte right)
    {
        static string S(byte b) => b switch { 0x00 => "not connected", 0x01 => "connected", _ => $"unknown (0x{b:X2})" };
        return $"Left: {S(left)}, Right: {S(right)}";
    }

    public static string SpecialModeName(byte v) => v switch
    {
        0x00 => "Normal", 0x01 => "Two-device connection (multipoint)", 0x02 => "Stereo pair", 0x03 => "USB dongle",
        0x04 => "Party Connect", 0x05 => "Party chain (transmitter)", 0x06 => "Party chain (receiver)",
        0x07 => "Auracast transmitter", 0x08 => "Auracast receiver", _ => $"Mode 0x{v:X2}",
    };

    public static string? ParseSpecialModes(ReadOnlySpan<byte> p)
    {
        if (p.Length < 3) return null;
        int n = p[2];
        if (p.Length < 3 + n) return null;
        if (n == 0) return SpecialModeName(0x00);
        var names = new List<string>();
        for (int i = 0; i < n; i++) names.Add(SpecialModeName(p[3 + i]));
        return string.Join(", ", names);
    }

    public static string? ParseLengthPrefixedString(ReadOnlySpan<byte> p, int offset = 2)
    {
        if (p.Length <= offset) return null;
        int len = p[offset];
        if (p.Length < offset + 1 + len) return null;
        return Encoding.UTF8.GetString(p.Slice(offset + 1, len));
    }

    public static string? ReadAddress(ReadOnlySpan<byte> p, int offset)
    {
        if (p.Length < offset + 17) return null;
        return Encoding.UTF8.GetString(p.Slice(offset, 17));
    }

    public static byte[] ConnectionEstablishedTime(DateTimeOffset now)
    {
        var utc = now.UtcDateTime;
        long unix = now.ToUnixTimeSeconds();
        long offsetMs = (long)now.Offset.TotalMilliseconds;
        var b = new byte[20];
        b[0] = CommonSetParam; b[1] = ComEstablishedTime; b[2] = 0x00;
        for (int i = 0; i < 8; i++) b[3 + i] = (byte)(unix >> (56 - 8 * i));
        b[11] = (byte)(utc.Year >> 8); b[12] = (byte)utc.Year;
        b[13] = (byte)utc.Month; b[14] = (byte)utc.Day; b[15] = (byte)utc.Hour; b[16] = (byte)utc.Minute; b[17] = (byte)utc.Second;
        b[18] = unchecked((byte)(sbyte)(offsetMs / 3_600_000));
        b[19] = unchecked((byte)(sbyte)(offsetMs % 3_600_000 / 60_000));
        return b;
    }

    public static string LeaStreamingName(byte v) => v switch
    {
        0x00 => "powered off", 0x01 => "not streaming", 0x02 => "streaming via Classic Bluetooth (A2DP)",
        0x03 => "streaming via LE Audio", _ => $"unknown (0x{v:X2})",
    };

    public static string LeaPairedHistoryName(byte v) => v switch
    {
        0x00 => "Paired over both Classic Bluetooth and LE Audio", 0x01 => "Paired over Classic Bluetooth only",
        0x02 => "Paired over LE Audio only", _ => $"Unknown (0x{v:X2})",
    };

    public static string UnavailableReasonText(byte v) => v switch
    {
        0x00 => "Not available while LE Audio is prioritised",
        0x01 => "Not available with an LE Audio connection",
        0x02 => "Not available while the LE Audio setting is on",
        _ => $"Unknown restriction (0x{v:X2})",
    };

    public static readonly (byte Function, byte Inquired, string Feature)[] LeaCantBeUsedMap =
    [
        (0x45, 0xF5, "Background music effect"), (0x46, 0xF6, "Head tracking"), (0x47, 0xF7, "Paired device management"),
        (0x48, 0xF8, "Sound AR"), (0x49, 0xF9, "Auto play"), (0x4A, 0xFA, "Bluetooth LE (GATT) connection"),
        (0x4B, 0xFB, "Sound AR optimisation"), (0x4C, 0xFC, "Quick Access"), (0x4D, 0xFD, "Connection quality mode"),
        (0x4E, 0xFE, "Voice assistant settings"), (0x4F, 0xFF, "Voice assistant wake word"),
    ];

    public static string[] LeaRestrictedKeys(byte inquired) => inquired switch
    {
        0xF5 => [$"aud:{V2Codec.AudBgm}", $"aud:{V2Codec.AudBgmErr}"],
        0xF6 => ["snd:sar:cal:", $"snd:aud:{V2SoundCodec.AudUpmix360Ht}:"],
        0xF7 => ["peers"],
        0xF8 or 0xFB => ["snd:sar:cal:"],
        0xFA => ["snd:sar:gatt", "t2x:sys:qaes:gatt"],
        0xFC => ["plat:qa:", "t2x:sys:qaes:"],
        0xFD => [$"aud:{V2Codec.AudConnectionMode}", $"aud:{V2Codec.AudConnectionModeLdac}"],
        0xFE => ["sys:4", "t2x:sys:sva"],
        0xFF => ["sys:5"],
        _ => [],
    };

    public static string LeaRestrictionNote(byte reason) => reason switch
    {
        0x00 => "Can't be used while LE Audio has priority. Set Bluetooth connection standby mode to Classic Bluetooth only to use it.",
        0x02 => "Can't be used while LE Audio is turned on. Set Bluetooth connection standby mode to Classic Bluetooth only to use it.",
        _ => "Can't be used with an LE Audio connection.",
    };

    public static string? ParseLeaUnavailable(ReadOnlySpan<byte> p)
    {
        if (p.Length < 3) return null;
        string text = UnavailableReasonText(p[2]);
        if (p[1] == LeaQuickAccessCantBeUsed && p.Length >= 4)
        {
            int n = p[3], enabled = 0, count = 0;
            for (int i = 0; i < n && 5 + 2 * i < p.Length; i++, count++)
                if (p[5 + 2 * i] == 0x00) enabled++;
            if (count > 0) text += $" ({enabled} of {count} Quick Access apps usable)";
        }
        return text;
    }

    public static byte[] LeaSetClassicOnlySetting(bool leAudioOn) =>
        [LeaSetParam, LeaClassicOnlySetting, leAudioOn ? (byte)0x00 : (byte)0x01, LeaChangeSettingOnly];

    public static byte[] AlertEnable(byte type) => [AlertSetStatus, type, 0x00];
    public static byte[] AlertReply(byte type, byte message, bool positive) => [AlertSetParam, type, message, positive ? (byte)0x01 : (byte)0x00];
    public static byte[] AlertLrReply(byte message, byte lrAction) => [AlertSetParam, AlFixedMessageLr, message, lrAction];
    public static byte[] VibratorAlert() => [AlertSetParam, AlVibrator, 0x00];
    public static byte[] LeAudioAlertConfirm(bool dontShowAgain) => [AlertSetStatus, AlLeAudio, dontShowAgain ? (byte)0x01 : (byte)0x00];

    public static string VoiceAssistantTypeName(byte v) => v switch
    {
        0x00 => "Google Assistant", 0x01 => "Amazon Alexa", 0x02 => "Tencent Xiaowei", _ => $"Assistant 0x{v:X2}",
    };

    public sealed record AlertRequest(byte Type, byte Message, byte ActionType, byte DefaultSide, IReadOnlyList<byte> Items);

    public static AlertRequest? ParseAlertNtfy(ReadOnlySpan<byte> p)
    {
        if (p.Length < 4 || p[0] != AlertNtfyParam) return null;
        switch (p[1])
        {
            case AlFixedMessage or AlAppForeground:
                return new AlertRequest(p[1], p[2], p[3], 0, []);
            case AlFixedMessageLr:
                return new AlertRequest(p[1], p[2], 0, p[3], []);
            case AlFlexible:
            {
                int n = p[3];
                if (p.Length < 5 + n) return null;
                return new AlertRequest(p[1], p[2], p[4 + n], 0, p.Slice(4, n).ToArray());
            }
            default:
                return null;
        }
    }

    private static readonly Dictionary<int, string> AlertMessageNames = new()
    {
        [0] = "DISCONNECT_CAUSED_BY_CONNECTION_MODE_CHANGE", [1] = "DISCONNECT_CAUSED_BY_CHANGING_KEY_ASSIGN",
        [2] = "NEED_DISCONNECTION_FOR_UPDATING_FIRMWARE", [3] = "GOOGLE_ASSISTANT_IS_NOW_AVAILABLE",
        [5] = "DUAL_ASSIGN_OF_VOICE_ASSISTANT_IS_UNAVAILABLE", [6] = "DISCONNECT_CAUSED_BY_CHANGING_MULTIPOINT_LDAC_DISABLE",
        [7] = "DISCONNECT_CAUSED_BY_CHANGING_MULTIPOINT", [8] = "BATTERY_CONSUMPTION_INCREASE_DUE_TO_EQ_AND_UPSCALING",
        [9] = "CAUTION_FOR_DUAL_ASSIGNMENT_OF_PLAYBACK_CONTROL", [10] = "CAUTION_FOR_DISABLE_TOUCH_SENSOR_PANEL",
        [11] = "CAUTION_FOR_DISABLE_TOUCH_SENSOR_PANEL_AND_RECONNECTION", [12] = "CAUTION_FOR_ABLE_TOUCH_SENSOR_PANEL",
        [13] = "CAUTION_FOR_ABLE_TOUCH_SENSOR_PANEL_AND_RECONNECTION", [14] = "CAUTION_FOR_DISABLE_VOICE_ASSISTANT_ASSIGNABLE_BUTTON",
        [15] = "CAUTION_FOR_DISABLE_VOICE_ASSISTANT_ASSIGNABLE_SENSOR", [16] = "CAUTION_FOR_DISABLE_VOICE_ASSISTANT_AND_RECONNECTION_ASSIGNABLE_BUTTON",
        [17] = "CAUTION_FOR_DISABLE_VOICE_ASSISTANT_AND_RECONNECTION_ASSIGNABLE_SENSOR", [18] = "CAUTION_FOR_ABLE_VOICE_ASSISTANT_ASSIGNABLE_BUTTON",
        [19] = "CAUTION_FOR_ABLE_VOICE_ASSISTANT_ASSIGNABLE_SENSOR", [20] = "CAUTION_FOR_ABLE_VOICE_ASSISTANT_AND_RECONNECTION_ASSIGNABLE_BUTTON",
        [21] = "CAUTION_FOR_ABLE_VOICE_ASSISTANT_AND_RECONNECTION_ASSIGNABLE_SENSOR", [22] = "CAUTION_FOR_CHANGE_VOICE_ASSISTANT",
        [23] = "CAUTION_FOR_CHANGE_VOICE_ASSISTANT_TOUCH_SENSOR_PANEL", [24] = "CAUTION_FOR_CHANGE_VOICE_ASSISTANT_TOUCH_SENSOR_PANEL_MOBILE_OR_SIRI",
        [25] = "FOREGROUND_CAUTION_NEED_DISCONNECTION_FOR_ENABLING_WAKE_WORD", [26] = "FOREGROUND_CAUTION_WAKE_WORD_IS_AVAILABLE_ONLY_IN_USE_OF_ALEXA",
        [27] = "CAUTION_FOR_NOT_CONNECTED_COMPASS_MOUNTING_SIDE_RIGHT", [28] = "CAUTION_FOR_CONNECTION_MODE_SOUND_QUALITY_PRIOR",
        [29] = "CAUTION_FOR_FW_UPDATE_IN_PROGRESS", [30] = "CAUTION_FOR_DISABLE_SAR_GM1", [31] = "CAUTION_FOR_GATT_DISCONNECTION_FOR_SAR",
        [32] = "CAUTION_FOR_GATT_TO_ON", [33] = "CANT_ASSIGN_MS_AND_GOOGLE_ASSISTANT_AT_THE_SAME_TIME", [34] = "CAUTION_FOR_GATT_FOR_MS",
        [35] = "CAUTION_FOR_GATT_FOR_QUICK_ACCESS_SERVICE", [36] = "DISCONNECT_CAUSED_BY_GATT_ON",
        [37] = "DISCONNECT_AND_CHANGE_KEY_ASSIGN_CAUSED_BY_GATT_ON", [38] = "DISCONNECT_CAUSED_BY_CHANGING_KEY_ASSIGN_AND_CHANGE_GATT_TO_OFF",
        [39] = "DISCONNECT_CAUSED_BY_CHANGING_VOICE_ASSISTANT_AND_CHANGE_GATT_TO_OFF", [40] = "DISCONNECT_AND_CHANGE_VOICE_ASSISTANT_TO_SIRI_CAUSED_BY_GATT_ON",
        [41] = "CANT_USE_LDAC_WHILE_GATT_IS_ON", [42] = "CANT_USE_LDAC_IN_SOUND_QUALITY_PRIOR",
        [43] = "BATTERY_CONSUMPTION_INCREASE_DUE_TO_SOUND_FUNCTION_1", [44] = "DISCONNECT_CAUSED_BY_CHANGING_CONNECTION_STANDBY_MODE_CLASSIC_ONLY",
        [45] = "DISCONNECT_CAUSED_BY_CHANGING_CONNECTION_STANDBY_MODE_LE_AUDIO_CLASSIC", [46] = "DISCONNECT_CAUSED_BY_ENTER_PAIRING_MODE_CLASSIC",
        [47] = "DISCONNECT_CAUSED_BY_ENTER_PAIRING_MODE_WITH_FOLLOWING_FOR_LE_AUDIO_LIMITATION_VAS_CONNECTION_MODE",
        [48] = "DISCONNECT_CAUSED_BY_CHANGE_CONNECTION_CLASSIC",
        [49] = "DISCONNECT_CAUSED_BY_CHANGE_CONNECTION_WITH_FOLLOWING_FOR_LE_AUDIO_LIMITATION_VAS_CONNECTION_MODE",
        [50] = "BISTO_LCH_ASSIGNMENT_AND_GATT_ACTIVATION_IS_IMPOSSIBLE", [51] = "TEAMS_MUST_BE_ASSIGNED_TO_EITHER_LEFT_OR_RIGHT",
        [52] = "DISCONNECT_CAUSED_BY_ENTER_PAIRING_MODE_WITH_FOLLOWING_FOR_LE_AUDIO_LIMITATION_ASSIGNABLE_SETTINGS_VA_QA_CONNECTION_MODE_QA",
        [53] = "DISCONNECT_CAUSED_BY_CHANGE_CONNECTION_WITH_FOLLOWING_FOR_LE_AUDIO_LIMITATION_ASSIGNABLE_SETTINGS_VA_QA_CONNECTION_MODE_QA",
        [54] = "DISCONNECT_CAUSED_BY_ENTER_PAIRING_MODE_WITH_FOLLOWING_FOR_LE_AUDIO_LIMITATION_VAS_CONNECTION_MODE_PDM",
        [55] = "DISCONNECT_CAUSED_BY_CHANGE_CONNECTION_WITH_FOLLOWING_FOR_LE_AUDIO_LIMITATION_VAS_CONNECTION_MODE_PDM",
        [56] = "DISCONNECT_CAUSED_BY_ENTER_PAIRING_MODE_WITH_FOLLOWING_FOR_LE_AUDIO_LIMITATION_VAS_CONNECTION_MODE_QA",
        [57] = "DISCONNECT_CAUSED_BY_CHANGE_CONNECTION_WITH_FOLLOWING_FOR_LE_AUDIO_LIMITATION_VAS_CONNECTION_MODE_QA",
        [64] = "DISCONNECT_CAUSED_BY_ENTER_PAIRING_MODE_WITH_FOLLOWING_FOR_LE_AUDIO_LIMITATION_VAS_CONNECTION_MODE_QA_PDM",
        [65] = "DISCONNECT_CAUSED_BY_CHANGE_CONNECTION_WITH_FOLLOWING_FOR_LE_AUDIO_LIMITATION_VAS_CONNECTION_MODE_QA_PDM",
        [80] = "CANT_USE_LDAC_WHILE_GATT_IS_ON_NO_RIGHT_SIDE_LIMITATION", [81] = "CAUTION_FOR_CHANGING_VOICE_ASSISTANT_TO_SIRI",
        [82] = "CAUTION_FOR_GATT_TO_OFF_CAUSED_BY_CHANGING_VOICE_ASSISTANT", [83] = "CAUTION_FOR_LDAC_990",
        [84] = "CAUTION_FOR_GATT_TO_ON_FOR_QA_EASY_SETTING", [85] = "CAUTION_FOR_FW_UPDATE_IN_PROGRESS_FOR_QA_EASY_SETTING",
        [86] = "DISCONNECT_CAUSED_BY_GATT_ON_FOR_EASY_SETTING", [87] = "DISCONNECT_AND_CHANGE_KEY_ASSIGN_CAUSED_BY_GATT_ON_FOR_QA_EASY_SETTING",
        [88] = "DISCONNECT_AND_CHANGE_VOICE_ASSISTANT_TO_SIRI_CAUSED_BY_GATT_ON_FOR_QA_EASY_SETTING", [89] = "CAUTION_FOR_AUTO_VOLUME_OPTIMIZER_TO_ON",
        [90] = "CAUTION_FOR_AUTO_VOLUME_TO_ON_SVC_IS_ON", [91] = "CAUTION_FOR_AUTO_VOLUME_TO_ON_SVC_VOLUME_LIMITATION_IS_ON",
        [92] = "CAUTION_FOR_EXCLUSIVE_EQ_CHANGING_AND_BGM_MODE", [93] = "CAUTION_FOR_CHANGE_KEY_ASSIGN_TO_OTHER_VOICE_ASSISTANT",
        [94] = "CAUTION_FOR_CHANGE_KEY_ASSIGN_TO_PLAYBACK_CONTROL_L", [95] = "CAUTION_FOR_CHANGE_KEY_ASSIGN_TO_PLAYBACK_CONTROL_R",
        [96] = "CAUTION_FOR_CHANGE_KEY_ASSIGN_TO_NC_ASM_QUICK_ACCESS_L", [97] = "CAUTION_FOR_CHANGE_KEY_ASSIGN_TO_NC_ASM_QUICK_ACCESS_R",
        [98] = "CAUTION_FOR_CHANGE_KEY_ASSIGN_TO_VOICE_ASSISTANT_TO_NOT_SVA", [99] = "CAUTION_FOR_CAN_USE_GOOGLE_HOT_WORD",
        [100] = "CAUTION_FOR_CALLING_WHEN_SVA_TRAINING", [101] = "CAUTION_FOR_CHANGE_KEY_ASSIGN_TO_BE_ENABLE_REPEAT_TAP",
        [102] = "CAUTION_FOR_CHANGE_KEY_ASSIGN_TO_BE_DISABLE_REPEAT_TAP", [103] = "CAUTION_FOR_CHANGE_HEART_RATE_PROFILE_TO_ON",
        [104] = "CAUTION_FOR_CHANGE_HEART_RATE_SENSOR_GREEN_LIGHT_TO_OFF", [112] = "CAUTION_FOR_ENABLING_2_DEVICES_CONNECTION_WITH_LDAC",
        [113] = "CAUTION_FOR_CHANGING_TO_QUALITY_PRIOR_CONNECTION_MODE_WITH_2_DEVICES_CONNECTION",
        [114] = "CAUTION_FOR_CONNECTED_2_DEVICES_IN_BACKGROUND_WITH_LDAC", [115] = "WARNING_FOR_CHANGING_TO_LDAC_990_WITH_2_DEVICES_CONNECTION",
        [116] = "DISCONNECT_CAUSED_BY_CHANGE_CLASSIC_AUDIO_SOUND_QUALITY_PRIOR_FROM_LE_AUDIO",
        [117] = "DISCONNECT_CAUSED_BY_CHANGE_CLASSIC_AUDIO_CONNECTION_QUALITY_PRIOR_FROM_LE_AUDIO",
        [118] = "DISCONNECT_CAUSED_BY_CHANGE_CLASSIC_AUDIO_SOUND_QUALITY_PRIOR", [119] = "DISCONNECT_CAUSED_BY_CHANGE_CLASSIC_AUDIO_CONNECTION_QUALITY_PRIOR",
        [128] = "CAUTION_FOR_TV_SOUND_BOOSTER_SETTING_ON", [129] = "CAUTION_FOR_TV_SOUND_BOOSTER_SETTING_OFF",
        [130] = "CAUTION_FOR_SETTINGS_STAMINA_FROM_ON_TO_OFF", [131] = "CAUTION_FOR_SETTINGS_STAMINA_FROM_ON_TO_OFF_NO_LIGHTING_MODE",
        [132] = "CAUTION_FOR_SETTINGS_STAMINA_FROM_OFF_TO_ON", [133] = "CAUTION_FOR_SETTINGS_STAMINA_FROM_OFF_TO_ON_NO_LIGHTING_MODE",
        [134] = "CAUTION_FOR_SETTINGS_SOUND_EFFECT_ON_STAMINA_ON", [135] = "CAUTION_FOR_SETTINGS_SOUND_EFFECT_ON_STAMINA_ON_NO_LIGHTING",
        [136] = "CAUTION_FOR_SETTINGS_LIGHTING_MODE_ON_WHEN_STAMINA_ON", [144] = "CAUTION_FOR_DIABLING_BGM_MODE",
        [145] = "CAUTION_FOR_USB_SUBMERSION_MONITOR_DURING_NOT_CHARGING", [146] = "CAUTION_FOR_USB_SUBMERSION_MONITOR_DURING_CASE_IN",
        [147] = "TURN_KEY_EQ_SUCCESS", [148] = "CAUTION_FOR_USB_OVERHEAT_DETECTION_DURING_NOT_CHARGING",
        [149] = "CAUTION_FOR_USB_OVERHEAT_DETECTION_DURING_CASE_IN", [150] = "TURN_KEY_EQ_DELETION_SUCCESS",
    };

    private static readonly Dictionary<int, string> AlertMessageTexts = new()
    {
        [0] = "The headset will disconnect briefly to change the connection mode.",
        [1] = "The headset will disconnect briefly to apply the new button / touch sensor assignment.",
        [2] = "The headset must disconnect to update its firmware.",
        [3] = "Google Assistant is now available on your headset.",
        [5] = "The voice assistant can't be assigned to both sides at the same time.",
        [6] = "Changing the multipoint setting turns LDAC off and the headset will reconnect.",
        [7] = "The headset will disconnect briefly to change the multipoint (two-device connection) setting.",
        [8] = "Using the equalizer together with DSEE upscaling increases battery consumption.",
        [9] = "Playback control is now assigned to both sides.",
        [28] = "This setting prioritises sound quality; the connection may be less stable.",
        [29] = "A firmware update is in progress. This setting can't be changed right now.",
        [41] = "LDAC can't be used while the Bluetooth LE (GATT) connection is on.",
        [42] = "LDAC can't be used while 'Prioritize stable connection' is selected.",
        [44] = "The headset will disconnect to switch the connection standby mode to Classic Bluetooth only.",
        [45] = "The headset will disconnect to switch the connection standby mode to LE Audio + Classic Bluetooth.",
        [46] = "The headset will disconnect to enter pairing mode.",
        [48] = "The headset will disconnect to change the connection to Classic Bluetooth.",
        [83] = "LDAC at 990 kbps needs a very strong Bluetooth signal; sound may cut out.",
        [112] = "LDAC is used while two devices are connected; sound may cut out.",
        [113] = "'Prioritize sound quality' with two devices connected may make the connection less stable.",
        [115] = "LDAC at 990 kbps with two devices connected may cause sound to cut out.",
        [130] = "Turning Stamina mode off will increase battery consumption.",
        [132] = "Turning Stamina mode on limits some functions to save battery.",
        [145] = "Moisture was detected in the USB port. Dry the headset before charging.",
        [146] = "Moisture was detected in the USB port. Dry the headset before charging.",
        [147] = "The equalizer setting was saved to the headset.",
        [148] = "The USB port is overheating. Disconnect the cable and let the headset cool down.",
        [149] = "The USB port is overheating. Disconnect the cable and let the headset cool down.",
        [150] = "The equalizer setting was deleted from the headset.",
    };

    public static string AlertMessageText(byte message) =>
        AlertMessageTexts.TryGetValue(message, out var t) ? t
        : AlertMessageNames.TryGetValue(message, out var n) ? Humanize(n) + "."
        : $"The headset sent alert message 0x{message:X2}.";

    private static readonly string[] FlexibleMessageNames =
    [
        "BATTERY_CONSUMPTION_INCREASE_DUE_TO_SIMULTANEOUS_3_SETTINGS", "CAUTION_FOR_FEATURES_EXCLUSIVE_TO_MULTI_POINT",
        "CAUTION_FOR_FEATURES_EXCLUSIVE_TO_VOICE_ASSISTANT", "CAUTION_FOR_FEATURES_EXCLUSIVE_TO_GATT",
        "CAUTION_FOR_FEATURES_EXCLUSIVE_TO_GATT_WITHOUT_REBOOT", "CAUTION_FOR_FEATURES_EXCLUSIVE_TO_GATT_NO_RIGHT_SIDE_LIMITATION",
        "CAUTION_FOR_FEATURES_EXCLUSIVE_TO_GATT_WITHOUT_REBOOT_NO_RIGHT_SIDE_LIMITATION",
        "BATTERY_CONSUMPTION_INCREASE_DUE_TO_SIMULTANEOUS_3_SETTINGS_REPLY_CONFIMATION",
        "CAUTION_FOR_FEATURES_EXCLUSIVE_TO_BGM_MODE", "CAUTION_FOR_FEATURES_EXCLUSIVE_TO_EQ",
        "CAUTION_FOR_FUNCTIONS_THAT_ARE_EXCLUSIVE_WITH_BT_STANDBY_OFF", "BATTERY_CONSUMPTION_INCREASE_DUE_TO_ALL_SETTING_ACTIVATE",
        "DISCONNECT_CAUSED_BY_ENTER_PAIRING_MODE_WITH_FOLLOWING_FOR_LE_AUDIO_LIMITATION",
        "DISCONNECT_CAUSED_BY_CHANGE_CONNECTION_WITH_FOLLOWING_FOR_LE_AUDIO_LIMITATION",
        "DISCONNECT_CAUSED_BY_CHANGING_CONNECTION_STANDBY_MODE_CLASSIC_ONLY",
        "DISCONNECT_CAUSED_BY_CHANGING_CONNECTION_STANDBY_MODE_LE_AUDIO_CLASSIC",
        "DISCONNECT_CAUSED_BY_ENTER_PAIRING_MODE_WITH_FOLLOWING_FOR_LE_AUDIO_LIMITATION_SETTING_ON_CONNECTION_MODE",
        "DISCONNECT_CAUSED_BY_CHANGE_CONNECTION_TO_LE_AUDIO_WITH_FOLLOWING_FOR_LE_AUDIO_LIMITATION",
        "DISCONNECT_CAUSED_BY_ENTER_PAIRING_MODE_CLASSIC", "DISCONNECT_CAUSED_BY_CHANGE_CONNECTION_CLASSIC",
    ];

    private static readonly string[] FlexibleItemNames =
    [
        "Equalizer", "DSEE", "Speak-to-Chat", "Automatic volume", "Voice assistant wake word", "Bluetooth LE (GATT)", "LDAC",
        "Prioritize sound quality", "Google Assistant", "Voice assistant", "Firmware update", "Multipoint", "Wake word",
        "Background music effect", "Battery safe mode", "Head tracking", "LE Audio", "Immersive audio", "Link auto switching",
        "Auto play (partial)", "Noise cancelling", "Sound AR", "Voice UI", "Quick Access", "Connection mode", "Auto play",
        "Auracast receiver assist",
    ];

    public static string FlexibleMessageText(byte message, IReadOnlyList<byte> items)
    {
        string head = message < FlexibleMessageNames.Length ? Humanize(FlexibleMessageNames[message]) + "."
            : $"The headset sent alert message 0x{message:X2}.";
        if (items.Count == 0) return head;
        var names = items.Select(i => i < FlexibleItemNames.Length ? FlexibleItemNames[i] : $"setting 0x{i:X2}");
        return $"{head}\nAffected settings: {string.Join(", ", names)}.";
    }

    public static string LrSelectionText(byte message, byte defaultSide)
    {
        string control = message % 2 == 0 ? "button" : "touch sensor";
        string side = defaultSide == 0x01 ? "right" : "left";
        string extra = message switch
        {
            0x00 or 0x01 => " The headset will restart to apply it.",
            0x04 or 0x05 => " This also changes the Sony voice assistant assignment.",
            _ => "",
        };
        return $"Changing the voice assistant changes the {control} assignment.{extra}\n" +
               $"Assign the voice assistant to the {side} side? Choose No to cancel.";
    }

    public static string Humanize(string enumName)
    {
        var words = enumName.Split('_', StringSplitOptions.RemoveEmptyEntries).Select(w => w switch
        {
            "GATT" => "Bluetooth LE (GATT)", "LDAC" or "EQ" or "BGM" or "USB" or "SVA" or "TV" => w,
            "LE" => "LE", "FW" => "firmware", "MS" => "Microsoft", "QA" => "Quick Access", "VA" or "VAS" => "voice assistant",
            "SAR" => "Sound AR", "PDM" => "paired device management", "SVC" => "safe volume control", "NC" => "NC", "ASM" => "ambient sound",
            "BT" => "Bluetooth", "L" => "left", "R" => "right", "LCH" => "left channel", "MULTI" => "multi", "POINT" => "point",
            "DIABLING" => "disabling", "CONFIMATION" => "confirmation", "ABLE" => "enable",
            _ => w.ToLowerInvariant(),
        }).ToList();
        if (words.Count == 0) return enumName;
        if (words[0] == "caution" && words.Count > 1 && words[1] == "for") { words.RemoveRange(0, 2); words.Insert(0, "Caution:"); }
        string s = string.Join(' ', words).Replace("multi point", "multipoint");
        return char.ToUpperInvariant(s[0]) + s[1..];
    }

    public static string EarpieceSeriesName(byte v) => v switch
    {
        0x00 => "Other", 0x01 => "Polyurethane foam", 0x02 => "Hybrid silicone", 0x03 => "Soft fitting", 0xFF => "Not determined",
        _ => $"0x{v:X2}",
    };

    public static string EarpieceSizeName(byte v) => v switch
    {
        0x00 => "SS", 0x01 => "S", 0x02 => "M", 0x03 => "L", 0x04 => "LL", 0xFF => "not determined", _ => $"0x{v:X2}",
    };

    public const byte FitOpStart = 0x00, FitOpCancel = 0x01, FitOpStartForceful = 0x02;
    public const byte FitStatusNotStarted = 0x00, FitStatusStarted = 0x01, FitStatusSucceeded = 0x02, FitStatusFailed = 0x03;
    public const byte FitErrNone = 0x00, FitErrLeftConnection = 0x01, FitErrRightConnection = 0x02, FitErrUnavailable = 0x03,
        FitErrLeftFitting = 0x04, FitErrRightFitting = 0x05, FitErrBothFitting = 0x06, FitErrMeasuring = 0x07;
    public const byte EarpieceNotDetermined = 0xFF;

    public sealed record FitEarpiece(byte Series, IReadOnlyList<byte> Sizes);
    public sealed record FitCapability(byte DetectionTime, IReadOnlyList<FitEarpiece> Earpieces);
    public sealed record FitModeStatus(bool Enabled, bool ModeIn, int Selected, byte ResultCode);
    public sealed record FitProgress(byte Status, byte Error, int Selected, int Index, byte Series, byte Size);
    public sealed record FitResult(bool LeftGood, bool RightGood, byte LeftSeries, byte RightSeries, byte LeftSize, byte RightSize)
    {
        public bool HasBestSize => LeftSize != EarpieceNotDetermined || RightSize != EarpieceNotDetermined;
    }

    public static FitCapability? ParseFitCapability(ReadOnlySpan<byte> p)
    {
        if (p.Length < 4) return null;
        int n = p[3], pos = 4;
        var list = new List<FitEarpiece>();
        for (int i = 0; i < n; i++)
        {
            if (pos + 2 > p.Length) return null;
            byte series = p[pos];
            int s = p[pos + 1];
            pos += 2;
            if (pos + s > p.Length) return null;
            list.Add(new FitEarpiece(series, p.Slice(pos, s).ToArray()));
            pos += s;
        }
        return new FitCapability(p[2], list);
    }

    public static byte[] FitDetectionMode(bool modeIn, int selected) =>
        [0xF4, SysWearingDetector, modeIn ? (byte)0x01 : (byte)0x00, (byte)Math.Clamp(selected, 0, 255)];

    public static byte[] FitOperation(byte operation, int index, byte series, byte size) =>
        [0xF8, SysWearingDetector, operation, (byte)Math.Clamp(index, 0, 255), series, size];

    public static byte[] FitRequestResult() => [0xFA, SysWearingDetector];

    public static FitModeStatus? ParseFitModeStatus(ReadOnlySpan<byte> p) =>
        p.Length < 6 ? null : new FitModeStatus(p[2] == 0x00, p[3] == 0x01, p[4], p[5]);

    public static FitProgress? ParseFitProgressRecord(ReadOnlySpan<byte> p) =>
        p.Length < 8 ? null : new FitProgress(p[2], p[3], p[4], p[5], p[6], p[7]);

    public static FitResult? ParseFitResultRecord(ReadOnlySpan<byte> p) =>
        p.Length < 8 ? null : new FitResult(p[2] == 0x00, p[3] == 0x00, p[4], p[5], p[6], p[7]);

    public static string FitErrorText(byte error) => error switch
    {
        FitErrNone => "",
        FitErrLeftConnection => "The left earbud is not connected.",
        FitErrRightConnection => "The right earbud is not connected.",
        FitErrUnavailable => "The fit test can't be used right now (for example during a call or while another function is running).",
        FitErrLeftFitting => "The left earbud doesn't seem to be in your ear.",
        FitErrRightFitting => "The right earbud doesn't seem to be in your ear.",
        FitErrBothFitting => "Neither earbud seems to be in your ears.",
        FitErrMeasuring => "A measurement is already running.",
        _ => $"The headset reported error 0x{error:X2}.",
    };

    public static string TipName(byte series, byte size) =>
        series == EarpieceNotDetermined || series == 0x00 ? $"size {EarpieceSizeName(size)}" : $"{EarpieceSeriesName(series)} {EarpieceSizeName(size)}";

    public static string? ParseFitResult(ReadOnlySpan<byte> p)
    {
        if (ParseFitResultRecord(p) is not { } r) return null;
        static string Side(string name, byte fit, byte series, byte size)
        {
            string res = fit switch { 0x00 => "good fit", 0x01 => "poor fit", _ => $"result 0x{fit:X2}" };
            string tip = size == EarpieceNotDetermined ? "" : $"; best tip: {TipName(series, size)}";
            return $"{name}: {res}{tip}";
        }
        return Side("Left", p[2], r.LeftSeries, r.LeftSize) + " — " + Side("Right", p[3], r.RightSeries, r.RightSize);
    }

    public static string FitResultMessage(FitResult r)
    {
        var sb = new StringBuilder();
        if (r.LeftGood && r.RightGood) sb.Append("Both earbuds fit well: they seal your ears properly.");
        else
        {
            sb.Append($"Left earbud: {(r.LeftGood ? "good fit" : "poor fit")}. Right earbud: {(r.RightGood ? "good fit" : "poor fit")}.");
            sb.Append("\n\nFor a poor fit, push the earbud in and twist it slightly so it seals your ear, or try another tip size, then test again.");
        }
        if (r.HasBestSize)
            sb.Append($"\n\nBest tip size — left: {(r.LeftSize == EarpieceNotDetermined ? "not determined" : TipName(r.LeftSeries, r.LeftSize))}, " +
                      $"right: {(r.RightSize == EarpieceNotDetermined ? "not determined" : TipName(r.RightSeries, r.RightSize))}.");
        return sb.ToString();
    }

    public static string? ParseFitProgress(ReadOnlySpan<byte> p)
    {
        if (ParseFitProgressRecord(p) is not { } f) return null;
        string status = f.Status switch
        {
            FitStatusNotStarted => "Not started", FitStatusStarted => "Measuring — keep the earbuds in and stay still",
            FitStatusSucceeded => "Measurement completed", FitStatusFailed => "Measurement failed", _ => $"Status 0x{f.Status:X2}",
        };
        string err = f.Error is FitErrNone or FitErrMeasuring ? "" : $" ({FitErrorText(f.Error).TrimEnd('.')})";
        string tip = f.Selected > 1 ? $" — tip {f.Index + 1} of {f.Selected}" : "";
        if (f.Size != EarpieceNotDetermined) tip += $"{(tip.Length == 0 ? " — " : ": ")}{TipName(f.Series, f.Size)}";
        return status + err + tip;
    }

    public static string ResetResultText(byte v) => v switch
    {
        0x00 => "The headset settings were reset to their defaults.",
        0x01 => "The settings could not be reset: the left earbud is not connected.",
        0x02 => "The settings could not be reset: the right earbud is not connected.",
        _ => $"The headset reported reset result 0x{v:X2}.",
    };

    public static byte[] ResetSettingsOnly() => [0xF8, SysReset, 0x00];

    public static byte[] HeadGestureTraining(bool start) => [0xF4, SysHeadGestureTraining, start ? (byte)0x00 : (byte)0x01];

    public static string HeadGestureName(byte v) => v switch { 0x00 => "Nod", 0x01 => "Shake", _ => $"Gesture 0x{v:X2}" };

    public static string GestureName(byte action) => action switch
    {
        0x00 => "Single tap", 0x01 => "Double tap", 0x02 => "Triple tap", 0x03 => "Repeated tap", 0x10 => "Tap and hold",
        0x11 => "Double tap and hold", 0x21 => "Long press", 0x22 => "Long press (while active)", _ => $"Gesture 0x{action:X2}",
    };

    public static string QuickAccessGestureName(byte key, byte keyType, byte action)
    {
        string control = (key, keyType) switch
        {
            (0x00, 0x00) => "Touch sensor",
            (0x00, 0x02) => "Face tap",
            (0x00, _) => "Left/right button",
            (0x01, 0x00) => "NC/AMB touch sensor",
            (0x01, _) => "CUSTOM (NC/AMB) button",
            (0x02, _) => "Quick Access button",
            _ => $"Key 0x{key:X2}",
        };
        bool press = keyType == 0x01;
        string gesture = action switch
        {
            0x00 => press ? "single press" : "single tap",
            0x01 => press ? "double press" : "double tap",
            0x02 => press ? "triple press" : "triple tap",
            0x03 => press ? "repeated press" : "repeated tap",
            0x10 => "tap and hold", 0x11 => "double tap and hold",
            0x21 => "press and hold", 0x22 => "press and hold (while active)",
            _ => $"gesture 0x{action:X2}",
        };
        return $"{control}: {gesture}";
    }

    public static string QuickAccessFunctionName(byte f) => f switch
    {
        0x00 => "Off", 0x01 => "Spotify Tap", 0x04 => "Tencent Xiaowei", 0x07 => "QQ Music", _ => $"App 0x{f:X2}",
    };

    public sealed record QuickAccessGesture(byte Action, byte Default, IReadOnlyList<byte> Functions);
    public sealed record QuickAccessCapability(byte Key, byte KeyType, IReadOnlyList<QuickAccessGesture> Gestures);

    public static QuickAccessCapability? ParseQuickAccessCapability(ReadOnlySpan<byte> p)
    {
        if (p.Length < 5) return null;
        int n = p[4], pos = 5;
        var gestures = new List<QuickAccessGesture>();
        for (int i = 0; i < n; i++)
        {
            if (pos + 3 > p.Length) return null;
            byte action = p[pos], def = p[pos + 1];
            int k = p[pos + 2];
            pos += 3;
            if (pos + k > p.Length) return null;
            gestures.Add(new QuickAccessGesture(action, def, p.Slice(pos, k).ToArray()));
            pos += k;
        }
        return gestures.Count == 0 ? null : new QuickAccessCapability(p[2], p[3], gestures);
    }

    public static byte[]? ParseQuickAccessParam(ReadOnlySpan<byte> p)
    {
        if (p.Length < 3) return null;
        int n = p[2];
        return p.Length < 3 + n ? null : p.Slice(3, n).ToArray();
    }

    public static QuickAccessTrigger? ParseQuickAccessTrigger(ReadOnlySpan<byte> p)
    {
        if (p.Length < 3 || p[0] != 0xFD || p[1] != SysQuickAccess) return null;
        string? title = null, artist = null;
        int n = p.Length >= 4 ? p[3] : 0, pos = 4;
        for (int i = 0; i < n && pos + 3 <= p.Length; i++)
        {
            byte id = p[pos], type = p[pos + 1];
            int len = p[pos + 2];
            pos += 3;
            if (pos + len > p.Length) break;
            if (type == 0x01 && id == 0x00) title = System.Text.Encoding.UTF8.GetString(p.Slice(pos, len));
            else if (type == 0x01 && id == 0x01) artist = System.Text.Encoding.UTF8.GetString(p.Slice(pos, len));
            pos += len;
        }
        return new QuickAccessTrigger(p[2], title, artist);
    }

    public static byte[] SetQuickAccess(IReadOnlyList<byte> functions) => [0xF8, SysQuickAccess, (byte)functions.Count, .. functions];

    public sealed record CallSettingsStatus(bool Enabled, bool InSettingMode, bool TestSoundAvailable, bool InCall);
    public sealed record CallSettingsParam(bool On, byte ValueA, byte ValueB);

    public static byte[] SetCallSettings(bool on, byte valueA, byte valueB) => [0xF8, SysCallSettings, on ? (byte)0x00 : (byte)0x01, valueA, valueB];

    public static byte[] CallSettingsMode(bool start) => [0xF4, SysCallSettings, start ? (byte)0x00 : (byte)0x01];

    public static byte[] CallSettingsTestSound() => [0xFC, SysCallSettings, 0x00];

    public static (int StepsA, int StepsB)? ParseCallSettingsCapability(ReadOnlySpan<byte> p) =>
        p.Length < 4 || p[2] < 2 || p[3] < 2 ? null : (p[2], p[3]);

    public static CallSettingsParam? ParseCallSettingsParam(ReadOnlySpan<byte> p) =>
        p.Length < 5 || p[2] > 0x01 ? null : new CallSettingsParam(p[2] == 0x00, p[3], p[4]);

    public static CallSettingsStatus? ParseCallSettingsStatus(ReadOnlySpan<byte> p) =>
        p.Length < 6 ? null : new CallSettingsStatus(p[2] == 0x00, p[3] == 0x01, p[4] == 0x00, p[5] == 0x00);

    public static string? ParseCallStatus(ReadOnlySpan<byte> p)
    {
        if (ParseCallSettingsStatus(p) is not { } s) return null;
        if (!s.Enabled) return "Unavailable right now";
        return $"{(s.InCall ? "In a call" : "Not in a call")}; adjustment mode {(s.InSettingMode ? "on" : "off")}; " +
               $"test sound {(s.TestSoundAvailable ? "available" : "unavailable")}";
    }
}
