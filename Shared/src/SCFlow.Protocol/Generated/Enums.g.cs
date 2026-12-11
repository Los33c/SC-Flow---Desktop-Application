#pragma warning disable CA1069

namespace SCFlow.Protocol.Generated.V1.Table1
{
    public enum Command : byte
    {
        ConnectGetProtocolInfo = 0x00,
        ConnectRetProtocolInfo = 0x01,
        ConnectGetCapabilityInfo = 0x02,
        ConnectRetCapabilityInfo = 0x03,
        ConnectGetDeviceInfo = 0x04,
        ConnectRetDeviceInfo = 0x05,
        ConnectGetSupportFunction = 0x06,
        ConnectRetSupportFunction = 0x07,
        CommonGetBatteryLevel = 0x10,
        CommonRetBatteryLevel = 0x11,
        CommonNtfyBatteryLevel = 0x13,
        CommonGetUpscalingEffect = 0x14,
        CommonRetUpscalingEffect = 0x15,
        CommonNtfyUpscalingEffect = 0x17,
        CommonGetAudioCodec = 0x18,
        CommonRetAudioCodec = 0x19,
        CommonNtfyAudioCodec = 0x1B,
        CommonGetBluetoothDeviceInfo = 0x1C,
        CommonRetBluetoothDeviceInfo = 0x1D,
        CommonSetPowerOff = 0x22,
        CommonGetConnectionStatus = 0x24,
        CommonRetConnectionStatus = 0x25,
        CommonNtfyConnectionStatus = 0x27,
        CommonGetConciergeData = 0x28,
        CommonRetConciergeData = 0x29,
        CommonSetLinkControl = 0x2E,
        CommonNtfyLinkControl = 0x2F,
        UpdtSetStatus = 0x34,
        UpdtNtfyStatus = 0x35,
        UpdtGetParam = 0x36,
        UpdtRetParam = 0x37,
        VptGetCapability = 0x40,
        VptRetCapability = 0x41,
        VptGetStatus = 0x42,
        VptRetStatus = 0x43,
        VptNtfyStatus = 0x45,
        VptGetParam = 0x46,
        VptRetParam = 0x47,
        VptSetParam = 0x48,
        VptNtfyParam = 0x49,
        EqebbGetCapability = 0x50,
        EqebbRetCapability = 0x51,
        EqebbGetStatus = 0x52,
        EqebbRetStatus = 0x53,
        EqebbNtfyStatus = 0x55,
        EqebbGetParam = 0x56,
        EqebbRetParam = 0x57,
        EqebbSetParam = 0x58,
        EqebbNtfyParam = 0x59,
        EqebbGetExtendedInfo = 0x5A,
        EqebbRetExtendedInfo = 0x5B,
        NcasmGetCapability = 0x60,
        NcasmRetCapability = 0x61,
        NcasmGetStatus = 0x62,
        NcasmRetStatus = 0x63,
        NcasmNtfyStatus = 0x65,
        NcasmGetParam = 0x66,
        NcasmRetParam = 0x67,
        NcasmSetParam = 0x68,
        NcasmNtfyParam = 0x69,
        SenseGetCapability = 0x70,
        SenseRetCapability = 0x71,
        SenseSetStatus = 0x74,
        OptGetCapability = 0x80,
        OptRetCapability = 0x81,
        OptGetStatus = 0x82,
        OptRetStatus = 0x83,
        OptSetStatus = 0x84,
        OptNtfyStatus = 0x85,
        OptGetParam = 0x86,
        OptRetParam = 0x87,
        OptNtfyParam = 0x89,
        AlertGetCapability = 0x90,
        AlertRetCapability = 0x91,
        AlertSetStatus = 0x94,
        AlertSetParam = 0x98,
        AlertNtfyParam = 0x99,
        PlayGetCapability = 0xA0,
        PlayRetCapability = 0xA1,
        PlayGetStatus = 0xA2,
        PlayRetStatus = 0xA3,
        PlaySetStatus = 0xA4,
        PlayNtfyStatus = 0xA5,
        PlayGetParam = 0xA6,
        PlayRetParam = 0xA7,
        PlaySetParam = 0xA8,
        PlayNtfyParam = 0xA9,
        SportsGetCapability = 0xB0,
        SportsRetCapability = 0xB1,
        SportsGetStatus = 0xB2,
        SportsRetStatus = 0xB3,
        SportsNtfyStatus = 0xB5,
        SportsGetParam = 0xB6,
        SportsRetParam = 0xB7,
        SportsSetParam = 0xB8,
        SportsNtfyParam = 0xB9,
        SportsGetExtendedParam = 0xBA,
        SportsRetExtendedParam = 0xBB,
        SportsSetExtendedParam = 0xBC,
        SportsNtfyExtendedParam = 0xBD,
        LogSetStatus = 0xC4,
        LogNtfyParam = 0xC9,
        GeneralSettingGetCapability = 0xD0,
        GeneralSettingRetCapability = 0xD1,
        GeneralSettingGetStatus = 0xD2,
        GeneralSettingRetStatus = 0xD3,
        GeneralSettingNtfyStatus = 0xD5,
        GeneralSettingGetParam = 0xD6,
        GeneralSettingRetParam = 0xD7,
        GeneralSettingSetParam = 0xD8,
        GeneralSettingNtnyParam = 0xD9,
        AudioGetCapability = 0xE0,
        AudioRetCapability = 0xE1,
        AudioGetStatus = 0xE2,
        AudioRetStatus = 0xE3,
        AudioNtfyStatus = 0xE5,
        AudioGetParam = 0xE6,
        AudioRetParam = 0xE7,
        AudioSetParam = 0xE8,
        AudioNtfyParam = 0xE9,
        SystemGetCapability = 0xF0,
        SystemRetCapability = 0xF1,
        SystemGetStatus = 0xF2,
        SystemRetStatus = 0xF3,
        SystemNtfyStatus = 0xF5,
        SystemGetParam = 0xF6,
        SystemRetParam = 0xF7,
        SystemSetParam = 0xF8,
        SystemNtfyParam = 0xF9,
        SystemGetExtendedParam = 0xFA,
        SystemRetExtendedParam = 0xFB,
        SystemSetExtendedParam = 0xFC,
        SystemNtfyExtendedParam = 0xFD,
        TestCommand = 0xFF,
    }
}

namespace SCFlow.Protocol.Generated.V1.Table1
{
    public enum AlertAction : byte
    {
        Negative = 0x00,
        Positive = 0x01,
    }

    public enum AlertActionType : byte
    {
        ConfirmationOnly = 0x00,
        PositiveNegative = 0x01,
    }

    public enum AlertInquiredType : byte
    {
        NoUse = 0x00,
        FixedMessage = 0x01,
        VibratorAlertNotification = 0x02,
        OutOfRange = 0xFF,
    }

    public enum AlertMessageType : byte
    {
        NoUse = 0x00,
        DisconnectCausedByConnectionModeChange = 0x01,
        DisconnectCausedByChangingKeyAssign = 0x02,
        NeedDisconnectionForUpdatingFirmware = 0x03,
        GoogleAssistantIsNowAvailable = 0x04,
        DualAssignOfVoiceAssistantIsUnavailable = 0x05,
        DisconnectCausedByChangingMultipointToOn = 0x06,
        DisconnectCausedByChangingMultipointToOff = 0x07,
        BatteryConsumptionIncreaseDueToEqAndUpscaling = 0x08,
    }

    public enum AlertVibrationPattern : byte
    {
        NoUse = 0x00,
        OnePatternOnly = 0x01,
        OutOfRange = 0xFF,
    }

    public enum AsmId : byte
    {
        Normal = 0x00,
        Voice = 0x01,
        OutOfRange = 0xFF,
    }

    public enum AsmOnOffValue : byte
    {
        Off = 0x00,
        On = 0x01,
        OutOfRange = 0xFF,
    }

    public enum AsmSettingType : byte
    {
        OnOff = 0x00,
        LevelAdjustment = 0x01,
    }

    public enum AssignableSettingsAction : byte
    {
        SingleTap = 0x00,
        DoubleTap = 0x01,
        TripleTap = 0x02,
        SingleTapAndHold = 0x10,
        DoubleTapAndHold = 0x11,
        LongPressThenActivate = 0x21,
        LongPressDuringActivation = 0x22,
        OutOfRange = 0xFF,
    }

    public enum AssignableSettingsFunction : byte
    {
        NoFunction = 0x00,
        NcAsmOff = 0x01,
        NcOptimizer = 0x02,
        QuickAttention = 0x10,
        VolumeUp = 0x11,
        VolumeDown = 0x12,
        PlayPause = 0x20,
        NextTrack = 0x21,
        PreviousTrack = 0x22,
        VoiceRecognition = 0x30,
        GetYourNotification = 0x31,
        TalkToGa = 0x32,
        StopGa = 0x33,
        VoiceInputCancelAa = 0x34,
        TalkToTencentXiaowei = 0x35,
        CancelVoiceRecognition = 0x36,
        OutOfRange = 0xFF,
    }

    public enum AssignableSettingsKey : byte
    {
        LeftSideKey = 0x00,
        RightSideKey = 0x01,
        CustomKey = 0x02,
        CKey = 0x03,
        OutOfRange = 0xFF,
    }

    public enum AssignableSettingsKeyType : byte
    {
        TouchSensor = 0x00,
        Button = 0x01,
        OutOfRange = 0xFF,
    }

    public enum AssignableSettingsPreset : byte
    {
        AmbientSoundControl = 0x00,
        VolumeControl = 0x10,
        PlaybackControl = 0x20,
        VoiceRecognition = 0x30,
        GoogleAssistant = 0x31,
        AmazonAlexa = 0x32,
        TencentXiaowei = 0x33,
        NoFunction = 0xFF,
        OutOfRange = 0xFE,
    }

    public enum AudioCodec : byte
    {
        Unsettled = 0x00,
        Sbc = 0x01,
        Aac = 0x02,
        Ldac = 0x10,
        AptX = 0x20,
        AptXHd = 0x21,
        Other = 0xFF,
    }

    public enum AudioInquiredType : byte
    {
        NoUse = 0x00,
        ConnectionMode = 0x01,
        Upscaling = 0x02,
        OutOfRange = 0xFF,
    }

    public enum AutoPowerOffElementId : byte
    {
        PowerOffIn5Min = 0x00,
        PowerOffIn30Min = 0x01,
        PowerOffIn60Min = 0x02,
        PowerOffIn180Min = 0x03,
        PowerOffWhenRemovedFromEars = 0x10,
        PowerOffDisable = 0x11,
    }

    public enum AutoPowerOffParameterType : byte
    {
        ActiveAndSelectimeId = 0x01,
        OutOfRange = 0xFF,
    }

    public enum BarometricMeasureType : byte
    {
        NotSupport = 0x00,
        BarometricPressure = 0x01,
        OutOfRange = 0xFF,
    }

    public enum BarometricPressureValue : byte
    {
        Unmeasured = 0x00,
        Measured07 = 0x07,
        Measured08 = 0x08,
        Measured09 = 0x09,
        Measured10 = 0x0A,
        OutOfRange = 0xFF,
    }

    public enum BatteryChargingStatus : byte
    {
        NotCharging = 0x00,
        Charging = 0x01,
        Unknown = 0xF0,
    }

    public enum BatteryInquiredType : byte
    {
        Battery = 0x00,
        LeftRightBattery = 0x01,
        CradleBattery = 0x02,
        OutOfRange = 0xFF,
    }

    public enum BluetoothDeviceInfoType : byte
    {
        BluetoothDeviceAddress = 0x00,
        BleHashValue = 0x01,
    }

    public enum CommonCapabilityInquiredType : byte
    {
        FixedValue = 0x00,
        OutOfRange = 0xFF,
    }

    public enum CommonOnOffSettingType : byte
    {
        OnOff = 0x00,
    }

    public enum CommonOnOffSettingValue : byte
    {
        Off = 0x00,
        On = 0x01,
    }

    public enum ConnectionModeSettingType : byte
    {
        SoundConnection = 0x00,
    }

    public enum ConnectionModeSettingValue : byte
    {
        SoundQualityPrior = 0x00,
        ConnectionQualityPrior = 0x01,
    }

    public enum ConnectionStatus : byte
    {
        NotConnected = 0x00,
        Connected = 0x01,
    }

    public enum ConnectionStatusInquiredType : byte
    {
        LeftRightConnectionStatus = 0x01,
        OutOfRange = 0xFF,
    }

    public enum DeviceInfoInquiredType : byte
    {
        NoUse = 0x00,
        ModelName = 0x01,
        FwVersion = 0x02,
        SeriesAndColorInfo = 0x03,
        InstructionGuide = 0x04,
        OutOfRange = 0xFF,
    }

    public enum EqBandInformationType : byte
    {
        NoInformation = 0x00,
        Hz = 0x01,
        Khz = 0x02,
        SpecificInformation = 0x10,
    }

    public enum EqEbbInquiredType : byte
    {
        NoUse = 0x00,
        PresetEq = 0x01,
        Ebb = 0x02,
        PresetEqNoncustomizable = 0x03,
        OutOfRange = 0xFF,
    }

    public enum EqPresetId : byte
    {
        Off = 0x00,
        Rock = 0x01,
        Pop = 0x02,
        Jazz = 0x03,
        Dance = 0x04,
        Edm = 0x05,
        RAndBHipHop = 0x06,
        Acoustic = 0x07,
        ReservedForFutureNo8 = 0x08,
        ReservedForFutureNo9 = 0x09,
        ReservedForFutureNo10 = 0x0A,
        ReservedForFutureNo11 = 0x0B,
        ReservedForFutureNo12 = 0x0C,
        ReservedForFutureNo13 = 0x0D,
        ReservedForFutureNo14 = 0x0E,
        ReservedForFutureNo15 = 0x0F,
        Bright = 0x10,
        Excited = 0x11,
        Mellow = 0x12,
        Relaxed = 0x13,
        Vocal = 0x14,
        Treble = 0x15,
        Bass = 0x16,
        Speech = 0x17,
        ReservedForFutureNo24 = 0x18,
        ReservedForFutureNo25 = 0x19,
        ReservedForFutureNo26 = 0x1A,
        ReservedForFutureNo27 = 0x1B,
        ReservedForFutureNo28 = 0x1C,
        ReservedForFutureNo29 = 0x1D,
        ReservedForFutureNo30 = 0x1E,
        ReservedForFutureNo31 = 0x1F,
        Custom = 0xA0,
        UserSetting1 = 0xA1,
        UserSetting2 = 0xA2,
        UserSetting3 = 0xA3,
        UserSetting4 = 0xA4,
        UserSetting5 = 0xA5,
        Unspecified = 0xFF,
    }

    public enum FunctionType : byte
    {
        NoUse = 0x00,
        BatteryLevel = 0x11,
        UpscalingIndicator = 0x12,
        CodecIndicator = 0x13,
        BleSetup = 0x14,
        LeftRightBatteryLevel = 0x15,
        LeftRightConnectionStatus = 0x17,
        CradleBatteryLevel = 0x18,
        PowerOff = 0x21,
        ConciergeData = 0x22,
        TandemKeepAlive = 0x23,
        FwUpdate = 0x30,
        PairingDeviceManagementClassicBt = 0x38,
        VoiceGuidance = 0x39,
        Vpt = 0x41,
        SoundPosition = 0x42,
        PresetEq = 0x51,
        Ebb = 0x52,
        PresetEqNoncustomizable = 0x53,
        NoiseCancelling = 0x61,
        NoiseCancellingAndAmbientSoundMode = 0x62,
        AmbientSoundMode = 0x63,
        AutoNcAsm = 0x71,
        NcOptimizer = 0x81,
        VibratorAlertNotification = 0x92,
        PlaybackController = 0xA1,
        TrainingMode = 0xB1,
        ActionLogNotifier = 0xC1,
        GeneralSetting1 = 0xD1,
        GeneralSetting2 = 0xD2,
        GeneralSetting3 = 0xD3,
        ConnectionMode = 0xE1,
        Upscaling = 0xE2,
        Vibrator = 0xF1,
        PowerSavingMode = 0xF2,
        ControlByWearing = 0xF3,
        AutoPowerOff = 0xF4,
        SmartTalkingMode = 0xF5,
        AssignableSettings = 0xF6,
    }

