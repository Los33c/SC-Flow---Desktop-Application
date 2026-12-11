using SCFlow.Protocol.Transport;
using FT1 = SCFlow.Protocol.Generated.V2.FunctionTypeTable1;

namespace SCFlow.Protocol.Device.V2;

public sealed partial class V2Headset
{
    private const byte PowerGetCap = 0x20, PowerRetCap = 0x21, PowerGetStatus = 0x22, PowerRetStatus = 0x23,
        PowerSetStatus = 0x24, PowerNtfyStatus = 0x25, PowerGetParam = 0x26, PowerRetParam = 0x27,
        PowerSetParam = 0x28, PowerNtfyParam = 0x29;
    private const byte SysGetCap = 0xF0, SysRetCap = 0xF1, SysGetStatus = 0xF2, SysRetStatus = 0xF3, SysNtfyStatus = 0xF5,
        SysGetParam = 0xF6, SysRetParam = 0xF7, SysSetParam = 0xF8, SysNtfyParam = 0xF9,
        SysGetExt = 0xFA, SysRetExt = 0xFB, SysSetExt = 0xFC, SysNtfyExt = 0xFD;

    private const byte On = 0x00, Off = 0x01;

    private async Task InitBatteryAsync(CancellationToken ct)
    {
        if (Has1(FT1.BatteryLevelIndicator)) _batteryTypes.Add(0x00);
        else if (Has1(FT1.BatteryLevelWithThreshold)) _batteryTypes.Add(0x08);
        if (Has1(FT1.LeftRightBatteryLevelIndicator)) _batteryTypes.Add(0x01);
        else if (Has1(FT1.LrBatteryLevelWithThreshold)) _batteryTypes.Add(0x09);
        if (Has1(FT1.CradleBatteryLevelIndicator)) _batteryTypes.Add(0x02);
        else if (Has1(FT1.CradleBatteryLevelWithThreshold)) _batteryTypes.Add(0x0A);
        await RefreshBatteryAsync(ct);
    }

    private async Task RefreshBatteryAsync(CancellationToken ct)
    {
        foreach (var t in _batteryTypes)
            if (await Q1([PowerGetStatus, t], PowerRetStatus, ct) is { } p) ApplyBattery(p);
    }

    private void ApplyBattery(byte[] p)
    {
        if (p.Length < 4) return;
        var b = Battery ?? new BatteryState(null, null, null, null);
        static BatteryLevel L(byte lvl, byte chg) => new(Math.Min((int)lvl, 100), chg == 0x01);
        b = p[1] switch
        {
            0x00 or 0x08 => b with { Single = L(p[2], p[3]) },
            0x01 or 0x09 when p.Length >= 6 => b with { Left = L(p[2], p[3]), Right = L(p[4], p[5]) },
            0x02 or 0x0A => b with { Case = L(p[2], p[3]) },
            _ => b,
        };
        Battery = b;
        RaiseChanged(nameof(Battery));
    }

    private async Task InitPowerAsync(CancellationToken ct)
    {
        const string cat = "Power";
        CanPowerOff = Has1(FT1.PowerOff);

        if (Has1(FT1.AutoPowerOffWithWearingDetection)) await AddAutoPowerOffAsync(0x05, ct);
        else if (Has1(FT1.AutoPowerOff)) await AddAutoPowerOffAsync(0x04, ct);

        if (Has1(FT1.PowerSavingModeOnOff)) await AddPowerToggleAsync(0x06, "Power saving mode", cat, ct);
        if (Has1(FT1.CaringCharge)) await AddPowerToggleAsync(0x0C, "Battery care (caring charge)", cat, ct);
        if (Has1(FT1.BtStandby)) await AddPowerToggleAsync(0x0D, "Bluetooth standby", cat, ct);
        if (Has1(FT1.Stamina)) await AddPowerToggleAsync(0x0E, "Stamina mode", cat, ct);
        if (Has1(FT1.AutomaticTouchPanelBacklightTurnOff)) await AddPowerToggleAsync(0x0F, "Turn off touch panel backlight automatically", cat, ct);
        if (Has1(FT1.BatterySafeMode))
        {
            var t = new ToggleSetting("pow:11", "Battery safe mode", cat,
                (on, c) => Session.SendAsync(DataType.DataMdr, [PowerSetParam, 0x0B, on ? On : Off, 0x00], c));
            if (await Q1([PowerGetParam, 0x0B], PowerRetParam, ct) is { Length: >= 3 } p) t.Value = p[2] == On;
            Toggles.Add(t);
        }
    }

