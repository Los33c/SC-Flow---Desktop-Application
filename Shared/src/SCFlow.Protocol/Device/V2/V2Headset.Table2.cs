using SCFlow.Protocol.Transport;
using FT2 = SCFlow.Protocol.Generated.V2.FunctionTypeTable2;

namespace SCFlow.Protocol.Device.V2;

public sealed partial class V2Headset
{
    private const byte T2PowerGetParam = 0x26, T2PowerRetParam = 0x27, T2PowerSetParam = 0x28, T2PowerNtfyParam = 0x29;
    private const byte PeriGetParam = 0x36, PeriRetParam = 0x37, PeriSetParam = 0x38, PeriNtfyParam = 0x39;
    private const byte VgGetCap = 0x40, VgRetCap = 0x41, VgGetParam = 0x46, VgRetParam = 0x47, VgSetParam = 0x48, VgNtfyParam = 0x49;

    private byte _vgType = 0xFF;

    private async Task InitTable2Async(CancellationToken ct)
    {
        if (_fn2.Count == 0) return;

        if (Has2(FT2.AutoStandby)) await AddT2Toggle("t2pow:0", "Auto standby", "Power", T2PowerGetParam, T2PowerRetParam, T2PowerSetParam, 0x00, ct);
        if (Has2(FT2.CaringChargeWithThreshold)) await AddT2Toggle("t2pow:1", "Battery care (limit charge)", "Power", T2PowerGetParam, T2PowerRetParam, T2PowerSetParam, 0x01, ct);

        if (Has2(FT2.SourceSwitchControl)) await AddT2Toggle("peri:1", "Switch audio source automatically", "Connections", PeriGetParam, PeriRetParam, PeriSetParam, 0x01, ct);
        if (Has2(FT2.MusicHandOverSetting)) await AddT2Toggle("peri:3", "Music hand-over between devices", "Connections", PeriGetParam, PeriRetParam, PeriSetParam, 0x03, ct);
        _canPair = Has2(FT2.PairingDeviceManagementClassicBt) || Has2(FT2.PairingDeviceManagementWithBluetoothClassOfDeviceClassicBt) ||
                   Has2(FT2.PairingDeviceManagementWithBluetoothClassOfDeviceClassicBtWithDisableReason) ||
                   Has2(FT2.PairingDeviceManagementWithBluetoothClassOfDeviceClassicLeWithDisableReason);

        _vgType =
            Has2(FT2.VoiceGuidanceSettingSupportLanguageSwitch) ? (byte)0x02 :
            Has2(FT2.VoiceGuidanceSettingMtkTransferWithoutDisconnectionSupportLanguageSwitch) ||
            Has2(FT2.VoiceGuidanceSettingMtkTransferWithoutDisconnectionSupportLanguageSwitchAndVolumeAdjustment) ? (byte)0x01 :
            Has2(FT2.VoiceGuidanceSettingMtkTransferWithoutDisconnectionNotSupportLanguageSwitch) ? (byte)0x00 :
            Has2(FT2.VoiceGuidanceSettingOnlyOnOffSwitch) ? (byte)0x03 : (byte)0xFF;
        if (_vgType != 0xFF)
            await AddT2Toggle($"vg:{_vgType}", "Voice guidance (spoken notifications)", "Voice guidance", VgGetParam, VgRetParam, VgSetParam, _vgType, ct);

        if (Has2(FT2.VoiceGuidanceSettingMtkTransferWithoutDisconnectionSupportLanguageSwitchAndVolumeAdjustment) ||
            Has2(FT2.VoiceGuidanceVolumeSettingMtkFixedTo5Steps))
        {
            byte volType = Has2(FT2.VoiceGuidanceVolumeSettingMtkFixedTo5Steps) ? (byte)0x21 : (byte)0x20;
            var choice = new ChoiceSetting($"vg:{volType}", "Voice guidance volume", "Voice guidance",
                [new(0xFE, "−2"), new(0xFF, "−1"), new(0x00, "0"), new(0x01, "+1"), new(0x02, "+2")],
                (v, c) => Session.SendAsync(DataType.DataMdrNo2, [VgSetParam, volType, v, 0x01], c));
            if (await Q2([VgGetParam, volType], VgRetParam, ct) is { Length: >= 3 } p) choice.Value = p[2];
            Choices.Add(choice);
        }
        if (Has2(FT2.VoiceGuidanceBatteryLevelVoice)) await AddT2Toggle("vg:48", "Announce battery level", "Voice guidance", VgGetParam, VgRetParam, VgSetParam, 0x30, ct);
        if (Has2(FT2.VoiceGuidancePowerOnOffSound)) await AddT2Toggle("vg:49", "Power on/off sound", "Voice guidance", VgGetParam, VgRetParam, VgSetParam, 0x31, ct);
        if (Has2(FT2.VoiceGuidanceSoundEffectUltBeepOnOff)) await AddT2Toggle("vg:50", "ULT button beep", "Voice guidance", VgGetParam, VgRetParam, VgSetParam, 0x32, ct);
    }

    private async Task AddT2Toggle(string key, string title, string cat, byte get, byte ret, byte set, byte type, CancellationToken ct)
    {
        var t = new ToggleSetting(key, title, cat, (on, c) => Session.SendAsync(DataType.DataMdrNo2, [set, type, on ? On : Off], c));
        if (await Q2([get, type], ret, ct) is { Length: >= 3 } p) t.Value = p[2] == On;
        Toggles.Add(t);
    }

    private bool _canPair;
    public override bool CanEnterPairingMode => _canPair;

    public override Task EnterPairingModeAsync(CancellationToken ct = default) =>
        Session.SendAsync(DataType.DataMdrNo2,
            V2Table2Codec.SetPeriPairingMode(_t2xPeriType == V2Table2Codec.PeriClassicCodReason ? V2Table2Codec.PeriClassicCodReason : (byte)0x00, true), ct);

    private void OnTable2Features(byte[] p)
    {
        if (p.Length < 3) return;
        string? key = p[0] switch
        {
            T2PowerNtfyParam => $"t2pow:{p[1]}",
            PeriNtfyParam when p[1] is 0x01 or 0x03 => $"peri:{p[1]}",
            VgNtfyParam => $"vg:{p[1]}",
            _ => null,
        };
        if (key == null) return;
        if (Toggles.Find(t => t.Key == key) is { } tog) { tog.Value = p[2] == On; RaiseChanged(key); }
        else if (Choices.Find(c => c.Key == key) is { } ch) { ch.Value = p[2]; RaiseChanged(key); }
    }
}