    public enum GuidanceCategory : byte
    {
        ChangeEarpiece = 0x00,
        WearEarphone = 0x10,
        PlayButtonOperation = 0x20,
        TouchPadOperation = 0x30,
        MainBodyOperation = 0x40,
        QuickAttention = 0x50,
        AssignableButtonSettings = 0x60,
        OutOfRange = 0xFF,
    }

    public enum LinkControlInquiredType : byte
    {
        KeepAlive = 0x00,
        OutOfRange = 0xFF,
    }

    public enum LogInquiredType : byte
    {
        NoUse = 0x00,
        ActionLogNotifier = 0x01,
        OutOfRange = 0xFF,
    }

    public enum MetaDataDisplayType : byte
    {
        NotSupport = 0x00,
        TrackAlbumArtistGenrePlayer = 0x01,
        OutOfRange = 0xFF,
    }

    public enum ModelSeries : byte
    {
        NoSeries = 0x00,
        ExtraBass = 0x10,
        Hear = 0x20,
        Premium = 0x30,
        Sports = 0x40,
        Casual = 0x50,
    }

    public enum NcAsmEffect : byte
    {
        Off = 0x00,
        On = 0x01,
        AdjustmentInProgress = 0x10,
        AdjustmentCompletion = 0x11,
        OutOfRange = 0xFF,
    }

    public enum NcAsmInquiredType : byte
    {
        NoUse = 0x00,
        NoiseCancelling = 0x01,
        NoiseCancellingAndAmbientSoundMode = 0x02,
        AmbientSoundMode = 0x03,
        OutOfRange = 0xFF,
    }

    public enum NcAsmSettingType : byte
    {
        OnOff = 0x00,
        LevelAdjustment = 0x01,
        DualSingleOff = 0x02,
    }

    public enum NcDualSingleValue : byte
    {
        Off = 0x00,
        Single = 0x01,
        Dual = 0x02,
        OutOfRange = 0xFF,
    }

    public enum NcOnOffValue : byte
    {
        Off = 0x00,
        On = 0x01,
        OutOfRange = 0xFF,
    }

    public enum NcSettingType : byte
    {
        OnOff = 0x00,
        LevelAdjustment = 0x01,
    }

    public enum NcSettingValue : byte
    {
        Off = 0x00,
        On = 0x01,
        OutOfRange = 0xFF,
    }

    public enum OptimizerControl : byte
    {
        Cancel = 0x00,
        Start = 0x01,
        OutOfRange = 0xFF,
    }

    public enum OptimizerInquiredType : byte
    {
        NoUse = 0x00,
        NcOptimizer = 0x01,
        NcMusicOptimizer = 0x02,
        OutOfRange = 0xFF,
    }

    public enum OptimizerStatus : byte
    {
        Idle = 0x00,
        InProgressOfPersonal = 0x01,
        InProgressOfBarometricPressure = 0x02,
        Optimizing = 0x10,
        OptimizerEnd = 0x11,
    }

    public enum PersonalMeasureType : byte
    {
        NotSupport = 0x00,
        Personal = 0x01,
        OutOfRange = 0xFF,
    }

    public enum PersonalValue : byte
    {
        Unmeasured = 0x00,
        Measured = 0x01,
        OutOfRange = 0xFF,
    }

    public enum PlayInquiredType : byte
    {
        NoUse = 0x00,
        PlaybackController = 0x01,
        OutOfRange = 0xFF,
    }

    public enum PlaybackControl : byte
    {
        KeyOff = 0x00,
        Pause = 0x01,
        TrackUp = 0x02,
        TrackDown = 0x03,
        GroupUp = 0x04,
        GroupDown = 0x05,
        Stop = 0x06,
        Play = 0x07,
        FastForward = 0x08,
        FastRewind = 0x09,
        OutOfRange = 0xFF,
    }

    public enum PlaybackControlType : byte
    {
        NotSupport = 0x00,
        PlayPauseTrackupTrackdown = 0x01,
        OutOfRange = 0xFF,
    }

    public enum PlaybackDetailedDataType : byte
    {
        TrackName = 0x00,
        AlbumName = 0x01,
        ArtistName = 0x02,
        GenreName = 0x03,
        PlayerName = 0x10,
        Volume = 0x20,
        OutOfRange = 0xFF,
    }

    public enum PlaybackNameStatus : byte
    {
        Unsettled = 0x00,
        Nothing = 0x01,
        Settled = 0x02,
        OutOfRange = 0xFF,
    }

    public enum PlaybackStatus : byte
    {
        Unsettled = 0x00,
        Play = 0x01,
        Pause = 0x02,
        Stop = 0x03,
        OutOfRange = 0xFF,
    }

    public enum PowerOffInquiredType : byte
    {
        FixedValue = 0x00,
        OutOfRange = 0xFF,
    }

    public enum PowerOffSettingValue : byte
    {
        NoUse = 0x00,
        UserPowerOff = 0x01,
    }

    public enum PowerSavingModeSettingType : byte
    {
        OnOff = 0x00,
    }

    public enum PowerSavingModeSettingValue : byte
    {
        Off = 0x00,
        On = 0x01,
        OutOfRange = 0xFF,
    }

    public enum SenseInquiredType : byte
    {
        NoUse = 0x00,
        AutoNcAsm = 0x01,
        OutOfRange = 0xFF,
    }

    public enum SenseSettingControl : byte
    {
        NoUse = 0x00,
        Start = 0x01,
    }

    public enum SenseTableType : byte
    {
        NoUse = 0x00,
        Type1 = 0x01,
        Type2 = 0x02,
        Type3 = 0x03,
        OutOfRange = 0xFF,
    }

    public enum SoundPositionPresetId : byte
    {
        Off = 0x00,
        FrontLeft = 0x01,
        FrontRight = 0x02,
        Front = 0x03,
        RearLeft = 0x11,
        RearRight = 0x12,
        OutOfRange = 0xFF,
    }

    public enum SoundPositionType : byte
    {
        NoUse = 0x00,
        Type1 = 0x01,
        OutOfRange = 0xFF,
    }

    public enum SpecificInformationType : byte
    {
        ClearBass = 0x01,
        DontCare = 0x00,
    }

    public enum SportsInquiredType : byte
    {
        NoUse = 0x00,
        TrainingMode = 0x01,
        OutOfRange = 0xFF,
    }

    public enum SystemInquiredType : byte
    {
        NoUse = 0x00,
        Vibrator = 0x01,
        PowerSavingMode = 0x02,
        AutoPowerOff = 0x04,
        SmartTalkingMode = 0x05,
        AssignableSettings = 0x06,
        OutOfRange = 0xFF,
    }

    public enum TrainingModeAvailableEffectType : byte
    {
        NoUse = 0x00,
        Type1 = 0x01,
        Type2 = 0x02,
        OutOfRange = 0xFF,
    }

    public enum TrainingModeExParameterType : byte
    {
        NoUse = 0x00,
        ResetSettings = 0x01,
        NcasmSettings = 0x10,
        NcasmActualEffects = 0x11,
        AsmSettings = 0x12,
        AsmActualEffects = 0x13,
        PresetEqSettings = 0x20,
        PresetEqActualEffects = 0x21,
        OutOfRange = 0xFF,
    }

    public enum UpdateInquiredType : byte
    {
        NoUse = 0x00,
        FwUpdateMode = 0x01,
        CategoryId = 0x02,
        ServiceId = 0x03,
        NationCode = 0x04,
        Language = 0x05,
        SerialNumber = 0x06,
        BleTxPower = 0x07,
        BatteryPowerThreshold = 0x08,
        UpdateMethod = 0x09,
        BatteryPowerThresholdForInterruptiongFwUpdate = 0x0A,
        UniqueIdForDeviceBinding = 0x0B,
        OutOfRange = 0xFF,
    }

    public enum UpscalingEffectStatus : byte
    {
        Off = 0x00,
        Valid = 0x01,
        Invalid = 0x02,
    }

    public enum UpscalingEffectType : byte
    {
        DseeHx = 0x00,
        Dsee = 0x01,
        DseeHxAi = 0x02,
    }

    public enum UpscalingSettingType : byte
    {
        AutoOff = 0x00,
    }

    public enum UpscalingSettingValue : byte
    {
        Off = 0x00,
        Auto = 0x01,
    }

    public enum UpscalingType : byte
    {
        DseeHx = 0x00,
        Dsee = 0x01,
        DseeHxAi = 0x02,
    }

    public enum VibrationType : byte
    {
        NoPatternSpecified = 0x00,
    }

    public enum VibratorSettingType : byte
    {
        OnOff = 0x00,
    }

    public enum VibratorSettingValue : byte
    {
        Off = 0x00,
        On = 0x01,
        OutOfRange = 0xFF,
    }

    public enum VptInquiredType : byte
    {
        NoUse = 0x00,
        Vpt = 0x01,
        SoundPosition = 0x02,
        OutOfRange = 0xFF,
    }

    public enum VptPresetId : byte
    {
        Off = 0x00,
        OutdoorFestival = 0x01,
        Arena = 0x02,
        ConcertHall = 0x03,
        Club = 0x04,
        ReservedForFutureNo5 = 0x05,
        ReservedForFutureNo6 = 0x06,
        ReservedForFutureNo7 = 0x07,
        ReservedForFutureNo8 = 0x08,
        ReservedForFutureNo9 = 0x09,
        ReservedForFutureNo10 = 0x0A,
        ReservedForFutureNo11 = 0x0B,
        ReservedForFutureNo12 = 0x0C,
        ReservedForFutureNo13 = 0x0D,
        ReservedForFutureNo14 = 0x0E,
        ReservedForFutureNo15 = 0x0F,
    }
}

namespace SCFlow.Protocol.Generated.V1.Table1.Generalsetting
{
    public enum GsInquiredType : byte
    {
        GeneralSetting1 = 0xD1,
        GeneralSetting2 = 0xD2,
        GeneralSetting3 = 0xD3,
        OutOfRange = 0xFF,
    }

    public enum GsSettingType : byte
    {
        NoUse = 0x00,
        BooleanType = 0x01,
        ListType = 0x02,
        OutOfRange = 0xFF,
    }

    public enum GsStringFormat : byte
    {
        NoUse = 0x00,
        RawName = 0x01,
        EnumName = 0x02,
        OutOfRange = 0xFF,
    }
}

namespace SCFlow.Protocol.Generated.V1.Table1.Smarttalkingmode
{
    public enum DetectionSensitivity : byte
    {
        Auto = 0x00,
        High = 0x01,
        Low = 0x02,
        OutOfRange = 0xFF,
    }

    public enum ModeOutTime : byte
    {
        Fast = 0x00,
        Mid = 0x01,
        Slow = 0x02,
        None = 0x03,
        OutOfRange = 0xFF,
    }

    public enum SmartTalkingModeDetailSettingType : byte
    {
        Type1 = 0x00,
        OutOfRange = 0xFF,
    }

    public enum SmartTalkingModeDetectionSensitivityType : byte
    {
        AutoHighLow = 0x00,
        OutOfRange = 0xFF,
    }

    public enum SmartTalkingModeEffectStatus : byte
    {
        NotActive = 0x00,
        Active = 0x01,
        OutOfRange = 0xFF,
    }

    public enum SmartTalkingModeModeOutTimeType : byte
    {
        Type1 = 0x00,
        OutOfRange = 0xFF,
    }

    public enum SmartTalkingModeParameterType : byte
    {
        NoUse = 0x00,
        ModeOnOff = 0x01,
        PreviewModeOnOff = 0x02,
    }

    public enum SmartTalkingModePreviewType : byte
    {
        NotSupport = 0x00,
        Support = 0x01,
        OutOfRange = 0xFF,
    }

    public enum SmartTalkingModeSettingType : byte
    {
        OnOff = 0x00,
        OutOfRange = 0xFF,
    }

    public enum SmartTalkingModeSettingValue : byte
    {
        Off = 0x00,
        On = 0x01,
        OutOfRange = 0xFF,
    }

    public enum SmartTalkingModeVoiceFocusType : byte
    {
        OnOff = 0x00,
        OutOfRange = 0xFF,
    }
}

namespace SCFlow.Protocol.Generated.V1.Table1.Testcommand
{
    public enum AtCommandMessageType : byte
    {
        Request = 0x01,
        Response = 0x02,
        OutOfRange = 0xFF,
    }

    public enum TargetType : byte
    {
        App = 0x00,
        HeadphonesOrTwsMaster = 0x01,
        TwsSlave = 0x02,
        OutOfRange = 0xFF,
    }

    public enum TestCommandType : byte
    {
        Atcommand = 0x05,
        OutOfRange = 0xFF,
    }
}

namespace SCFlow.Protocol.Generated.V1.Table2
{
    public enum Command : byte
    {
        PeripheralGetCapability = 0x30,
        PeripheralRetCapability = 0x31,
        PeripheralGetStatus = 0x32,
        PeripheralRetStatus = 0x33,
        PeripheralSetStatus = 0x34,
        PeripheralNtfyStatus = 0x35,
        PeripheralGetParam = 0x36,
        PeripheralRetParam = 0x37,
        PeripheralNtfyParam = 0x39,
        PeripheralSetExParam = 0x3C,
        PeripheralNtfyExParam = 0x3D,
        VoiceGuidanceGetCapability = 0x40,
        VoiceGuidanceRetCapability = 0x41,
        VoiceGuidanceGetStatus = 0x42,
        VoiceGuidanceRetStatus = 0x43,
        VoiceGuidanceSetStatus = 0x44,
        VoiceGuidanceNtfyStatus = 0x45,
        VoiceGuidanceGetParam = 0x46,
        VoiceGuidanceRetParam = 0x47,
        VoiceGuidanceSetParam = 0x48,
        VoiceGuidanceNtfyParam = 0x49,
        Unknown = 0xFF,
    }
}

namespace SCFlow.Protocol.Generated.V1.Table2.Peripheral
{
    public enum ActionType : byte
    {
        Disconnect = 0x00,
        Connect = 0x01,
        Unpair = 0x02,
    }

    public enum FileTransferInMultiConnection : byte
    {
        Possible = 0x00,
        Impossible = 0x01,
        OutOfRange = 0xFF,
    }

    public enum PeripheralBluetoothModeStatus : byte
    {
        NormalMode = 0x00,
        InquiryScanMode = 0x01,
        OutOfRange = 0xFF,
    }

    public enum PeripheralDetailDataType : byte
    {
        ConnectionControl = 0x00,
    }

    public enum PeripheralInquiredType : byte
    {
        NoUse = 0x00,
        PairingDeviceManagementClassicBt = 0x01,
    }

    public enum ResultType : byte
    {
        DisconnectionSuccess = 0x00,
        DisconnectionError = 0x01,
        DisconnectionInProgress = 0x02,
        DisconnectionBusy = 0x03,
        ConnectionSuccess = 0x10,
        ConnectionError = 0x11,
        ConnectionInProgress = 0x12,
        ConnectionBusy = 0x13,
        UnpairingSuccess = 0x20,
        UnpairingError = 0x21,
        UnpairingInProgress = 0x22,
        UnpairingBusy = 0x23,
        PairingSuccess = 0x30,
        PairingError = 0x31,
        PairingInProgress = 0x32,
        PairingBusy = 0x33,
    }
}

namespace SCFlow.Protocol.Generated.V1.Table2.Voiceguidance
{
    public enum DetailedDataType : byte
    {
        NoUse = 0x00,
        OnOff = 0x01,
        Language = 0x02,
        RequiredTime = 0x03,
        DownloadServerMethod = 0x04,
        UpdateMethod = 0x05,
    }