    private static string AutoOffLabel(byte v) => v switch
    {
        0x00 => "After 5 minutes", 0x04 => "After 15 minutes", 0x01 => "After 30 minutes", 0x02 => "After 1 hour",
        0x03 => "After 3 hours", 0x10 => "When taken off", 0x11 => "Never", _ => $"Option 0x{v:X2}",
    };

    private async Task AddAutoPowerOffAsync(byte type, CancellationToken ct)
    {
        var opts = new List<Choice>();
        if (await Q1([PowerGetCap, type], PowerRetCap, ct) is { Length: >= 3 } cap)
            for (int i = 0; i < cap[2] && 3 + i < cap.Length; i++) opts.Add(new Choice(cap[3 + i], AutoOffLabel(cap[3 + i])));
        if (opts.Count == 0) opts = [new(0x00, AutoOffLabel(0)), new(0x01, AutoOffLabel(1)), new(0x02, AutoOffLabel(2)), new(0x03, AutoOffLabel(3)), new(0x11, AutoOffLabel(0x11))];
        if (!opts.Any(o => o.Value == 0x11)) opts.Add(new Choice(0x11, AutoOffLabel(0x11)));

        byte lastTime = opts.FirstOrDefault(o => o.Value is not (0x10 or 0x11))?.Value ?? 0x00;
        ChoiceSetting? choice = null;
        choice = new ChoiceSetting($"pow:{type}", "Automatic power off", "Power", opts, (v, c) =>
        {
            if (v is not (0x10 or 0x11)) lastTime = v;
            return Session.SendAsync(DataType.DataMdr, [PowerSetParam, type, v, lastTime], c);
        });
        if (await Q1([PowerGetParam, type], PowerRetParam, ct) is { Length: >= 4 } p)
        {
            choice.Value = p[2];
            if (p[3] is not (0x10 or 0x11)) lastTime = p[3];
        }
        Choices.Add(choice);
    }

    private async Task AddPowerToggleAsync(byte type, string title, string cat, CancellationToken ct)
    {
        var t = new ToggleSetting($"pow:{type}", title, cat,
            (on, c) => Session.SendAsync(DataType.DataMdr, [PowerSetParam, type, on ? On : Off], c));
        if (await Q1([PowerGetParam, type], PowerRetParam, ct) is { Length: >= 3 } p) t.Value = p[2] == On;
        if (await Q1([PowerGetStatus, type], PowerRetStatus, ct) is { Length: >= 3 } s) t.Enabled = s[2] == 0x00;
        Toggles.Add(t);
    }

    public override Task PowerOffAsync(CancellationToken ct = default)
    {
        if (!CanPowerOff) throw new NotSupportedException("This headset can't be turned off remotely.");
        return Session.SendAsync(DataType.DataMdr, [PowerSetStatus, 0x03, 0x01], ct);
    }