    public enum DownloadServerMethod : byte
    {
        NoUse = 0x00,
        Automagic = 0x01,
    }

    public enum StatusType : byte
    {
        NoUse = 0x00,
        OnOff = 0x01,
        Language = 0x02,
    }

    public enum SupportsSwitch : byte
    {
        NotSupport = 0x00,
        Support = 0x01,
        OutOfRange = 0xFF,
    }

    public enum VoiceGuidanceInquiredType : byte
    {
        NoUse = 0x00,
        VoiceGuidanceSetting = 0x01,
    }

    public enum VoiceGuidanceSettingValue : byte
    {
        Off = 0x00,
        On = 0x01,
        OutOfRange = 0xFF,
    }
}

namespace SCFlow.Protocol.Generated.V2
{
    public enum EnableDisable : byte
    {
        Enable = 0x00,
        Disable = 0x01,
        OutOfRange = 0xFF,
    }

    public enum FunctionTypeINVALID : byte
    {
        NoUse = 0x00,
    }

    public enum FunctionTypeTable1 : byte
    {
        ConciergeData = 0x10,
        ConnectionStatus = 0x11,
        CodecIndicator = 0x12,
        UpscalingIndicator = 0x13,
        BleSetup = 0x14,
        TutorialContentsSelectOnConcierge = 0x15,
        ConnectionEstablishedTime = 0x16,
        UnnecessaryAutoReconnection = 0x17,
        DeviceSpecialMode = 0x18,
        PhoneAndConnectedDeviceInfomationForClassic = 0x19,
        TandemReconnectionRequest = 0x1A,
        DisplayFwVersion = 0x1B,
        DisconnectTandemGattRequest = 0x1C,
        RestrictAppBackgroundFunctions = 0x1D,
        BatteryLevelIndicator = 0x20,
        LeftRightBatteryLevelIndicator = 0x21,
        CradleBatteryLevelIndicator = 0x22,
        PowerOff = 0x23,
        AutoPowerOff = 0x24,
        AutoPowerOffWithWearingDetection = 0x25,
        PowerSavingModeOnOff = 0x26,
        TandemKeepAlive = 0x27,
        BatteryLevelWithThreshold = 0x28,
        LrBatteryLevelWithThreshold = 0x29,
        CradleBatteryLevelWithThreshold = 0x2A,
        BatterySafeMode = 0x2B,
        CaringCharge = 0x2C,
        BtStandby = 0x2D,
        Stamina = 0x2E,
        AutomaticTouchPanelBacklightTurnOff = 0x2F,
        FwUpdateTandem = 0x30,
        FwUpdateMtkTransferWithoutDisconnection = 0x32,
        FwUpdateMtkTransferWithoutDisconnectionAutoUpdate = 0x34,
        FwUpdateMtkTransferWithRepairMode = 0x35,
        FwUpdateMtkTransferWithAcConnectionCheck = 0x36,
        FwUpdateTandemTransferUsingCommonTable = 0x37,
        FwUpdateUsingMcApp = 0x38,
        TwsSupportsA2dpLeaUniLeaBroadWithCtkd = 0x40,
        HbsSupportsA2dpLeaUniLeaBroadWithCtkd = 0x41,
        ClassicOnlyLeClassicSetting = 0x42,
        TwsSupportsLeaUniLeaBroad = 0x43,
        ChangeTandemConnectionProfileForAndroid = 0x44,
        BgmModeCantBeUsedWithLeaConnection = 0x45,
        HeadTrackerCantBeUsedWithLeaConnection = 0x46,
        PairingDeviceManagementCantBeUsedWithLeaConnection = 0x47,
        SoundArCantBeUsedWithLeaConnection = 0x48,
        AutoPlayCantBeUsedWithLeaConnection = 0x49,
        GattConnectableCantBeUsedWithLeaConnection = 0x4A,
        SoundArOptimizationCantBeUsedWithLeaConnection = 0x4B,
        QuickAccessCantBeUsedWithLeaConnection = 0x4C,
        ConnectionModeCantBeUsedWithLeaConnection = 0x4D,
        VoiceAssistantSettingsCantBeUsedWithLeaConnection = 0x4E,
        VoiceAssistantWakeWordCantBeUsedWithLeaConnection = 0x4F,
        PresetEq = 0x50,
        Ebb = 0x51,
        PresetEqNonCustomizable = 0x52,
        PresetEqAndUltMode = 0x53,
        SoundEffect = 0x54,
        CustomEq = 0x55,
        TurnKeyEq = 0x56,
        PresetEqAndErrorcode = 0x57,
        UltSoundEffectAssign = 0x58,
        CustomizableSoundEffect = 0x59,
        LrBalanceCorrection = 0x5A,
        TurnKeyEqController = 0x5B,
        PresetEqAndUltTypeBAndErrorcode = 0x5C,
        NoiseCancellingOnoff = 0x61,
        NoiseCancellingOnoffAndAmbientSoundModeOnoff = 0x62,
        NoiseCancellingDualSingleOffAndAmbientSoundModeOnoff = 0x63,
        NoiseCancellingOnoffAndAmbientSoundModeLevelAdjustment = 0x64,
        NoiseCancellingDualSingleOffAmbientSoundModeLevelAdjustment = 0x65,
        AmbientSoundModeOnoff = 0x66,
        AmbientSoundModeLevelAdjustment = 0x67,
        ModeNcAsmNoiseCancellingDualAutoAmbientSoundModeLevelAdjustment = 0x68,
        AmbientSoundControlModeSelect = 0x69,
        ModeNcAsmNoiseCancellingDualSingleAmbientSoundModeLevelAdjustment = 0x6A,
        ModeNcAsmNoiseCancellingDualAmbientSoundModeLevelAdjustment = 0x6B,
        ModeNcNcssAsmNoiseCancellingDualAmbientSoundModeLevelAdjustmentWithTestMode = 0x6C,
        ModeNcAsmNoiseCancellingDualAmbientSoundModeLevelAdjustmentNoiseAdaptation = 0x6D,
        AutoNcasm = 0x70,
        AdaptiveControlWithParameterNotification = 0x71,
        HeartRateSensorSetting = 0x72,
        HeartRateProfileSetting = 0x73,
        HeartRateSensorTest = 0x74,
        HeartRateSensorGreenLight = 0x75,
        HeartRateSensorInformation = 0x76,
        NcOptimizerPersonalBarometric = 0x80,
        NcOptimizerPersonal = 0x81,
        NcOptimizerBarometric = 0x82,
        SoundFieldOptimization = 0x83,
        TvSoundBooster = 0x84,
        FixedMessage = 0x90,
        VibratorAlertNotification = 0x91,
        FixedMessageWithLrSelection = 0x92,
        VoiceAssistantAlertNotification = 0x93,
        LeAudioAlertNotification = 0x94,
        PlaybackControllerWithCallVolumeAdjustment = 0xA1,
        PlaybackControllerWithCallVolumeAdjustmentAndMute = 0xA2,
        PlaybackControllerWithCallVolumeAdjustmentAndFunctionChange = 0xA3,
        PlaybackControllerWithFunctionChange = 0xA4,
        Sar = 0xB0,
        AutoPlay = 0xB1,
        GattConnectable = 0xB2,
        SarOptimizationCompassAccelType = 0xB3,
        HeadTrackerCompassAccelType = 0xB5,
        SarOptimizationAccelType = 0xB6,
        HeadTrackerAccelType = 0xB7,
        IntegratedAutoPlay = 0xB8,
        ActionLogNotifier = 0xC1,
        TimeSeriesOperationlogNotifier = 0xC2,
        SoundDropoutNotifier = 0xC3,
        GeneralSetting1 = 0xD1,
        GeneralSetting2 = 0xD2,
        GeneralSetting3 = 0xD3,
        GeneralSetting4 = 0xD4,
        ConnectionModeSoundQualityConnectionQuality = 0xE1,
        UpscalingAutoOff = 0xE2,
        ConnectionModeSoundQualitySoundWithLdacStatusQualityConnectionQuality = 0xE3,
        BgmModeSmallMiddleLarge = 0xE4,
        UpmixCinema = 0xE5,
        ListeningOption = 0xE6,
        ConnectionModeClassicAudioLeAudio = 0xE7,
        VoiceContents = 0xE8,
        SoundLeakageReduction = 0xE9,
        ListeningOptionAssignCustomizable = 0xEA,
        BgmModeSmallMiddleLargeAndErrorcode = 0xEB,
        UpmixSeries = 0xEC,
        UpscalingAutoOffWithStatusDisableReason = 0xED,
        Audio360UpmixOptimization = 0xEE,
        Audio360UpmixHeadtracking = 0xEF,
        VibratorOnOff = 0xF0,
        PlaybackControlByWearingRemovingHeadphoneOnOff = 0xF1,
        SmartTalkingModeType1 = 0xF2,
        AssignableSetting = 0xF3,
        VoiceAssistantSettings = 0xF4,
        VoiceAssistantWakeWordOnOff = 0xF5,
        WearingStatusDetector = 0xF6,
        EarpieceSelection = 0xF7,
        CallSettings = 0xF8,
        ResetSettings = 0xF9,
        AutoVolume = 0xFA,
        FaceTapTestMode = 0xFB,
        SmartTalkingModeType2 = 0xFC,
        QuickAccess = 0xFD,
        AssignableSettingWithLimitation = 0xFE,
        HeadGestureOnOffTraining = 0xFF,
    }

    public enum FunctionTypeTable2 : byte
    {
        AutoStandby = 0x20,
        ChargeInUse = 0x21,
        CaringChargeWithThreshold = 0x22,
        UsbSubmersion = 0x23,
        UsbOverheatDetection = 0x24,
        PairingDeviceManagementClassicBt = 0x30,
        SourceSwitchControl = 0x31,
        PairingDeviceManagementWithBluetoothClassOfDeviceClassicBt = 0x32,
        PairingDeviceManagementWithBluetoothClassOfDeviceClassicLe = 0x33,
        MusicHandOverSetting = 0x34,
        PairingDeviceManagementWithBluetoothClassOfDeviceClassicBtWithDisableReason = 0x35,
        PairingDeviceManagementWithBluetoothClassOfDeviceClassicLeWithDisableReason = 0x36,
        VoiceGuidanceSettingMtkTransferWithoutDisconnectionNotSupportLanguageSwitch = 0x40,
        VoiceGuidanceSettingMtkTransferWithoutDisconnectionSupportLanguageSwitch = 0x41,
        VoiceGuidanceSettingMtkTransferWithoutDisconnectionSupportLanguageSwitchAndVolumeAdjustment = 0x42,
        VoiceGuidanceVolumeSettingMtkFixedTo5Steps = 0x43,
        VoiceGuidanceSettingSupportLanguageSwitch = 0x44,
        VoiceGuidanceSettingOnlyOnOffSwitch = 0x45,
        VoiceGuidanceBatteryLevelVoice = 0x46,
        VoiceGuidancePowerOnOffSound = 0x47,
        VoiceGuidanceSoundEffectUltBeepOnOff = 0x48,
        SafeListeningHbs1 = 0x50,
        SafeListeningTws1 = 0x51,
        SafeListeningHbs2 = 0x52,
        SafeListeningTws2 = 0x53,
        SafeVolumeControl = 0x54,
        MaxVolumeLevelLimit = 0x55,
        LeAudioConnectionStateNotification = 0x60,
        LeAudioSwitchSupportedCompatibility = 0x61,
        LeAudioConnectionMode = 0x62,
        GetIdentityResolvingKey = 0x63,
        PasSupportsA2dpLeaUniLeaBroadWithCtkd = 0x64,
        HeartRateSensorDataForWelviCantBeUsedWithLeaConnection = 0x6E,
        LinkAutoSwitchCantBeUsedWithLeaConnection = 0x6F,
        DjControl = 0x70,
        Illumination = 0x71,
        Karaoke = 0x72,
        DjControlWithStatusDisableReason = 0x73,
        KaraokeWithStatusDisableReason = 0x74,
        LiveKaraoke = 0x75,
        AuracastReceiverAssistant = 0x76,
        AuracastReceiverAssistantCanNotBeUsedWithClassicOnly = 0x77,
        WearingStatusChecker = 0xF0,
        RepeatTapTrainingMode = 0xF1,
        QuickAccessEasySetting = 0xF2,
        AutoVolumeOptimizer = 0xF3,
        AutoVolumeWithLimitation = 0xF4,
        SonyVoiceAssistant = 0xF5,
        WearingPosition = 0xF6,
        LinkAutoSwitchForSpeaker = 0xF7,
        LinkAutoSwitchForHeadsets = 0xF8,
        MicOnOffByHeadphoneOperation = 0xF9,
        FunctionChange = 0xFA,
        UsbBrowser = 0xFB,
        LightingMode = 0xFC,
        VoiceAssistantWithSpecificSetupLinkSupport = 0xFD,
        LightingDefaultColor = 0xFE,
        WearingPositionWithoutFittingSupporter = 0xFF,
    }

    public enum OnOffSettingValue : byte
    {
        On = 0x00,
        Off = 0x01,
        OutOfRange = 0xFF,
    }

    public enum RequestResult : byte
    {
        Accepted = 0x00,
        Declined = 0x01,
        OutOfRange = 0xFF,
    }

    public enum StreamingStatus : byte
    {
        PowerOff = 0x00,
        None = 0x01,
        ViaA2dp = 0x02,
        ViaLeAudioUnicast = 0x03,
        OutOfRange = 0xFF,
    }

    public enum UnavailableReason : byte
    {
        UnavailableByLeAudioPrior = 0x00,
        Unavailable = 0x01,
        UnavailableByLeAudioSwitchOn = 0x02,
        OutOfRange = 0xFF,
    }
}

namespace SCFlow.Protocol.Generated.V2.Table1
{
    public enum Command : byte
    {
        ConnectGetProtocolInfo = 0x00,
        ConnectRetProtocolInfo = 0x01,
        ConnectGetCapabilityInfo = 0x02,
        ConnectRetCapabilityInfo = 0x03,
        ConnectGetDeviceInfo = 0x04,
        ConnectRetDeviceInfo = 0x05,
        ConnectGetSupportFunction = 0x06,
        ConnectRetSupportFunction = 0x07,
        GetTest = 0x0F,
        CommonGetCapability = 0x10,
        CommonRetCapability = 0x11,
        CommonGetStatus = 0x12,
        CommonRetStatus = 0x13,
        CommonNtfyStatus = 0x15,
        CommonSetParam = 0x18,
        CommonNtfyParam = 0x19,
        PowerGetCapability = 0x20,
        PowerRetCapability = 0x21,
        PowerGetStatus = 0x22,
        PowerRetStatus = 0x23,
        PowerSetStatus = 0x24,
        PowerNtfyStatus = 0x25,
        PowerGetParam = 0x26,
        PowerRetParam = 0x27,
        PowerSetParam = 0x28,
        PowerNtfyParam = 0x29,
        UpdtGetCapability = 0x30,
        UpdtRetCapability = 0x31,
        UpdtGetStatus = 0x32,
        UpdtRetStatus = 0x33,
        UpdtSetStatus = 0x34,
        UpdtNtfyStatus = 0x35,
        UpdtGetParam = 0x36,
        UpdtRetParam = 0x37,
        UpdtSetParam = 0x38,
        UpdtNtfyParam = 0x39,
        UpdtTransferData = 0x3E,
        UpdtNtfyMessage = 0x3F,
        LeaGetCapability = 0x40,
        LeaRetCapability = 0x41,
        LeaGetStatus = 0x42,
        LeaRetStatus = 0x43,
        LeaNtfyStatus = 0x45,
        LeaGetParam = 0x46,
        LeaRetParam = 0x47,
        LeaSetParam = 0x48,
        LeaNtfyParam = 0x49,
        LeaGetExtendedParam = 0x4A,
        LeaRetExtendedParam = 0x4B,
        LeaSetExtendedParam = 0x4C,
        LeaNtfyExtendedParam = 0x4D,
        EqebbGetCapability = 0x50,
        EqebbRetCapability = 0x51,
        EqebbGetStatus = 0x52,
        EqebbRetStatus = 0x53,
        EqebbNtfyStatus = 0x55,
        EqebbGetParam = 0x56,
        EqebbRetParam = 0x57,
        EqebbSetParam = 0x58,
        EqebbNtfyParam = 0x59,
        EqebbGetExtendedInfo = 0x5A,
        EqebbRetExtendedInfo = 0x5B,
        NcasmGetCapability = 0x60,
        NcasmRetCapability = 0x61,
        NcasmGetStatus = 0x62,
        NcasmRetStatus = 0x63,
        NcasmSetStatus = 0x64,
        NcasmNtfyStatus = 0x65,
        NcasmGetParam = 0x66,
        NcasmRetParam = 0x67,
        NcasmSetParam = 0x68,
        NcasmNtfyParam = 0x69,
        SenseGetCapability = 0x70,
        SenseRetCapability = 0x71,
        SenseGetStatus = 0x72,
        SenseRetStatus = 0x73,
        SenseSetStatus = 0x74,
        SenseNtfyStatus = 0x75,
        SenseGetParam = 0x76,
        SenseRetParam = 0x77,
        SenseSetParam = 0x78,
        SenseNtfyParam = 0x79,
        SenseGetExtInfo = 0x7A,
        SenseRetExtInfo = 0x7B,
        OptGetCapability = 0x80,
        OptRetCapability = 0x81,
        OptGetStatus = 0x82,
        OptRetStatus = 0x83,
        OptSetStatus = 0x84,
        OptNtfyStatus = 0x85,
        OptGetParam = 0x86,
        OptRetParam = 0x87,
        OptSetParam = 0x88,
        OptNtfyParam = 0x89,
        AlertGetCapability = 0x90,
        AlertRetCapability = 0x91,
        AlertGetStatus = 0x92,
        AlertRetStatus = 0x93,
        AlertSetStatus = 0x94,
        AlertNtfyStatus = 0x95,
        AlertSetParam = 0x98,
        AlertNtfyParam = 0x99,
        PlayGetCapability = 0xA0,
        PlayRetCapability = 0xA1,
        PlayGetStatus = 0xA2,
        PlayRetStatus = 0xA3,
        PlaySetStatus = 0xA4,
        PlayNtfyStatus = 0xA5,
        PlayGetParam = 0xA6,
        PlayRetParam = 0xA7,
        PlaySetParam = 0xA8,
        PlayNtfyParam = 0xA9,
        SarAutoPlayGetCapability = 0xB0,
        SarAutoPlayRetCapability = 0xB1,
        SarAutoPlayGetStatus = 0xB2,
        SarAutoPlayRetStatus = 0xB3,
        SarAutoPlayNtfyStatus = 0xB5,
        SarAutoPlayGetParam = 0xB6,
        SarAutoPlayRetParam = 0xB7,
        SarAutoPlaySetParam = 0xB8,
        SarAutoPlayNtfyParam = 0xB9,
        LogSetStatus = 0xC4,
        LogNtfyParam = 0xC9,
        GeneralSettingGetCapability = 0xD0,
        GeneralSettingRetCapability = 0xD1,
        GeneralSettingGetStatus = 0xD2,
        GeneralSettingRetStatus = 0xD3,
        GeneralSettingNtfyStatus = 0xD5,
        GeneralSettingGetParam = 0xD6,
        GeneralSettingRetParam = 0xD7,
        GeneralSettingSetParam = 0xD8,
        GeneralSettingNtnyParam = 0xD9,
        AudioGetCapability = 0xE0,
        AudioRetCapability = 0xE1,
        AudioGetStatus = 0xE2,
        AudioRetStatus = 0xE3,
        AudioSetStatus = 0xE4,
        AudioNtfyStatus = 0xE5,
        AudioGetParam = 0xE6,
        AudioRetParam = 0xE7,
        AudioSetParam = 0xE8,
        AudioNtfyParam = 0xE9,
        SystemGetCapability = 0xF0,
        SystemRetCapability = 0xF1,
        SystemGetStatus = 0xF2,
        SystemRetStatus = 0xF3,
        SystemSetStatus = 0xF4,
        SystemNtfyStatus = 0xF5,
        SystemGetParam = 0xF6,
        SystemRetParam = 0xF7,
        SystemSetParam = 0xF8,
        SystemNtfyParam = 0xF9,
        SystemGetExtParam = 0xFA,
        SystemRetExtParam = 0xFB,
        SystemSetExtParam = 0xFC,
        SystemNtfyExtParam = 0xFD,
        Unknown = 0xFF,
    }
}

namespace SCFlow.Protocol.Generated.V2.Table1.Alert
{
    public enum AlertAction : byte
    {
        Negative = 0x00,
        Positive = 0x01,
        OutOfRange = 0xFF,
    }

    public enum AlertActionType : byte
    {
        ConfirmationOnly = 0x00,
        PositiveNegative = 0x01,
        PositiveConfirmationWithReply = 0x02,
        OutOfRange = 0xFF,
    }

    public enum AlertFlexibleMessageType : byte
    {
        BatteryConsumptionIncreaseDueToSimultaneous3Settings = 0x00,
        CautionForFeaturesExclusiveToMultiPoint = 0x01,
        CautionForFeaturesExclusiveToVoiceAssistant = 0x02,
        CautionForFeaturesExclusiveToGatt = 0x03,
        CautionForFeaturesExclusiveToGattWithoutReboot = 0x04,
        CautionForFeaturesExclusiveToGattNoRightSideLimitation = 0x05,
        CautionForFeaturesExclusiveToGattWithoutRebootNoRightSideLimitation = 0x06,
        BatteryConsumptionIncreaseDueToSimultaneous3SettingsReplyConfimation = 0x07,
        CautionForFeaturesExclusiveToBgmMode = 0x08,
        CautionForFeaturesExclusiveToEq = 0x09,
        CautionForFunctionsThatAreExclusiveWithBtStandbyOff = 0x0A,
        BatteryConsumptionIncreaseDueToAllSettingActivate = 0x0B,
        DisconnectCausedByEnterPairingModeWithFollowingForLeAudioLimitation = 0x0C,
        DisconnectCausedByChangeConnectionWithFollowingForLeAudioLimitation = 0x0D,
        DisconnectCausedByChangingConnectionStandbyModeClassicOnly = 0x0E,
        DisconnectCausedByChangingConnectionStandbyModeLeAudioClassic = 0x0F,
        DisconnectCausedByEnterPairingModeWithFollowingForLeAudioLimitationSettingOnConnectionMode = 0x10,
        DisconnectCausedByChangeConnectionToLeAudioWithFollowingForLeAudioLimitation = 0x11,
        OutOfRange = 0xFF,
    }

    public enum AlertInquiredType : byte
    {
        FixedMessage = 0x00,
        VibratorAlertNotification = 0x01,
        FixedMessageWithLeftRightSelection = 0x02,
        VoiceAssistantAlertNotification = 0x03,
        AppBecomesForeground = 0x04,
        LeAudioAlertNotification = 0x05,
        FlexibleMessage = 0x06,
        OutOfRange = 0xFF,
    }

    public enum AlertLeftRightAction : byte
    {
        Negative = 0x00,
        Left = 0x01,
        Right = 0x02,
        OutOfRange = 0xFF,
    }

    public enum AlertMessageType : byte
    {
        DisconnectCausedByConnectionModeChange = 0x00,
        DisconnectCausedByChangingKeyAssign = 0x01,
        NeedDisconnectionForUpdatingFirmware = 0x02,
        GoogleAssistantIsNowAvailable = 0x03,
        DualAssignOfVoiceAssistantIsUnavailable = 0x05,
        DisconnectCausedByChangingMultipointLdacDisable = 0x06,
        DisconnectCausedByChangingMultipoint = 0x07,
        BatteryConsumptionIncreaseDueToEqAndUpscaling = 0x08,
        CautionForDualAssignmentOfPlaybackControl = 0x09,
        CautionForDisableTouchSensorPanel = 0x0A,
        CautionForDisableTouchSensorPanelAndReconnection = 0x0B,
        CautionForAbleTouchSensorPanel = 0x0C,
        CautionForAbleTouchSensorPanelAndReconnection = 0x0D,
        CautionForDisableVoiceAssistantAssignableButton = 0x0E,
        CautionForDisableVoiceAssistantAssignableSensor = 0x0F,
        CautionForDisableVoiceAssistantAndReconnectionAssignableButton = 0x10,
        CautionForDisableVoiceAssistantAndReconnectionAssignableSensor = 0x11,
        CautionForAbleVoiceAssistantAssignableButton = 0x12,
        CautionForAbleVoiceAssistantAssignableSensor = 0x13,
        CautionForAbleVoiceAssistantAndReconnectionAssignableButton = 0x14,
        CautionForAbleVoiceAssistantAndReconnectionAssignableSensor = 0x15,
        CautionForChangeVoiceAssistant = 0x16,
        CautionForChangeVoiceAssistantTouchSensorPanel = 0x17,
        CautionForChangeVoiceAssistantTouchSensorPanelMobileOrSiri = 0x18,
        ForegroundCautionNeedDisconnectionForEnablingWakeWord = 0x19,
        ForegroundCautionWakeWordIsAvailableOnlyInUseOfAlexa = 0x1A,
        CautionForNotConnectedCompassMountingSideRight = 0x1B,
        CautionForConnectionModeSoundQualityPrior = 0x1C,
        CautionForFwUpdateInProgress = 0x1D,
        CautionForDisableSarGm1 = 0x1E,
        CautionForGattDisconnectionForSar = 0x1F,
        CautionForGattToOn = 0x20,
        CantAssignMsAndGoogleAssistantAtTheSameTime = 0x21,
        CautionForGattForMs = 0x22,
        CautionForGattForQuickAccessService = 0x23,
        DisconnectCausedByGattOn = 0x24,
        DisconnectAndChangeKeyAssignCausedByGattOn = 0x25,
        DisconnectCausedByChangingKeyAssignAndChangeGattToOff = 0x26,
        DisconnectCausedByChangingVoiceAssistantAndChangeGattToOff = 0x27,
        DisconnectAndChangeVoiceAssistantToSiriCausedByGattOn = 0x28,
        CantUseLdacWhileGattIsOn = 0x29,
        CantUseLdacInSoundQualityPrior = 0x2A,
        BatteryConsumptionIncreaseDueToSoundFunction1 = 0x2B,
        DisconnectCausedByChangingConnectionStandbyModeClassicOnly = 0x2C,
        DisconnectCausedByChangingConnectionStandbyModeLeAudioClassic = 0x2D,
        DisconnectCausedByEnterPairingModeClassic = 0x2E,
        DisconnectCausedByEnterPairingModeWithFollowingForLeAudioLimitationVasConnectionMode = 0x2F,
        DisconnectCausedByChangeConnectionClassic = 0x30,
        DisconnectCausedByChangeConnectionWithFollowingForLeAudioLimitationVasConnectionMode = 0x31,
        BistoLchAssignmentAndGattActivationIsImpossible = 0x32,
        TeamsMustBeAssignedToEitherLeftOrRight = 0x33,
        DisconnectCausedByEnterPairingModeWithFollowingForLeAudioLimitationAssignableSettingsVaQaConnectionModeQa = 0x34,
        DisconnectCausedByChangeConnectionWithFollowingForLeAudioLimitationAssignableSettingsVaQaConnectionModeQa = 0x35,
        DisconnectCausedByEnterPairingModeWithFollowingForLeAudioLimitationVasConnectionModePdm = 0x36,
        DisconnectCausedByChangeConnectionWithFollowingForLeAudioLimitationVasConnectionModePdm = 0x37,
        DisconnectCausedByEnterPairingModeWithFollowingForLeAudioLimitationVasConnectionModeQa = 0x38,
        DisconnectCausedByChangeConnectionWithFollowingForLeAudioLimitationVasConnectionModeQa = 0x39,
        DisconnectCausedByEnterPairingModeWithFollowingForLeAudioLimitationVasConnectionModeQaPdm = 0x40,
        DisconnectCausedByChangeConnectionWithFollowingForLeAudioLimitationVasConnectionModeQaPdm = 0x41,
        CantUseLdacWhileGattIsOnNoRightSideLimitation = 0x50,
        CautionForChangingVoiceAssistantToSiri = 0x51,
        CautionForGattToOffCausedByChangingVoiceAssistant = 0x52,
        CautionForLdac990 = 0x53,
        CautionForGattToOnForQaEasySetting = 0x54,
        CautionForFwUpdateInProgressForQaEasySetting = 0x55,
        DisconnectCausedByGattOnForEasySetting = 0x56,
        DisconnectAndChangeKeyAssignCausedByGattOnForQaEasySetting = 0x57,
        DisconnectAndChangeVoiceAssistantToSiriCausedByGattOnForQaEasySetting = 0x58,
        CautionForAutoVolumeOptimizerToOn = 0x59,
        CautionForAutoVolumeToOnSvcIsOn = 0x5A,
        CautionForAutoVolumeToOnSvcVolumeLimitationIsOn = 0x5B,
        CautionForExclusiveEqChangingAndBgmMode = 0x5C,
        CautionForChangeKeyAssignToOtherVoiceAssistant = 0x5D,
        CautionForChangeKeyAssignToPlaybackControlL = 0x5E,
        CautionForChangeKeyAssignToPlaybackControlR = 0x5F,
        CautionForChangeKeyAssignToNcAsmQuickAccessL = 0x60,
        CautionForChangeKeyAssignToNcAsmQuickAccessR = 0x61,
        CautionForChangeKeyAssignToVoiceAssistantToNotSva = 0x62,
        CautionForCanUseGoogleHotWord = 0x63,
        CautionForCallingWhenSvaTraining = 0x64,
        CautionForChangeKeyAssignToBeEnableRepeatTap = 0x65,
        CautionForChangeKeyAssignToBeDisableRepeatTap = 0x66,
        CautionForChangeHeartRateProfileToOn = 0x67,
        CautionForChangeHeartRateSensorGreenLightToOff = 0x68,
        CautionForEnabling2DevicesConnectionWithLdac = 0x70,
        CautionForChangingToQualityPriorConnectionModeWith2DevicesConnection = 0x71,
        CautionForConnected2DevicesInBackgroundWithLdac = 0x72,
        WarningForChangingToLdac990With2DevicesConnection = 0x73,
        DisconnectCausedByChangeClassicAudioSoundQualityPriorFromLeAudio = 0x74,
        DisconnectCausedByChangeClassicAudioConnectionQualityPriorFromLeAudio = 0x75,
        DisconnectCausedByChangeClassicAudioSoundQualityPrior = 0x76,
        DisconnectCausedByChangeClassicAudioConnectionQualityPrior = 0x77,
        CautionForTvSoundBoosterSettingOn = 0x80,
        CautionForTvSoundBoosterSettingOff = 0x81,
        CautionForSettingsStaminaFromOnToOff = 0x82,
        CautionForSettingsStaminaFromOnToOffNoLightingMode = 0x83,
        CautionForSettingsStaminaFromOffToOn = 0x84,
        CautionForSettingsStaminaFromOffToOnNoLightingMode = 0x85,
        CautionForSettingsSoundEffectOnStaminaOn = 0x86,
        CautionForSettingsSoundEffectOnStaminaOnNoLighting = 0x87,
        CautionForSettingsLightingModeOnWhenStaminaOn = 0x88,
        CautionForDiablingBgmMode = 0x90,
        CautionForUsbSubmersionMonitorDuringNotCharging = 0x91,
        CautionForUsbSubmersionMonitorDuringCaseIn = 0x92,
        TurnKeyEqSuccess = 0x93,
        CautionForUsbOverheatDetectionDuringNotCharging = 0x94,
        CautionForUsbOverheatDetectionDuringCaseIn = 0x95,
        TurnKeyEqDeletionSuccess = 0x96,
        OutOfRange = 0xFF,
    }