    private async Task InitSystemAsync(CancellationToken ct)
    {
        const string cat = "Controls";
        if (Has1(FT1.SmartTalkingModeType2)) await AddSpeakToChatAsync(0x0C, ct);
        else if (Has1(FT1.SmartTalkingModeType1)) await AddSpeakToChatAsync(0x02, ct);

        if (Has1(FT1.PlaybackControlByWearingRemovingHeadphoneOnOff))
            await AddSystemToggleAsync(0x01, "Pause music when headphones are taken off", cat, ct);
        if (Has1(FT1.VoiceAssistantWakeWordOnOff))
            await AddSystemToggleAsync(0x05, "Activate voice assistant with your voice (wake word)", cat, ct);
        if (Has1(FT1.AutoVolume))
            await AddSystemToggleAsync(0x0A, "Automatic volume adjustment", "Sound", ct);
        if (Has1(FT1.HeadGestureOnOffTraining))
            await AddSystemToggleAsync(0x0F, "Head gestures (nod / shake to answer calls)", cat, ct);
        if (Has1(FT1.VibratorOnOff))
            await AddSystemToggleAsync(0x00, "Vibration", cat, ct);

        if (Has1(FT1.VoiceAssistantSettings)) await AddVoiceAssistantAsync(ct);
        if (Has1(FT1.AssignableSettingWithLimitation)) await AddAssignableAsync(0x0E, ct);
        else if (Has1(FT1.AssignableSetting)) await AddAssignableAsync(0x03, ct);
        if (Has1(FT1.EarpieceSelection)) await AddEarpieceSelectionAsync(ct);
    }

    private async Task AddSystemToggleAsync(byte type, string title, string cat, CancellationToken ct)
    {
        var t = new ToggleSetting($"sys:{type}", title, cat,
            (on, c) => Session.SendAsync(DataType.DataMdr, [SysSetParam, type, on ? On : Off], c));
        if (await Q1([SysGetParam, type], SysRetParam, ct) is { Length: >= 3 } p) t.Value = p[2] == On;
        if (await Q1([SysGetStatus, type], SysRetStatus, ct) is { Length: >= 3 } s) t.Enabled = s[2] == 0x00;
        Toggles.Add(t);
    }

    private async Task AddSpeakToChatAsync(byte type, CancellationToken ct)
    {
        const string cat = "Speak-to-Chat";
        byte preview = Off;
        var t = new ToggleSetting($"sys:{type}", "Speak-to-Chat (pause music when you talk)", cat,
            (on, c) => Session.SendAsync(DataType.DataMdr, [SysSetParam, type, on ? On : Off, preview], c));
        if (await Q1([SysGetParam, type], SysRetParam, ct) is { Length: >= 4 } p) { t.Value = p[2] == On; preview = p[3]; }
        if (await Q1([SysGetStatus, type], SysRetStatus, ct) is { Length: >= 3 } s) t.Enabled = s[2] == 0x00;
        Toggles.Add(t);

        if (await Q1([SysGetExt, type], SysRetExt, ct) is not { } ext || ext.Length < 4) return;
        byte sens = ext[2];
        byte voice = type == 0x02 && ext.Length >= 5 ? ext[3] : Off;
        byte outTime = type == 0x02 && ext.Length >= 5 ? ext[4] : ext[3];

        byte[] Build() => type == 0x02 ? [SysSetExt, type, sens, voice, outTime] : [SysSetExt, type, sens, outTime];

        var sensChoice = new ChoiceSetting($"sysx:{type}:sens", "Speak-to-Chat voice detection sensitivity", cat,
            [new(0x00, "Auto"), new(0x01, "High"), new(0x02, "Low")],
            (v, c) => { sens = v; return Session.SendAsync(DataType.DataMdr, Build(), c); }) { Value = sens };
        var outChoice = new ChoiceSetting($"sysx:{type}:out", "Speak-to-Chat: resume music after", cat,
            [new(0x00, "Short (about 5 s)"), new(0x01, "Standard (about 15 s)"), new(0x02, "Long (about 30 s)"), new(0x03, "Don't end automatically")],
            (v, c) => { outTime = v; return Session.SendAsync(DataType.DataMdr, Build(), c); }) { Value = outTime };
        Choices.Add(sensChoice);
        Choices.Add(outChoice);
        if (type == 0x02)
        {
            var vf = new ToggleSetting($"sysx:{type}:voice", "Speak-to-Chat: voice focus", cat,
                (on, c) => { voice = on ? On : Off; return Session.SendAsync(DataType.DataMdr, Build(), c); }) { Value = voice == On };
            Toggles.Add(vf);
        }
    }