    public enum AlertMessageTypeWithLeftRightSelection : byte
    {
        CautionForChangeVoiceAssistantAssignableButton = 0x00,
        CautionForChangeVoiceAssistantAssignableSensor = 0x01,
        CautionForChangeVoiceAssistantWithoutRebootAssignableButton = 0x02,
        CautionForChangeVoiceAssistantWithoutRebootAssignableSensor = 0x03,
        CautionForChangeVoiceAssistantWithSvaAssignableButton = 0x04,
        CautionForChangeVoiceAssistantWithSvaAssignableSensor = 0x05,
        OutOfRange = 0xFF,
    }

    public enum ConfirmationType : byte
    {
        Confirmed = 0x00,
        ConfirmedDontShowAgain = 0x01,
        OutOfRange = 0xFF,
    }

    public enum DefaultSelectedLeftRightValue : byte
    {
        Left = 0x00,
        Right = 0x01,
        OutOfRange = 0xFF,
    }

    public enum FlexibleMessageItemId : byte
    {
        Equalizer = 0x00,
        Dsee = 0x01,
        SpeakToChat = 0x02,
        AutoVolumeControl = 0x03,
        ActivateVoiceAssistantWithYourVoice = 0x04,
        Gatt = 0x05,
        Ldac = 0x06,
        SoundQualityPrior = 0x07,
        GoogleAssistant = 0x08,
        VoiceAssistant = 0x09,
        FwUpdate = 0x0A,
        MultiPoint = 0x0B,
        VoiceAssistantWakeWord = 0x0C,
        BgmMode = 0x0D,
        BatterySafeMode = 0x0E,
        HeadTracking = 0x0F,
        LeAudio = 0x10,
        ImmersiveAudio = 0x11,
        LinkAutoSwitching = 0x12,
        AutoPlayPartialFunction = 0x13,
        NoiseCancelling = 0x14,
        SoundAr = 0x15,
        VoiceUi = 0x16,
        QuickAccess = 0x17,
        ConnectionMode = 0x18,
        AutoPlay = 0x19,
        OutOfRange = 0xFF,
    }

    public enum VibrationType : byte
    {
        NoPatternSpecified = 0x00,
    }

    public enum VoiceAssistantType : byte
    {
        GoogleAssistant = 0x00,
        AmazonAlexa = 0x01,
        TencentXiaowei = 0x02,
        OutOfRange = 0xFF,
    }
}

namespace SCFlow.Protocol.Generated.V2.Table1.Audio
{
    public enum AudioExclusiveFunctionType : byte
    {
        Equalizer = 0x00,
        Dsee = 0x01,
        HeadTracker = 0x02,
        LeAudio = 0x03,
        ImmersiveAudio = 0x04,
        SarOptimization = 0x05,
        GoogleAssistant = 0x06,
        SpatialAudio = 0x07,
        BgmMode = 0x08,
        UpmixCinema = 0x09,
        SonyVoiceAssistant = 0x0A,
        TencentXiaowei = 0x0B,
        VoiceContents = 0x0C,
        SoundLeakageReduction = 0x0D,
        Bravia3dSurround = 0x0E,
        UpmixSeries = 0x0F,
        OutOfRange = 0xFF,
    }

    public enum AudioInquiredType : byte
    {
        ConnectionMode = 0x00,
        Upscaling = 0x01,
        ConnectionModeWithLdacStatus = 0x02,
        BgmMode = 0x03,
        UpmixCinema = 0x04,
        ConnectionModeClassicAudioLeAudio = 0x05,
        VoiceContents = 0x06,
        SoundLeakageReduction = 0x07,
        ListeningOptionAssignCustomizable = 0x08,
        BgmModeAndErrorcode = 0x09,
        UpmixSeries = 0x0A,
        UpscalingAutoOffWithStatusDisableReason = 0x0B,
        OutOfRange = 0xFF,
    }

    public enum LDACExclusiveFeature : byte
    {
        GattConnectable = 0x00,
        OutOfRange = 0xFF,
    }

    public enum ListeningOptionAssignCustomizableItem : byte
    {
        Standard = 0x00,
        Bgm = 0x01,
        UpmixCinema = 0x02,
        UpmixGame = 0x03,
        UpmixMusic = 0x04,
        OutOfRange = 0xFF,
    }

    public enum ListeningOptionAssignFlexibility : byte
    {
        Fixed = 0x00,
        Flexible = 0x01,
        OutOfRange = 0xFF,
    }

    public enum ListeningOptionAssignIsMandatory : byte
    {
        Mandatory = 0x00,
        NotMandatory = 0x01,
        OutOfRange = 0xFF,
    }

    public enum PreferredSoundEffect : byte
    {
        MdrUpmix = 0x00,
        Bravia3dSurround = 0x01,
        OutOfRange = 0xFF,
    }

    public enum PriorMode : byte
    {
        SoundQualityPrior = 0x00,
        ConnectionQualityPrior = 0x01,
        LowLatencyPriorBeta = 0x02,
        OutOfRange = 0xFF,
    }

    public enum RoomSize : byte
    {
        Small = 0x00,
        Middle = 0x01,
        Large = 0x02,
        OutOfRange = 0xFF,
    }

    public enum StatusErrorCodeType : byte
    {
        Calling = 0x00,
        DemoMode = 0x01,
        LeAudioConnected = 0x02,
        LeAudionMusicPlaying = 0x03,
        TandemOverGattConnected = 0x04,
        VoiceUiGoogle = 0x05,
        VoiceUiSony = 0x06,
        VoiceUiTencent = 0x07,
        UpmixCinema = 0x08,
        UpmixGame = 0x09,
        UpmixMusic = 0x0A,
        ListeningModeIsNotStandard = 0x0B,
        Other = 0xFE,
        OutOfRange = 0xFF,
    }

    public enum SwitchingStream : byte
    {
        None = 0x00,
        LeAudio = 0x01,
        ClassicAudio = 0x02,
        OutOfRange = 0xFF,
    }

    public enum UpmixItemId : byte
    {
        None = 0x00,
        Cinema = 0x01,
        Game = 0x02,
        Music = 0x03,
        OutOfRange = 0xFF,
    }

    public enum UpscalingType : byte
    {
        DseeHx = 0x00,
        Dsee = 0x01,
        DseeHxAi = 0x02,
        DseeUltimate = 0x03,
        OutOfRange = 0xFF,
    }

    public enum UpscalingTypeAutoOff : byte
    {
        Off = 0x00,
        Auto = 0x01,
        OutOfRange = 0xFF,
    }
}

namespace SCFlow.Protocol.Generated.V2.Table1.Common
{
    public enum AudioCodec : byte
    {
        Unsettled = 0x00,
        Sbc = 0x01,
        Aac = 0x02,
        Ldac = 0x10,
        AptX = 0x20,
        AptXHd = 0x21,
        Lc3 = 0x30,
        Other = 0xFF,
        OutOfRange = 0xFE,
    }

    public enum CommonConnectionStatus : byte
    {
        NotConnected = 0x00,
        Connected = 0x01,
        OutOfRange = 0xFF,
    }

    public enum CommonInquiredType : byte
    {
        Concierge = 0x00,
        ConnectionStatus = 0x01,
        AudioCodec = 0x02,
        UpscalingEffect = 0x03,
        BleSetup = 0x04,
        ConnectionEstablishedTime = 0x05,
        DeviceSpecialMode = 0x06,
        SmartPhoneAndConnectedDeviceInformation = 0x07,
        TandemReconnectionRequest = 0x08,
        DisplayFwVersion = 0x09,
        OutOfRange = 0xFF,
    }

    public enum ConnectionEstablishedTimeStatus : byte
    {
        Valid = 0x00,
        Invalid = 0x01,
        OutOfRange = 0xFF,
    }

    public enum DeviceSpecialMode : byte
    {
        Normal = 0x00,
        TwoDevicesConnectionMode = 0x01,
        StereoPair = 0x02,
        UsbDongle = 0x03,
        PartyConnect = 0x04,
        PartyChainTransmitter = 0x05,
        PartyChainReceiver = 0x06,
        AuracastTransmitter = 0x07,
        AuracastReceiver = 0x08,
        OutOfRange = 0xFF,
    }

    public enum DisplayLanguage : byte
    {
        UndefinedLanguage = 0x00,
        English = 0x01,
        French = 0x02,
        German = 0x03,
        Spanish = 0x04,
        Italian = 0x05,
        Portuguese = 0x06,
        Dutch = 0x07,
        Swedish = 0x08,
        Finnish = 0x09,
        Russian = 0x0A,
        Japanese = 0x0B,
        SimplifiedChinese = 0x0C,
        BrazilianPortuguese = 0x0D,
        TraditionalChinese = 0x0E,
        Korean = 0x0F,
        Turkish = 0x10,
        OutOfRange = 0xFF,
    }

    public enum RequestType : byte
    {
        UnderConfirmation = 0x00,
        Execute = 0x01,
        OutOfRange = 0xFF,
    }

    public enum UpscalingEffectStatus : byte
    {
        Off = 0x00,
        Valid = 0x01,
        Invalid = 0x02,
        OutOfRange = 0xFF,
    }

    public enum UpscalingEffectType : byte
    {
        DseeHx = 0x00,
        Dsee = 0x01,
        DseeHxAi = 0x02,
        DseeUltimate = 0x03,
        OutOfRange = 0xFF,
    }
}

namespace SCFlow.Protocol.Generated.V2.Table1.Connect
{
    public enum ConnectInquiredType : byte
    {
        FixedValue = 0x00,
        OutOfRange = 0xFF,
    }

    public enum DeviceInfoType : byte
    {
        ModelName = 0x01,
        FwVersion = 0x02,
        SeriesAndColorInfo = 0x03,
        InstructionGuide = 0x04,
        OutOfRange = 0xFF,
    }

    public enum GuidanceCategory : byte
    {
        ChangeEarpiece = 0x00,
        ChangeEarpieceWithEarpieceAssistant = 0x01,
        WearEarphone = 0x10,
        PlayButtonOperation = 0x20,
        TouchPadOperation = 0x30,
        FaceTapOperation = 0x31,
        MainBodyOperation = 0x40,
        FixedLeftKeyOperation = 0x41,
        FixedRightKeyOperation = 0x42,
        QuickAttention = 0x50,
        AssignableButtonSettings = 0x60,
        SpeakToChat = 0x80,
        TwsOneSideUse = 0x90,
        AutoNcOptimizer = 0xA0,
        OutOfRange = 0xFF,
    }

    public enum ModelSeries : byte
    {
        NoSeries = 0x00,
        ExtraBass = 0x10,
        UltPowerSound = 0x11,
        Hear = 0x20,
        Premium = 0x30,
        Sports = 0x40,
        Casual = 0x50,
        LinkBuds = 0x60,
        Neckband = 0x70,
        Linkpod = 0x80,
        Gaming = 0x90,
        OutOfRange = 0xFF,
    }
}

namespace SCFlow.Protocol.Generated.V2.Table1.Eqebb
{
    public enum EqBandInformationType : byte
    {
        NoInformation = 0x00,
        Hz = 0x01,
        Khz = 0x02,
        SpecificInformation = 0x10,
        HzUltTypeB = 0x21,
        KhzUltTypeB = 0x22,
    }

    public enum EqEbbInquiredType : byte
    {
        PresetEq = 0x00,
        Ebb = 0x01,
        PresetEqNoncustomizable = 0x02,
        PresetEqAndUltMode = 0x03,
        PresetEqAndErrorcode = 0x04,
        PresetEqAndUltTypeBAndErrorcode = 0x05,
        SoundEffect = 0x30,
        CustomEq = 0x31,
        TurnKeyEq = 0x32,
        CustomizableSoundEffectSelect = 0x33,
        CustomizableSoundEffectReset = 0x34,
        CustomizableSoundEffectCustom = 0x35,
        CustomizableSoundEffectExternalUpdate = 0x36,
        UltBtnSoundEffectAssign = 0x40,
        OutOfRange = 0xFF,
    }

    public enum EqPresetId : byte
    {
        Off = 0x00,
        Rock = 0x01,
        Pop = 0x02,
        Jazz = 0x03,
        Dance = 0x04,
        Edm = 0x05,
        RAndBHipHop = 0x06,
        Acoustic = 0x07,
        ReservedForFutureNo8 = 0x08,
        ReservedForFutureNo9 = 0x09,
        ReservedForFutureNo10 = 0x0A,
        ReservedForFutureNo11 = 0x0B,
        ReservedForFutureNo12 = 0x0C,
        ReservedForFutureNo13 = 0x0D,
        ReservedForFutureNo14 = 0x0E,
        ReservedForFutureNo15 = 0x0F,
        Bright = 0x10,
        Excited = 0x11,
        Mellow = 0x12,
        Relaxed = 0x13,
        Vocal = 0x14,
        Treble = 0x15,
        Bass = 0x16,
        Speech = 0x17,
        ReservedForFutureNo24 = 0x18,
        ReservedForFutureNo25 = 0x19,
        ReservedForFutureNo26 = 0x1A,
        ReservedForFutureNo27 = 0x1B,
        ReservedForFutureNo28 = 0x1C,
        ReservedForFutureNo29 = 0x1D,
        ReservedForFutureNo30 = 0x1E,
        ReservedForFutureNo31 = 0x1F,
        GamingEq = 0x20,
        Fps1 = 0x21,
        Fps2 = 0x22,
        Fps3 = 0x23,
        Heavy = 0x30,
        Clear = 0x31,
        Hard = 0x32,
        Soft = 0x33,
        Custom = 0xA0,
        UserSetting1 = 0xA1,
        UserSetting2 = 0xA2,
        UserSetting3 = 0xA3,
        UserSetting4 = 0xA4,
        UserSetting5 = 0xA5,
        ArtistCollab1 = 0xB0,
        ArtistCollab2 = 0xB1,
        ArtistCollab3 = 0xB2,
        ArtistCollab4 = 0xB3,
        ArtistCollab5 = 0xB4,
        ArtistCollab6 = 0xB5,
        ArtistCollab7 = 0xB6,
        ArtistCollab8 = 0xB7,
        ArtistCollab9 = 0xB8,
        ArtistCollab10 = 0xB9,
        ArtistCollab11 = 0xBA,
        ArtistCollab12 = 0xBB,
        Unspecified = 0xFF,
    }

    public enum EqUltModeStatus : byte
    {
        Off = 0x00,
        Ult1 = 0x01,
        Ult2 = 0x02,
        OutOfRange = 0xFF,
    }

    public enum ExclusiveFunctionId : byte
    {
        Stamina = 0x00,
        OutOfRange = 0xFF,
    }

    public enum PresetEqErrorCodeType : byte
    {
        Calling = 0x00,
        DemoMode = 0x01,
        ListeningMode = 0x02,
        Other = 0xFE,
        OutOfRange = 0xFF,
    }

    public enum SoundEffectType : byte
    {
        SoundEffectOff = 0x00,
        SoundEffectUlt = 0x01,
        SoundEffectUlt1 = 0x02,
        SoundEffectUlt2 = 0x03,
        SoundEffectCustom = 0x04,
        SoundEffectFlat = 0x05,
        SoundEffectLive = 0x06,
        SoundEffectNone = 0xFF,
        OutOfRange = 0xFE,
    }

    public enum SpecificInformationType : byte
    {
        ClearBass = 0x01,
        DontCare = 0x00,
    }

    public enum TurnKeyEqResult : byte
    {
        Success = 0x00,
        NotSupported = 0x01,
        JudgementFail = 0x02,
        OutOfRange = 0xFF,
    }
}

namespace SCFlow.Protocol.Generated.V2.Table1.Generalsetting
{
    public enum GsInquiredType : byte
    {
        GeneralSetting1 = 0xD1,
        GeneralSetting2 = 0xD2,
        GeneralSetting3 = 0xD3,
        GeneralSetting4 = 0xD4,
        OutOfRange = 0xFF,
    }

    public enum GsSettingType : byte
    {
        BooleanType = 0x00,
        ListType = 0x01,
        OutOfRange = 0xFF,
    }

    public enum GsSettingValue : byte
    {
        On = 0x00,
        Off = 0x01,
        OutOfRange = 0xFF,
    }

    public enum GsStringFormat : byte
    {
        RawName = 0x00,
        EnumName = 0x01,
        OutOfRange = 0xFF,
    }
}

namespace SCFlow.Protocol.Generated.V2.Table1.Lea
{
    public enum LEAInquiredType : byte
    {
        TwsSupportsLeaUniLeaBroad = 0x02,
        BgmModeCantBeUsedWithLeaConnection = 0xF5,
        HeadTrackerCantBeUsedWithLeaConnection = 0xF6,
        PairingDeviceManagementCantBeUsedWithLeaConnection = 0xF7,
        SoundArCantBeUsedWithLeaConnection = 0xF8,
        AutoPlayCantBeUsedWithLeaConnection = 0xF9,
        GattConnectableCantBeUsedWithLeaConnection = 0xFA,
        SoundArOptimizationCantBeUsedWithLeaConnection = 0xFB,
        QuickAccessCantBeUsedWithLeaConnection = 0xFC,
        ConnectionModeCantBeUsedWithLeaConnection = 0xFD,
        VoiceAssistantSettingsCantBeUsedWithLeaConnection = 0xFE,
        VoiceAssistantWakeWordCantBeUsedWithLeaConnection = 0xFF,
        OutOfRange = 0x0B,
    }
}

namespace SCFlow.Protocol.Generated.V2.Table1.Log
{
    public enum LogInquiredType : byte
    {
        ActionLogNotifier = 0x00,
        TimeSeriesOperationlogNotifier = 0x01,
        SoundDropoutNotifier = 0x02,
        OutOfRange = 0xFF,
    }
}

namespace SCFlow.Protocol.Generated.V2.Table1.Ncasm
{
    public enum AmbientSoundMode : byte
    {
        Normal = 0x00,
        Voice = 0x01,
        OutOfRange = 0xFF,
    }

    public enum NcAsmInquiredType : byte
    {
        NcOnOff = 0x01,
        NcOnOffAndAsmOnOff = 0x11,
        NcModeSwitchAndAsmOnOff = 0x12,
        NcOnOffAndAsmSeamless = 0x13,
        NcModeSwitchAndAsmSeamless = 0x14,
        ModeNcAsmAutoNcModeSwitchAndAsmSeamless = 0x15,
        ModeNcAsmDualSingleNcModeSwitchAndAsmSeamless = 0x16,
        ModeNcAsmDualNcModeSwitchAndAsmSeamless = 0x17,
        ModeNcNcssAsmDualNcModeSwitchAndAsmSeamless = 0x18,
        ModeNcAsmDualNcModeSwitchAndAsmSeamlessNa = 0x19,
        AsmOnOff = 0x21,
        AsmSeamless = 0x22,
        NcAmbToggle = 0x30,
        NcTestMode = 0x40,
        OutOfRange = 0xFF,
    }

    public enum NcAsmMode : byte
    {
        Nc = 0x00,
        Asm = 0x01,
        OutOfRange = 0xFF,
    }

    public enum NcAsmOnOffValue : byte
    {
        Off = 0x00,
        On = 0x01,
        OutOfRange = 0xFF,
    }

    public enum NcNcssAsmMode : byte
    {
        Nc = 0x00,
        Asm = 0x01,
        OutOfRange = 0xFF,
    }

    public enum NcTestModeOperation : byte
    {
        TestModeStart = 0x00,
        TestModeFinish = 0x01,
        OutOfRange = 0xFF,
    }

    public enum NcTestModeStatus : byte
    {
        InTestMode = 0x00,
        OutOfTestMode = 0x01,
        OutOfRange = 0xFF,
    }

    public enum NcValue : byte
    {
        Off = 0x00,
        OnSingle = 0x01,
        OnDual = 0x02,
        Auto = 0x03,
        AutoSingle = 0x04,
        AutoDual = 0x05,
        OutOfRange = 0xFF,
    }

    public enum NoiseAdaptiveMode : byte
    {
        On = 0x00,
        Off = 0x01,
        Paused = 0x02,
        OutOfRange = 0xFF,
    }

    public enum NoiseAdaptiveSensitivity : byte
    {
        Standard = 0x00,
        High = 0x01,
        Low = 0x02,
        OutOfRange = 0xFF,
    }

    public enum ValueChangeStatus : byte
    {
        UnderChanging = 0x00,
        Changed = 0x01,
        OutOfRange = 0xFF,
    }
}

namespace SCFlow.Protocol.Generated.V2.Table1.Opt
{
    public enum AdjustSynchronizationStatus : byte
    {
        Enable = 0x00,
        Disable = 0x01,
        OutOfRange = 0xFF,
    }

    public enum AdjustSynchronizationValue : byte
    {
        Msec0 = 0x00,
        Msec10 = 0x01,
        Msec20 = 0x02,
        Msec30 = 0x03,
        Msec40 = 0x04,
        Msec50 = 0x05,
        OutOfRange = 0xFF,
    }

    public enum BarometricPressure : byte
    {
        Unmeasured = 0x00,
        Measured07 = 0x07,
        Measured08 = 0x08,
        Measured09 = 0x09,
        Measured10 = 0x0A,
        OutOfRange = 0xFF,
    }

    public enum OptExclusiveFunctionType : byte
    {
        None = 0x00,
        SoundEffectCustom = 0x01,
        SoundFieldOptimization = 0x02,
        Stamina = 0x03,
        StereoPair = 0x04,
        TvSoundBooster = 0x05,
        PartyConnect = 0x06,
        Handsfree = 0x07,
        PartyChainTransmitter = 0x08,
        PartyChainReceiver = 0x09,
        AuracastTransmitter = 0x0A,
        AuracastReceiver = 0x0B,
        OutOfRange = 0xFF,
    }

    public enum OptInquiredType : byte
    {
        NcOptimizerPersonalBarometric = 0x00,
        NcOptimizerPersonal = 0x01,
        NcOptimizerBarometric = 0x02,
        SoundFieldOptimization = 0x30,
        TvSoundBooster = 0x31,
        OutOfRange = 0xFF,
    }

    public enum OptimizerControl : byte
    {
        Cancel = 0x00,
        Start = 0x01,
        OutOfRange = 0xFF,
    }

    public enum OptimizerStatus : byte
    {
        Idle = 0x00,
        InProgressOfPersonal = 0x01,
        InProgressOfBarometricPressure = 0x02,
        Optimizing = 0x10,
        OptimizerEnd = 0x11,
        OutOfRange = 0xFF,
    }

    public enum PersonalValue : byte
    {
        Unmeasured = 0x00,
        Measured = 0x01,
        OutOfRange = 0xFF,
    }
}

namespace SCFlow.Protocol.Generated.V2.Table1.Playback
{
    public enum MusicCallStatus : byte
    {
        Music = 0x00,
        Call = 0x01,
        OutOfRange = 0xFF,
    }

    public enum PlayInquiredType : byte
    {
        PlaybackControlWithCallVolumeAdjustment = 0x01,
        PlaybackControlWithCallVolumeAdjustmentAndFunctionChange = 0x02,
        PlaybackControlWithFunctionChange = 0x03,
        MusicVolume = 0x20,
        CallVolume = 0x21,
        MusicVolumeWithMute = 0x30,
        CallVolumeWithMute = 0x31,
        PlayMode = 0x40,
        OutOfRange = 0xFF,
    }

    public enum PlayMode : byte
    {
        PlayModeOff = 0x00,
        PlayFolder = 0x01,
        RepeatAll = 0x02,
        RepeatFolder = 0x03,
        RepeatTrack = 0x04,
        ShuffleAll = 0x05,
        OutOfRange = 0xFF,
    }

    public enum PlaybackControl : byte
    {
        KeyOff = 0x00,
        Pause = 0x01,
        TrackUp = 0x02,
        TrackDown = 0x03,
        GroupUp = 0x04,
        GroupDown = 0x05,
        Stop = 0x06,
        Play = 0x07,
        FastForward = 0x08,
        FastRewind = 0x09,
        OutOfRange = 0xFF,
    }

    public enum PlaybackNameStatus : byte
    {
        Unsettled = 0x00,
        Nothing = 0x01,
        Settled = 0x02,
        OutOfRange = 0xFF,
    }

    public enum PlaybackStatus : byte
    {
        Unsettled = 0x00,
        Play = 0x01,
        Pause = 0x02,
        Stop = 0x03,
        OutOfRange = 0xFF,
    }
}

namespace SCFlow.Protocol.Generated.V2.Table1.Power
{
    public enum AutoPowerOffElements : byte
    {
        PowerOffIn5Min = 0x00,
        PowerOffIn30Min = 0x01,
        PowerOffIn60Min = 0x02,
        PowerOffIn180Min = 0x03,
        PowerOffIn15Min = 0x04,
        PowerOffDisable = 0x11,
        OutOfRange = 0xFF,
    }

    public enum AutoPowerOffWearingDetectionElements : byte
    {
        PowerOffIn5Min = 0x00,
        PowerOffIn30Min = 0x01,
        PowerOffIn60Min = 0x02,
        PowerOffIn180Min = 0x03,
        PowerOffIn15Min = 0x04,
        PowerOffWhenRemovedFromEars = 0x10,
        PowerOffDisable = 0x11,
        OutOfRange = 0xFF,
    }

    public enum BatteryChargingStatus : byte
    {
        NotCharging = 0x00,
        Charging = 0x01,
        Unknown = 0x02,
        Charged = 0x03,
        OutOfRange = 0xFF,
    }

    public enum BatterySafeModeEffectStatusControl : byte
    {
        NotToChange = 0x00,
        TurnOffTheEffect = 0x01,
        OutOfRange = 0xFF,
    }

    public enum PowerInquiredType : byte
    {
        Battery = 0x00,
        LeftRightBattery = 0x01,
        CradleBattery = 0x02,
        PowerOff = 0x03,
        AutoPowerOff = 0x04,
        AutoPowerOffWearingDetection = 0x05,
        PowerSaveMode = 0x06,
        LinkControl = 0x07,
        BatteryWithThreshold = 0x08,
        LrBatteryWithThreshold = 0x09,
        CradleBatteryWithThreshold = 0x0A,
        BatterySafeMode = 0x0B,
        CaringCharge = 0x0C,
        Stamina = 0x0E,
        AutomaticTouchPanelBacklightTurnOff = 0x0F,
        OutOfRange = 0xFF,
    }

    public enum PowerOffSettingValue : byte
    {
        UserPowerOff = 0x01,
        FactoryPowerOff = 0xFF,
        OutOfRange = 0xFE,
    }
}

namespace SCFlow.Protocol.Generated.V2.Table1.Sarautoplay
{
    public enum SARAutoPlayExclusiveFunction : byte
    {
        FwUpdate = 0x00,
        OutOfRange = 0xFF,
    }

    public enum SARAutoPlayInquiredType : byte
    {
        Sar = 0x00,
        AutoPlay = 0x01,
        IntegratedAutoPlay = 0x02,
        GattConnectable = 0x10,
        SarOptimizationCompassAccelType = 0x20,
        SarOptimizationAccelType = 0x21,
        OutOfRange = 0xFF,
    }

    public enum SARAutoPlaySensorCalibrationState : byte
    {
        AccelMeasuringStart = 0x00,
        AccelMeasuringFail = 0x01,
        AccelMeasuringSuccess = 0x02,
        CompassMeasuringStart = 0x03,
        CompassMeasuringFail = 0x04,
        CompassMeasuringSuccess = 0x05,
        MeasuringFinish = 0x06,
        MeasuringInterrupted = 0x07,
        AccelMeasuringFailLRAreReversed = 0x08,
        AccelMeasuringFailSwingAngleInsufficient = 0x09,
        AccelMeasuringFailKeepTimeOfPeekOfSwingInsufficient = 0x0A,
        MeasuringInterruptedDisconnectL = 0x0B,
        MeasuringInterruptedDisconnectR = 0x0C,
        OutOfRange = 0xFF,
    }

    public enum SARAutoPlaySensorCalibrationValue : byte
    {
        Unoptimized = 0x00,
        Optimized = 0x01,
        OutOfRange = 0xFF,
    }

    public enum SARAutoPlaySupportedAutoPlayService : byte
    {
        Ms = 0x00,
        Sptf = 0x01,
        Edl = 0x02,
        OutOfRange = 0xFF,
    }

    public enum SARAutoPlaySupportedSARService : byte
    {
        LocaApp = 0x00,
        Sscp = 0x01,
        OutOfRange = 0xFF,
    }
}

namespace SCFlow.Protocol.Generated.V2.Table1.Sense
{
    public enum SenseApplicableFunction : byte
    {
        NcOnOffAndAsmOnOff = 0x00,
        NcModeSwitchAndAsmOnOff = 0x01,
        NcOnOffAndAsmSeamless = 0x02,
        NcModeSwitchAndAsmSeamless = 0x03,
        ModeNcAsmAutoNcModeSwitchAndAsmSeamless = 0x04,
        ModeNcAsmDualSingleNcModeSwitchAndAsmSeamless = 0x05,
        ModeNcAsmDualNcModeSwitchAndAsmSeamless = 0x06,
        ModeNcNcssAsmDualNcModeSwitchAndAsmSeamless = 0x07,
        ModeNcAsmDualNcModeSwitchAndAsmSeamlessNa = 0x08,
        EqPresetId = 0x10,
        SmartTalkingMode = 0x20,
        OutOfRange = 0xFF,
    }

    public enum SenseInquiredType : byte
    {
        AdaptiveControl = 0x00,
        AdaptiveControlWithParameterNotification = 0x01,
        OutOfRange = 0xFF,
    }

    public enum SenseSettingControl : byte
    {
        StartSetting = 0x00,
        EndSetting = 0x01,
        OutOfRange = 0xFF,
    }
}

namespace SCFlow.Protocol.Generated.V2.Table1.System
{
    public enum Action : byte
    {
        SingleTap = 0x00,
        DoubleTap = 0x01,
        TripleTap = 0x02,
        RepeatTap = 0x03,
        SingleTapAndHold = 0x10,
        DoubleTapAndHold = 0x11,
        LongPressThenActivate = 0x21,
        LongPressDuringActivate = 0x22,
        OutOfRange = 0xFF,
    }

    public enum CallSettingsCallingStatus : byte
    {
        InCalling = 0x00,
        OutOfCalling = 0x01,
        OutOfRange = 0xFF,
    }

    public enum CallSettingsModeOperation : byte
    {
        ModeStart = 0x00,
        ModeFinish = 0x01,
        OutOfRange = 0xFF,
    }

    public enum CallSettingsSettingModeStatus : byte
    {
        ModeOut = 0x00,
        ModeIn = 0x01,
        OutOfRange = 0xFF,
    }

    public enum CallSettingsTestSoundControl : byte
    {
        Start = 0x00,
        OutOfRange = 0xFF,
    }

    public enum CallSettingsTestSoundControlAck : byte
    {
        Ack = 0x00,
        OutOfRange = 0xFF,
    }

    public enum CallSettingsTestSoundStatus : byte
    {
        TestSoundEnabled = 0x00,
        TestSoundDisabled = 0x01,
        OutOfRange = 0xFF,
    }

    public enum DetectSensitivity : byte
    {
        Auto = 0x00,
        High = 0x01,
        Low = 0x02,
        OutOfRange = 0xFF,
    }

    public enum EarpieceFittingDetectionModeResultCode : byte
    {
        NoError = 0x00,
        ForcefullyChangedFromAccByGeneralError = 0x01,
        OutOfRange = 0xFF,
    }