    private static string VoiceAssistantLabel(byte v) => v switch
    {
        0x30 => "Phone's voice assistant", 0x31 => "Google Assistant", 0x32 => "Amazon Alexa", 0x33 => "Tencent Xiaowei",
        0x34 => "Sony voice assistant", 0x3F => "Enabled on another device", 0xFF => "None", _ => $"0x{v:X2}",
    };

    private async Task AddVoiceAssistantAsync(CancellationToken ct)
    {
        if (await Q1([SysGetCap, 0x04], SysRetCap, ct) is not { Length: >= 4 } cap) return;
        var opts = new List<Choice>();
        for (int i = 0; i < cap[3] && 4 + i < cap.Length; i++) opts.Add(new Choice(cap[4 + i], VoiceAssistantLabel(cap[4 + i])));
        if (opts.Count < 2) return;
        var choice = new ChoiceSetting("sys:4", "Voice assistant", "Controls", opts,
            (v, c) => Session.SendAsync(DataType.DataMdr, [SysSetParam, 0x04, v], c));
        if (await Q1([SysGetParam, 0x04], SysRetParam, ct) is { Length: >= 3 } p) choice.Value = p[2];
        Choices.Add(choice);
    }

    private static string KeyLabel(byte key, byte keyType) =>
        (key switch { 0x00 => "Left", 0x01 => "Right", 0x02 => "Custom", 0x03 => "C", 0x04 or 0x05 => "NC/AMB", _ => $"Key {key}" })
        + (keyType switch { 0x00 => " touch sensor", 0x01 => " button", 0x02 => " face tap", _ => "" });

    private static string PresetLabel(byte p) => p switch
    {
        0x00 => "Ambient sound control", 0x10 => "Volume control", 0x20 => "Playback control", 0x21 => "Track control",
        0x22 => "Playback control", 0x30 => "Voice assistant (phone)", 0x31 => "Google Assistant", 0x32 => "Amazon Alexa",
        0x33 => "Tencent Xiaowei", 0x34 => "Microsoft", 0x35 => "Ambient sound control + Quick Access", 0x36 => "Quick Access",
        0x37 => "Tencent Xiaowei Q MSC", 0x38 => "Microsoft Teams", 0x39 => "Google Assistant", 0x40 => "Amazon Alexa",
        0x41 => "Tencent Xiaowei", 0x42 => "Quick Access", 0x43 => "Ambient sound control + Quick Access", 0x44 => "Tencent Xiaowei Q MSC",
        0x45 => "Ambient sound control + mic", 0x46 => "Listening mode + Quick Access", 0x47 => "Ambient sound control + listening mode",
        0x70 => "Chat mix", 0x71 => "Custom 1", 0x72 => "Custom 2", 0xFF => "Not assigned", _ => $"Preset 0x{p:X2}",
    };

    private async Task AddAssignableAsync(byte type, CancellationToken ct)
    {
        if (await Q1([SysGetCap, type], SysRetCap, ct) is not { } cap) return;
        var r = new PayloadReader(cap, 2);
        if (type == 0x0E) r.U8();
        int keys = r.U8();
        var keyOptions = new List<(string Label, List<Choice> Presets)>();
        for (int k = 0; k < keys; k++)
        {
            byte key = r.U8(), keyType = r.U8();
            r.U8();
            int presetCount = r.U8();
            var presets = new List<Choice>();
            for (int i = 0; i < presetCount; i++)
            {
                byte preset = r.U8();
                int fixedActions = r.U8(), customActions = r.U8();
                r.Bytes(fixedActions * 2);
                for (int a = 0; a < customActions; a++) { r.U8(); r.U8(); r.Bytes(r.U8()); }
                presets.Add(new Choice(preset, PresetLabel(preset)));
            }
            keyOptions.Add((KeyLabel(key, keyType), presets));
        }

        var current = new byte[keys];
        if (await Q1([SysGetParam, type], SysRetParam, ct) is { } p && p.Length >= 3 + keys)
            Array.Copy(p, 3, current, 0, keys);

        for (int k = 0; k < keys; k++)
        {
            int index = k;
            var choice = new ChoiceSetting($"sys:{type}:{k}", $"{keyOptions[k].Label} function", "Touch & button customization",
                keyOptions[k].Presets, (v, c) =>
                {
                    current[index] = v;
                    return Session.SendAsync(DataType.DataMdr, [SysSetParam, type, (byte)keys, .. current], c);
                }) { Value = current[k] };
            Choices.Add(choice);
        }
        if (await Q1([SysGetStatus, type], SysRetStatus, ct) is { } st && st.Length >= 3 + keys)
            for (int k = 0; k < keys; k++)
                if (Choices.Find(c => c.Key == $"sys:{type}:{k}") is { } c) c.Enabled = st[3 + k] == 0x00;
    }