    public enum EarpieceFittingDetectionModeStatus : byte
    {
        ModeOut = 0x00,
        ModeIn = 0x01,
        OutOfRange = 0xFF,
    }

    public enum EarpieceFittingDetectionOperation : byte
    {
        DetectionStart = 0x00,
        DetectionCancel = 0x01,
        DetectionStartForceful = 0x02,
        OutOfRange = 0xFF,
    }

    public enum EarpieceFittingDetectionOperationErrorCode : byte
    {
        NoError = 0x00,
        LeftConnectionError = 0x01,
        RightConnectionError = 0x02,
        FunctionUnavailableError = 0x03,
        LeftFittingError = 0x04,
        RightFittingError = 0x05,
        BothFittingError = 0x06,
        MeasuringError = 0x07,
        OutOfRange = 0xFF,
    }

    public enum EarpieceFittingDetectionOperationStatus : byte
    {
        DetectionIsNotStarted = 0x00,
        DetectionStarted = 0x01,
        DetectionCompletedSuccessfully = 0x02,
        DetectionCompletedUnsuccessfully = 0x03,
        OutOfRange = 0xFF,
    }

    public enum EarpieceFittingDetectionResult : byte
    {
        Good = 0x00,
        Poor = 0x01,
        OutOfRange = 0xFF,
    }

    public enum EarpieceSeries : byte
    {
        Other = 0x00,
        Polyurethane = 0x01,
        Hybrid = 0x02,
        SoftFittingForLinkbudsFit = 0x03,
        OutOfRange = 0xFE,
        NotDetermined = 0xFF,
    }

    public enum EarpieceSize : byte
    {
        Ss = 0x00,
        S = 0x01,
        M = 0x02,
        L = 0x03,
        Ll = 0x04,
        OutOfRange = 0xFE,
        NotDetermined = 0xFF,
    }

    public enum FaceTapAction : byte
    {
        DoubleTap = 0x00,
        TripleTap = 0x01,
        OutOfRange = 0xFF,
    }

    public enum FaceTapKey : byte
    {
        LeftSideKey = 0x00,
        RightSideKey = 0x01,
        OutOfRange = 0xFF,
    }

    public enum FaceTapTestModeOperation : byte
    {
        TestModeStart = 0x00,
        TestModeFinish = 0x01,
        OutOfRange = 0x99,
    }

    public enum FaceTapTestModeStatus : byte
    {
        InTestMode = 0x00,
        OutOfTestMode = 0x01,
        OutOfRange = 0xFF,
    }

    public enum Function : byte
    {
        NoFunction = 0x00,
        NcAsmOff = 0x01,
        NcAsm = 0x02,
        NcOff = 0x03,
        AsmOff = 0x04,
        QuickAttention = 0x10,
        NcOptimizer = 0x11,
        PlayPause = 0x20,
        NextTrack = 0x21,
        PrevTrack = 0x22,
        VolumeUp = 0x23,
        VolumeDown = 0x24,
        VoiceRecognition = 0x30,
        GetYourNotification = 0x31,
        TalkToGoogleAssistant = 0x32,
        StopGoogleAssistant = 0x33,
        VoiceInputCancel = 0x34,
        TalkToTencentXiaowei = 0x35,
        CancelVoiceRecognition = 0x36,
        VoiceInputAmazonAlexa = 0x37,
        CancelAmazonAlexa = 0x38,
        CancelTencentXiaowei = 0x39,
        NextTrackStopGeminiLive = 0x3A,
        PrevTrackStopGeminiLive = 0x3B,
        LaunchMlp = 0x40,
        TalkToYourMlp = 0x41,
        SptfOneTouch = 0x42,
        QuickAccess1 = 0x43,
        QuickAccess2 = 0x44,
        TalkToTencentXiaoweiCancel = 0x45,
        QMscOneTouch = 0x46,
        Teams = 0x47,
        TeamsVoiceSkills = 0x48,
        NcNcssAsmOff = 0x50,
        NcNcssAsm = 0x51,
        NcNcssOff = 0x52,
        NcssAsmOff = 0x53,
        NcNcss = 0x54,
        NcssAsm = 0x55,
        NcssOff = 0x56,
        AmbSetting = 0x57,
        StandardVoiceSound = 0x58,
        ListeningMode = 0x59,
        MicMute = 0x70,
        GameUp = 0x71,
        ChatUp = 0x72,
        OutOfRange = 0xFF,
    }

    public enum HeadGestureAction : byte
    {
        Nod = 0x00,
        Swing = 0x01,
        OutOfRange = 0xFF,
    }

    public enum HeadGestureTrainingModeStatus : byte
    {
        InTestMode = 0x00,
        OutOfTestMode = 0x01,
        OutOfRange = 0xFF,
    }

    public enum Key : byte
    {
        LeftSide = 0x00,
        RightSide = 0x01,
        Custom = 0x02,
        C = 0x03,
        NcAmbKey = 0x04,
        NcAmbientKey = 0x05,
        OutOfRange = 0xFF,
    }

    public enum LimitationType : byte
    {
        NoDescription = 0x00,
        CantUseVoiceAssistantPresetWhileLeAudioConnection = 0x01,
        CantUseVoiceAssistantFunctionUnderPlaybackControlWhileLeAudioConnection = 0x02,
        OutOfRange = 0xFF,
    }

    public enum ModeOutTime : byte
    {
        Fast = 0x00,
        Mid = 0x01,
        Slow = 0x02,
        None = 0x03,
        OutOfRange = 0xFF,
    }

    public enum Preset : byte
    {
        AmbientSoundControl = 0x00,
        VolumeControl = 0x10,
        PlaybackControl = 0x20,
        TrackControl = 0x21,
        PlaybackControlVoiceAssistantLimitation = 0x22,
        VoiceRecognition = 0x30,
        GoogleAssist = 0x31,
        AmazonAlexa = 0x32,
        TencentXiaowei = 0x33,
        Ms = 0x34,
        AmbientSoundControlQuickAccess = 0x35,
        QuickAccess = 0x36,
        TencentXiaoweiQMsc = 0x37,
        Teams = 0x38,
        GoogleAssistantWithAvailableOnlyOnBtClassicConnectionCaution = 0x39,
        AmazonAlexaWithAvailableOnlyOnBtClassicConnectionCaution = 0x40,
        TencentXiaoweiWithAvailableOnlyOnBtClassicConnectionCaution = 0x41,
        QuickAccessWithAvailableOnlyOnBtClassicConnectionCaution = 0x42,
        AmbientSoundControlQuickAccessWithAvailableOnlyOnBtClassicConnectionCaution = 0x43,
        TencentXiaoweiQMscWithAvailableOnlyOnBtClassicConnectionCaution = 0x44,
        AmbientSoundControlMic = 0x45,
        ListeningModeQuickAccess = 0x46,
        AmbientSoundControlListeningMode = 0x47,
        ChatMix = 0x70,
        Custom1 = 0x71,
        Custom2 = 0x72,
        NoFunction = 0xFF,
        OutOfRange = 0xFE,
    }

    public enum QuickAccessExtendedParamId : byte
    {
        SongTitle = 0x00,
        ArtistName = 0x01,
        PlaybackStatus = 0x02,
        OutOfRange = 0xFF,
    }

    public enum QuickAccessExtendedParamType : byte
    {
        Enum = 0x00,
        RawData = 0x01,
        OutOfRange = 0xFF,
    }

    public enum QuickAccessKey : byte
    {
        LRKey = 0x00,
        NcAmbKey = 0x01,
        FixedQuickAccessKey = 0x02,
        OutOfRange = 0xFF,
    }

    public enum ResetResult : byte
    {
        Success = 0x00,
        ErrorConnectionLeft = 0x01,
        ErrorConnectionRight = 0x02,
        OutOfRange = 0xFF,
    }

    public enum ResetType : byte
    {
        SettingsOnly = 0x00,
        FactoryReset = 0x01,
        OutOfRange = 0xFF,
    }

    public enum SmartTalkingModeEffectStatus : byte
    {
        NotActive = 0x00,
        Active = 0x01,
        OutOfRange = 0xFF,
    }

    public enum SmartTalkingModePreviewType : byte
    {
        NotSupport = 0x00,
        Support = 0x01,
        OutOfRange = 0x7F,
    }

    public enum SystemInquiredType : byte
    {
        Vibrator = 0x00,
        SmartTalkingModeType1 = 0x02,
        AssignableSettings = 0x03,
        VoiceAssistantSettings = 0x04,
        WearingStatusDetector = 0x06,
        EarpieceSelection = 0x07,
        CallSettings = 0x08,
        ResetSettings = 0x09,
        AutoVolume = 0x0A,
        FaceTapTestMode = 0x0B,
        SmartTalkingModeType2 = 0x0C,
        QuickAccess = 0x0D,
        AssignableSettingsWithLimitation = 0x0E,
        HeadGestureOnOff = 0x0F,
        HeadGestureTraining = 0x10,
        OutOfRange = 0xFF,
    }

    public enum TrainingModeOperation : byte
    {
        TrainingModeStart = 0x00,
        TrainingModeFinish = 0x01,
        OutOfRange = 0xFF,
    }

    public enum Type : byte
    {
        TouchSensor = 0x00,
        Button = 0x01,
        FaceTap = 0x02,
        OutOfRange = 0xFF,
    }

    public enum VoiceAssistant : byte
    {
        VoiceRecognition = 0x30,
        GoogleAssistant = 0x31,
        AmazonAlexa = 0x32,
        TencentXiaowei = 0x33,
        SonyVoiceAssistant = 0x34,
        VoiceAssistantEnabledInOtherDevice = 0x3F,
        OutOfRange = 0xFE,
        NoFunction = 0xFF,
    }

    public enum VoiceAssistantKeyType : byte
    {
        FixedButton = 0x00,
        TouchSensorControlPanel = 0x01,
        AssignableButton = 0x02,
        AssignableSensor = 0x03,
        OutOfRange = 0xFF,
    }
}

namespace SCFlow.Protocol.Generated.V2.Table1.Updt
{
    public enum MacType : byte
    {
        None = 0x00,
        Md5 = 0x01,
        Sha1 = 0x02,
        OutOfRange = 0xFF,
    }

    public enum MessageType : byte
    {
        NoUse = 0x00,
        FwUpdateCompleted = 0x01,
        OutOfRange = 0xFF,
    }

    public enum TandemFotaResult : byte
    {
        Ok = 0x00,
        ErrorOtherThanSpecificError = 0x01,
        ErrorIllegalState = 0x02,
        ErrorIllegalArguments = 0x03,
        ErrorNoNeedOfDataTransfer = 0x04,
        ErrorFirmwareTransferIncompleted = 0x05,
        ErrorNeedPowerCableConnectedAndEnoughBattery = 0x06,
        ErrorTemperatureIsTooHigh = 0x07,
        OutOfRange = 0xFF,
    }

    public enum TandemFotaStatus : byte
    {
        Invalid = 0x00,
        Idle = 0x01,
        NotReady = 0x02,
        DataReceiving = 0x03,
        Updating = 0x04,
        OutOfRange = 0xFF,
    }

    public enum Topology : byte
    {
        SingleSpeaker = 0x00,
        Tws = 0x01,
        OutOfRange = 0xFF,
    }

    public enum UpdtInquiredType : byte
    {
        FwUpdateMtkTransferWoDisconnection = 0x02,
        FwUpdateMtkTransferWoDisconnectionAutoUpdate = 0x04,
        FwUpdateMtkTransferWithRepairMode = 0x05,
        FwUpdateMtkTransferWithAcConnectionCheck = 0x06,
        FwUpdateUsingMcApp = 0x07,
        FwUpdateTandemPart1 = 0x10,
        FwUpdateTandemPart2 = 0x11,
        FwUpdateTandemPart3 = 0x12,
        FwUpdateTandemPart4 = 0x13,
        OutOfRange = 0xFF,
    }
}

namespace SCFlow.Protocol.Generated.V2.Table2
{
    public enum Command : byte
    {
        ConnectGetSupportFunction = 0x06,
        ConnectRetSupportFunction = 0x07,
        PowerGetCapability = 0x20,
        PowerRetCapability = 0x21,
        PowerGetStatus = 0x22,
        PowerRetStatus = 0x23,
        PowerSetStatus = 0x24,
        PowerNtfyStatus = 0x25,
        PowerGetParam = 0x26,
        PowerRetParam = 0x27,
        PowerSetParam = 0x28,
        PowerNtfyParam = 0x29,
        PeriGetCapability = 0x30,
        PeriRetCapability = 0x31,
        PeriGetStatus = 0x32,
        PeriRetStatus = 0x33,
        PeriSetStatus = 0x34,
        PeriNtfyStatus = 0x35,
        PeriGetParam = 0x36,
        PeriRetParam = 0x37,
        PeriSetParam = 0x38,
        PeriNtfyParam = 0x39,
        PeriSetExtendedParam = 0x3C,
        PeriNtfyExtendedParam = 0x3D,
        VoiceGuidanceGetCapability = 0x40,
        VoiceGuidanceRetCapability = 0x41,
        VoiceGuidanceGetStatus = 0x42,
        VoiceGuidanceRetStatus = 0x43,
        VoiceGuidanceSetStatus = 0x44,
        VoiceGuidanceNtfyStatus = 0x45,
        VoiceGuidanceGetParam = 0x46,
        VoiceGuidanceRetParam = 0x47,
        VoiceGuidanceSetParam = 0x48,
        VoiceGuidanceNtfyParam = 0x49,
        VoiceGuidanceGetExtendedParam = 0x4A,
        VoiceGuidanceRetExtendedParam = 0x4B,
        SafeListeningGetCapability = 0x50,
        SafeListeningRetCapability = 0x51,
        SafeListeningGetStatus = 0x52,
        SafeListeningRetStatus = 0x53,
        SafeListeningSetStatus = 0x54,
        SafeListeningNtfyStatus = 0x55,
        SafeListeningGetParam = 0x56,
        SafeListeningRetParam = 0x57,
        SafeListeningSetParam = 0x58,
        SafeListeningNtfyParam = 0x59,
        SafeListeningGetExtendedParam = 0x5A,
        SafeListeningRetExtendedParam = 0x5B,
        LeaGetCapability = 0x60,
        LeaRetCapability = 0x61,
        LeaGetStatus = 0x62,
        LeaRetStatus = 0x63,
        LeaNtfyStatus = 0x65,
        LeaGetParam = 0x66,
        LeaRetParam = 0x67,
        LeaSetParam = 0x68,
        LeaNtfyParam = 0x69,
        PartyGetCapability = 0x70,
        PartyRetCapability = 0x71,
        PartyGetStatus = 0x72,
        PartyRetStatus = 0x73,
        PartySetStatus = 0x74,
        PartyNtfyStatus = 0x75,
        PartyGetParam = 0x76,
        PartyRetParam = 0x77,
        PartySetParam = 0x78,
        PartyNtfyParam = 0x79,
        PartySetExtendedParam = 0x7C,
        PartyNtfyExtendedParam = 0x7D,
        SystemGetCapability = 0xF0,
        SystemRetCapability = 0xF1,
        SystemGetStatus = 0xF2,
        SystemRetStatus = 0xF3,
        SystemSetStatus = 0xF4,
        SystemNtfyStatus = 0xF5,
        SystemGetParam = 0xF6,
        SystemRetParam = 0xF7,
        SystemSetParam = 0xF8,
        SystemNtfyParam = 0xF9,
        SystemGetExtendedParam = 0xFA,
        SystemRetExtendedParam = 0xFB,
        SystemSetExtendedParam = 0xFC,
        SystemNtfyExtendedParam = 0xFD,
        Unknown = 0xFF,
    }
}

namespace SCFlow.Protocol.Generated.V2.Table2.Connect
{
    public enum ConnectInquiredType : byte
    {
        FixedValue = 0x00,
        OutOfRange = 0xFF,
    }
}