    private async Task AddEarpieceSelectionAsync(CancellationToken ct)
    {
        if (await Q1([SysGetCap, 0x07], SysRetCap, ct) is not { Length: >= 3 } cap) return;
        var opts = new List<Choice>();
        for (int i = 0; i < cap[2] && 3 + i < cap.Length; i++)
            opts.Add(new Choice(cap[3 + i], cap[3 + i] switch
            {
                0x00 => "Other", 0x01 => "Polyurethane foam", 0x02 => "Hybrid silicone", 0x03 => "Soft fitting (LinkBuds Fit)", _ => $"0x{cap[3 + i]:X2}",
            }));
        if (opts.Count < 2) return;
        var choice = new ChoiceSetting("sys:7", "Earbud tips in use", "Fit", opts,
            (v, c) => Session.SendAsync(DataType.DataMdr, [SysSetParam, 0x07, v], c));
        if (await Q1([SysGetParam, 0x07], SysRetParam, ct) is { Length: >= 3 } p) choice.Value = p[2];
        Choices.Add(choice);
    }

    partial void OnTable1OtherCore(byte[] p, ref bool handled)
    {
        switch (p[0])
        {
            case PowerNtfyStatus or PowerRetStatus when p[1] is 0x00 or 0x01 or 0x02 or 0x08 or 0x09 or 0x0A:
                ApplyBattery(p); handled = true; break;
            case PowerNtfyParam when p.Length >= 3:
                if (p[1] is 0x04 or 0x05 && Choices.Find(c => c.Key == $"pow:{p[1]}") is { } apo) { apo.Value = p[2]; RaiseChanged(apo.Key); }
                else if (Toggles.Find(t => t.Key == $"pow:{p[1]}") is { } t) { t.Value = p[2] == On; RaiseChanged(t.Key); }
                handled = true; break;
            case PowerNtfyStatus when p.Length >= 3:
                SetEnabled($"pow:{p[1]}", p[2] == 0x00); handled = true; break;
            case SysNtfyParam when p.Length >= 3:
                if (Toggles.Find(t => t.Key == $"sys:{p[1]}") is { } st) { st.Value = p[2] == On; RaiseChanged(st.Key); }
                else if (Choices.Find(c => c.Key == $"sys:{p[1]}") is { } sc) { sc.Value = p[2]; RaiseChanged(sc.Key); }
                else if (p[1] is 0x03 or 0x0E)
                    for (int k = 0; 3 + k < p.Length; k++)
                        if (Choices.Find(c => c.Key == $"sys:{p[1]}:{k}") is { } kc) { kc.Value = p[3 + k]; RaiseChanged(kc.Key); }
                handled = true; break;
            case SysNtfyStatus when p.Length >= 3:
                SetEnabled($"sys:{p[1]}", p[2] == 0x00); handled = true; break;
        }
    }

    private void SetEnabled(string key, bool enabled)
    {
        if (Toggles.Find(t => t.Key == key) is { } t) { t.Enabled = enabled; RaiseChanged(key); }
        if (Choices.Find(c => c.Key == key) is { } c) { c.Enabled = enabled; RaiseChanged(key); }
    }

    partial void OnTable2Core(byte[] p, ref bool handled) => OnTable2Features(p);
}