namespace SCFlow.Protocol.Generated.V2.Table2.Lea
{
    public enum ConnectionMode : byte
    {
        HighReliability = 0x00,
        LowLatency = 0x01,
        LowLatencyWithEqRestriction = 0x02,
        OutOfRange = 0xFF,
    }

    public enum ConnectionResult : byte
    {
        Success = 0x00,
        ErrorConnectionLeft = 0x01,
        ErrorConnectionRight = 0x02,
        OutOfRange = 0xFF,
    }

    public enum LEAInquiredType : byte
    {
        LeAudioConnectionModeWithBtReconnection = 0x02,
        LinkAutoSwitchCantBeUsedWithLeaConnection = 0xFE,
        OutOfRange = 0xFF,
    }
}

namespace SCFlow.Protocol.Generated.V2.Table2.Party
{
    public enum ColorElement : byte
    {
        RgbFullColor = 0x00,
        OutOfRange = 0xFF,
    }

    public enum DjControlEffectItem : byte
    {
        DjOff = 0x00,
        Isolator = 0x01,
        Flanger = 0x02,
        SamplerDrums = 0x03,
        SamplerAudience = 0x04,
        SamplerPhaser = 0x05,
        SamplerRhyzm = 0x06,
        SamplerScratch = 0x07,
        SamplerVoice = 0x08,
        SamplerReggaehorn = 0x09,
        SamplerRobot = 0x0A,
        CustomEq = 0x0B,
        SamplerDrumRoll = 0x0C,
        SamplerExplosion = 0x0D,
        SamplerClap = 0x0E,
        SamplerDrums7Sounds = 0x0F,
        OutOfRange = 0xFF,
    }

    public enum IlluminationItem : byte
    {
        Reset = 0x00,
        PartyFlash = 0x01,
        CustomColor = 0x02,
        OutOfRange = 0xFF,
    }

    public enum KaraokeItem : byte
    {
        EchoSlider4Steps = 0x00,
        KeyControlSlider13Steps = 0x01,
        VocalFaderOffGuideVocalFaderOn = 0x02,
        VoiceChangerOffDoubleTrackingMunchkinMouseRadio = 0x03,
        Sampler = 0x04,
        Scoring = 0x05,
        BassSlider11Steps = 0x06,
        HighSlider11Steps = 0x07,
        TrebleSlider11Steps = 0x07,
        OutOfRange = 0xFF,
    }

    public enum KaraokeItemsSamplersStatus : byte
    {
        Enable = 0x00,
        Disable = 0x01,
        EnableExceptToVoice = 0x02,
        OutOfRange = 0xFF,
    }

    public enum MicPluggedStatus : byte
    {
        PlugIn = 0x00,
        Unplug = 0x01,
        OutOfRange = 0xFF,
    }

    public enum PalettePattern : byte
    {
        ColorSelectableFromAllDirections = 0x00,
        ColorSelectableOnHorizontallyParameterAdjustableOnVerticallyWithAllColorSelection = 0x01,
        OutOfRange = 0xFF,
    }

    public enum PartyInquiredType : byte
    {
        DjControl = 0x00,
        Illumination = 0x01,
        Karaoke = 0x02,
        DjControlWithStatusDisableReason = 0x03,
        KaraokeWithStatusDisableReason = 0x04,
        LiveKaraoke = 0x05,
        OutOfRange = 0xFF,
    }

    public enum SamplerItem : byte
    {
        KaraokeHandclap = 0x00,
        VoiceLetsGo = 0x01,
        Reggaehorn = 0x02,
        VoiceComeOn = 0x03,
        OutOfRange = 0xFF,
    }

    public enum ScoringStatus : byte
    {
        Stop = 0x00,
        Start = 0x01,
        Wait = 0x02,
        OutOfRange = 0xFF,
    }

    public enum StatusDisableReason : byte
    {
        TvSoundBooster = 0x00,
        DemoMode = 0x01,
        Speaking = 0x02,
        OutOfRange = 0xFF,
    }

    public enum TouchPadOperation : byte
    {
        DownControlStart = 0x00,
        UpControlStop = 0x01,
        Move = 0x02,
        OutOfRange = 0xFF,
    }

    public enum VocalSetting : byte
    {
        FaderOff = 0x00,
        GuideVocal = 0x01,
        FaderOn = 0x02,
        OutOfRange = 0xFF,
    }

    public enum VoiceChangerItem : byte
    {
        Off = 0x00,
        DoubleTracking = 0x01,
        Munchkin = 0x02,
        Mouse = 0x03,
        Radio = 0x04,
        OutOfRange = 0xFF,
    }
}

namespace SCFlow.Protocol.Generated.V2.Table2.Peripheral
{
    public enum ConnectivityActionType : byte
    {
        Disconnect = 0x00,
        Connect = 0x01,
        Unpair = 0x02,
        OutOfRange = 0xFF,
    }

    public enum FileTransferInMultiConnection : byte
    {
        Possible = 0x00,
        Impossible = 0x01,
        OutOfRange = 0xFF,
    }

    public enum PeripheralBluetoothMode : byte
    {
        NormalMode = 0x00,
        InquiryScanMode = 0x01,
        OutOfRange = 0xFF,
    }

    public enum PeripheralInquiredType : byte
    {
        PairingDeviceManagementClassicBt = 0x00,
        SourceSwitchControl = 0x01,
        PairingDeviceManagementWithBluetoothClassOfDevice = 0x02,
        MusicHandOverSetting = 0x03,
        OutOfRange = 0xFF,
    }

    public enum PeripheralResult : byte
    {
        DisconnectionSuccess = 0x00,
        DisconnectionError = 0x01,
        DisconnectionInProgress = 0x02,
        DisconnectionBusy = 0x03,
        ConnectionSuccess = 0x10,
        ConnectionError = 0x11,
        ConnectionInProgress = 0x12,
        ConnectionBusy = 0x13,
        UnpairingSuccess = 0x20,
        UnpairingError = 0x21,
        UnpairingInProgress = 0x22,
        UnpairingBusy = 0x23,
        PairingSuccess = 0x30,
        PairingError = 0x31,
        PairingInProgress = 0x32,
        PairingBusy = 0x33,
        OutOfRange = 0xFF,
    }

    public enum SourceSwitchControlResult : byte
    {
        Success = 0x00,
        Fail = 0x01,
        FailCalling = 0x02,
        FailA2dpNotConnect = 0x03,
        FailGivePriorityToVoiceAssistant = 0x04,
        OutOfRange = 0xFF,
    }
}

namespace SCFlow.Protocol.Generated.V2.Table2.Power
{
    public enum AutoStandbyCandidateElement : byte
    {
        AutoStandbyIn15Min = 0x00,
        OutOfRange = 0xFF,
    }

    public enum MonitoringCapability : byte
    {
        MonitorDuringNotCharging = 0x00,
        MonitorDuringCaseIn = 0x01,
        OutOfRange = 0xFF,
    }

    public enum NoticeForBatteryNecessity : byte
    {
        Necessary = 0x00,
        Unnecessary = 0x01,
        OutOfRange = 0xFF,
    }

    public enum PowerInquiredType : byte
    {
        AutoStandby = 0x00,
        CaringChargeWithThreshold = 0x01,
        UsbSubmersion = 0x02,
        OutOfRange = 0xFF,
    }

    public enum UsbSubmersionStatus : byte
    {
        UsbIsSubmerged = 0x00,
        UsbIsNotSubmerged = 0x01,
        OutOfRange = 0xFF,
    }
}

namespace SCFlow.Protocol.Generated.V2.Table2.Safelistening.Type
{
    public enum LimitPattern : byte
    {
        ClosedMdr = 0x00,
        OpenAirMdr = 0x01,
        OutOfRange = 0xFF,
    }

    public enum SafeListeningErrorCause : byte
    {
        NotPlaying = 0x00,
        InCall = 0x01,
        Detached = 0x02,
        OutOfRange = 0xFF,
    }

    public enum SafeListeningInquiredType : byte
    {
        SafeListeningHbs1 = 0x00,
        SafeListeningTws1 = 0x01,
        SafeListeningHbs2 = 0x02,
        SafeListeningTws2 = 0x03,
        SafeVolumeControl = 0x04,
        MaxVolLvLimit = 0x05,
        OutOfRange = 0xFF,
    }

    public enum SafeListeningLogDataStatus : byte
    {
        Disconnected = 0x00,
        Sending = 0x01,
        Completed = 0x02,
        NotSending = 0x03,
        Error = 0x04,
        OutOfRange = 0xFF,
    }

    public enum SafeListeningTargetType : byte
    {
        Hbs = 0x00,
        TwsL = 0x01,
        TwsR = 0x02,
        OutOfRange = 0xFF,
    }

    public enum SafeListeningWHOStandardLevel : byte
    {
        Normal = 0x00,
        Sensitive = 0x01,
        OutOfRange = 0xFF,
    }
}

namespace SCFlow.Protocol.Generated.V2.Table2.System
{
    public enum DataContinue : byte
    {
        NotContinueData = 0x00,
        HasContinueData = 0x01,
        OutOfRange = 0xFF,
    }

    public enum EarphoneShape : byte
    {
        CanalType = 0x00,
        OpenRingDriver = 0x01,
        OutOfRange = 0xFF,
    }

    public enum ExclusiveFunctionId : byte
    {
        Stamina = 0x00,
        OutOfRange = 0xFF,
    }

    public enum JudgmentModeOperation : byte
    {
        JudgmentStart = 0x00,
    }

    public enum LightingColorType : byte
    {
        MultiColor = 0x00,
        White = 0x01,
        CustomColor = 0x02,
        OutOfRange = 0xFF,
    }

    public enum LightingMode : byte
    {
        LightOff = 0x00,
        Delightful = 0x01,
        Rave = 0x02,
        Chill = 0x03,
        Strobe = 0x04,
        Gradation = 0x05,
        PartyAllFlashing = 0x07,
        PartyRandom = 0x08,
        PartyCircle = 0x09,
        Beat = 0x0A,
        Wave = 0x0B,
        Mellow = 0x0C,
        Hot = 0x0D,
        Cool = 0x0E,
        Cute = 0x0F,
        Fresh = 0x10,
        CalmDaylight = 0x11,
        OutOfRange = 0xFF,
    }

    public enum LimitationType : byte
    {
        InSafeVolumeLimitation = 0x00,
        OutOfRange = 0xFF,
    }

    public enum LinkAutoSwitchAction : byte
    {
        Register = 0x00,
        Unregister = 0x01,
        OutOfRange = 0xFF,
    }

    public enum PlaybackFunction : byte
    {
        AudioIn = 0x00,
        Usb = 0x01,
        BtAudio = 0x02,
        Optical = 0x03,
        Rca = 0x04,
        Xlr = 0x05,
        UsbC = 0x06,
        OutOfRange = 0xFF,
    }

    public enum QuickAccessEasySettingResult : byte
    {
        Ok = 0x00,
        Canceled = 0x01,
        OutOfRange = 0xFF,
    }

    public enum RepeatTapAction : byte
    {
        ModeIn = 0x00,
        ModeOut = 0x01,
        OutOfRange = 0xFF,
    }

    public enum RepeatTapTrainingModeOperation : byte
    {
        TrainingModeStart = 0x00,
        TrainingModeFinish = 0x01,
        OutOfRange = 0xFF,
    }

    public enum RepeatTapTrainingModeStatus : byte
    {
        InTrainingMode = 0x00,
        OutOfTrainingMode = 0x01,
        OutOfRange = 0xFF,
    }

    public enum ResultCodeValue : byte
    {
        Ok = 0x00,
        Ng = 0x01,
        OutOfRange = 0xFF,
    }

    public enum SVADetectType : byte
    {
        None = 0x00,
        WakeWord = 0x01,
        Command = 0x02,
        OutOfRange = 0xFF,
    }

    public enum SystemInquiredType : byte
    {
        WearingStatusChecker = 0x00,
        RepeatTapTrainingMode = 0x01,
        QuickAccessEasySetting = 0x02,
        AutoVolumeOptimizer = 0x03,
        AutoVolumeWithLimitation = 0x04,
        SonyVoiceAssistantSettingMtkTransferSupportLanguageSwitch = 0x05,
        SonyVoiceAssistantCommand = 0x06,
        WearingDeviceInformation = 0x07,
        WearingPositionJudgmentBySensor = 0x08,
        LinkAutoSwitchForSpeaker = 0x09,
        LinkAutoSwitchForHeadsets = 0x0A,
        FunctionChange = 0x0C,
        UsbBrowser = 0x0D,
        LightingMode = 0x0E,
        VoiceAssistantWithSpecificSetupLinkSupport = 0x0F,
        LightingDefaultColorColorType = 0x10,
        LightingDefaultColorCustomColor = 0x11,
        OutOfRange = 0xFF,
    }

    public enum UsbBrowserCommand : byte
    {
        BrowseDirectories = 0x00,
        BrowseFiles = 0x01,
        PlayItem = 0x02,
        OutOfRange = 0xFF,
    }

    public enum UsbInformationType : byte
    {
        Size = 0x00,
        Directory = 0x01,
        File = 0x02,
        DirectoryStatus = 0x03,
        CurrentDirectoryStatus = 0x04,
        OutOfRange = 0xFF,
    }

    public enum UsbLayerStatus : byte
    {
        SomeItemIsPlaying = 0x00,
        SomeItemIsSelected = 0x01,
        NotSelected = 0x02,
        OutOfRange = 0xFF,
    }

    public enum WearingPositionOperationStatus : byte
    {
        JudgmentCompletedSuccessfully = 0x00,
        JudgmentCompletedUnsuccessfully = 0x01,
        OutOfRange = 0xFF,
    }

    public enum WearingPositionResultCode : byte
    {
        None = 0x00,
        Unknown = 0x01,
        FrontAndBack = 0x02,
        UpAndDown = 0x03,
        LeftAndRight = 0x04,
        RightAngleTilt = 0x05,
        OutOfRange = 0xFF,
    }

    public enum WearingStatusCode : byte
    {
        Normal = 0x00,
        Illegal = 0x01,
        LeftSideNotWear = 0x02,
        RightSideNotWear = 0x03,
        BothNotWear = 0x04,
        OutOfRange = 0xFF,
    }
}

namespace SCFlow.Protocol.Generated.V2.Table2.Voiceguidance
{
    public enum VoiceGuidanceInquiredType : byte
    {
        MtkTransferWoDisconnectionNotSupportLanguageSwitch = 0x00,
        MtkTransferWoDisconnectionSupportLanguageSwitch = 0x01,
        SupportLanguageSwitch = 0x02,
        OnlyOnOffSetting = 0x03,
        Volume = 0x20,
        VolumeSettingFixedTo5Steps = 0x21,
        BatteryLvVoice = 0x30,
        PowerOnoffSound = 0x31,
        SoundeffectUltBeepOnoff = 0x32,
        OutOfRange = 0xFF,
    }

    public enum VoiceGuidanceLanguage : byte
    {
        UndefinedLanguage = 0x00,
        English = 0x01,
        French = 0x02,
        German = 0x03,
        Spanish = 0x04,
        Italian = 0x05,
        Portuguese = 0x06,
        Dutch = 0x07,
        Swedish = 0x08,
        Finnish = 0x09,
        Russian = 0x0A,
        Japanese = 0x0B,
        BrazilianPortuguese = 0x0D,
        Korean = 0x0F,
        Turkish = 0x10,
        Chinese = 0xF0,
        OutOfRange = 0xFF,
    }

    public enum VoiceGuidanceStatusType : byte
    {
        OnOff = 0x00,
        Language = 0x01,
        OutOfRange = 0xFF,
    }

    public enum VoiceGuidanceSupportsSwitch : byte
    {
        NotSupport = 0x00,
        Support = 0x01,
        OutOfRange = 0xFF,
    }
}
