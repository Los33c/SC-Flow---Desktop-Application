using SCFlow.Protocol.Transport;
using FT = SCFlow.Protocol.Generated.V1.Table1.FunctionType;

namespace SCFlow.Protocol.Device.V1;

public sealed partial class V1Headset(MdrSession session) : Headset(session)
{
    public override ProtocolGeneration Generation => ProtocolGeneration.V1;

    private readonly HashSet<byte> _fn = new();
    private readonly List<byte> _batteryTypes = new();
    private int _assignableKeys;

    private bool Has(FT f) => _fn.Contains((byte)f);

    public string Codec { get; private set; } = "";

    public override async Task InitializeAsync(CancellationToken ct = default)
    {
        var proto = await Q1([0x00, 0x00], 0x01, ct) ?? throw new IOException("Headset did not answer the protocol handshake.");
        uint version = proto.Length >= 4 ? (uint)((proto[2] << 8) | proto[3]) : 0;
        Trace($"Protocol v1, version 0x{version:X4}");

        string uniqueId = "";
        if (await Q1([0x02, 0x00], 0x03, ct) is { Length: >= 4 } cap) uniqueId = new PayloadReader(cap, 3).Str();
        string model = await DeviceString(0x01, ct), fw = await DeviceString(0x02, ct);
        byte series = 0, color = 0;
        if (await Q1([0x04, 0x03], 0x05, ct) is { Length: >= 4 } sc) { series = sc[2]; color = sc[3]; }
        Info = new DeviceInfo(ProtocolGeneration.V1, version, model, fw, series, color, uniqueId);
        RaiseChanged(nameof(Info));

        if (await Q1([0x06, 0x00], 0x07, ct) is { Length: >= 3 } list)
            for (int i = 0; i < list[2] && 3 + i < list.Length; i++)
            {
                byte f = list[3 + i];
                _fn.Add(f);
                SupportedFunctions.Add((1, f, Enum.GetName((FT)f) ?? $"0x{f:X2}"));
            }
        RaiseChanged(nameof(SupportedFunctions));

        await Guard("battery", () => InitBatteryAsync(ct));
        await Guard("codec", () => RefreshCodecAsync(ct));
        await Guard("noise cancelling", () => InitNcAsmAsync(ct));
        await Guard("equalizer", () => InitEqAsync(ct));
        await Guard("audio", () => InitAudioAsync(ct));
        await Guard("playback", () => InitPlaybackAsync(ct));
        await Guard("general settings", () => InitGeneralSettingsAsync(ct));
        await Guard("system", () => InitSystemAsync(ct));
        await Guard("table 2", () => InitTable2Async(ct));
        await Guard("extras", () => InitExtrasAsync(ct));
        await Guard("firmware update", () => InitFirmwareAsync(ct));
        CanPowerOff = Has(FT.PowerOff);
        Trace("Initialization complete");
        RaiseChanged("All");
    }

    private async Task Guard(string what, Func<Task> action)
    {
        try { await action().ConfigureAwait(false); }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex) { Trace($"Skipping {what}: {ex.Message}"); }
    }

    private async Task<string> DeviceString(byte type, CancellationToken ct) =>
        await Q1([0x04, type], 0x05, ct) is { Length: >= 3 } p ? new PayloadReader(p, 2).Str() : "";

    public override async Task RefreshAsync(CancellationToken ct = default)
    {
        await Guard("battery", () => RefreshBatteryAsync(ct));
        await Guard("codec", () => RefreshCodecAsync(ct));
        await Guard("nc", () => RefreshNcAsmAsync(ct));
    }

    private async Task InitBatteryAsync(CancellationToken ct)
    {
        if (Has(FT.BatteryLevel)) _batteryTypes.Add(0x00);
        if (Has(FT.LeftRightBatteryLevel)) _batteryTypes.Add(0x01);
        if (Has(FT.CradleBatteryLevel)) _batteryTypes.Add(0x02);
        await RefreshBatteryAsync(ct);
    }

    private async Task RefreshBatteryAsync(CancellationToken ct)
    {
        foreach (var t in _batteryTypes)
            if (await Q1([0x10, t], 0x11, ct) is { } p) ApplyBattery(p);
    }

    private void ApplyBattery(byte[] p)
    {
        if (p.Length < 4) return;
        var b = Battery ?? new BatteryState(null, null, null, null);
        static BatteryLevel L(byte lvl, byte chg) => new(Math.Min((int)lvl, 100), chg == 0x01);
        b = p[1] switch
        {
            0x00 => b with { Single = L(p[2], p[3]) },
            0x01 when p.Length >= 6 => b with { Left = L(p[2], p[3]), Right = L(p[4], p[5]) },
            0x02 => b with { Case = L(p[2], p[3]) },
            _ => b,
        };
        Battery = b;
        RaiseChanged(nameof(Battery));
    }

    private async Task RefreshCodecAsync(CancellationToken ct)
    {
        if (!Has(FT.CodecIndicator)) return;
        if (await Q1([0x18, 0x00], 0x19, ct) is { Length: >= 3 } p) ApplyCodec(p[2]);
    }

    private void ApplyCodec(byte c)
    {
        Codec = c switch { 0x01 => "SBC", 0x02 => "AAC", 0x10 => "LDAC", 0x20 => "aptX", 0x21 => "aptX HD", 0x00 => "", _ => "Other" };
        RaiseChanged(nameof(Codec));
    }

    public override Task PowerOffAsync(CancellationToken ct = default)
    {
        if (!CanPowerOff) throw new NotSupportedException("This headset can't be turned off remotely.");
        return Session.SendAsync(DataType.DataMdr, [0x22, 0x00, 0x01], ct);
    }

    private async Task InitAudioAsync(CancellationToken ct)
    {
        if (Has(FT.ConnectionMode))
        {
            var c = new ChoiceSetting("aud:1", "Bluetooth connection quality", "Sound",
                [new(0x00, "Prioritize sound quality"), new(0x01, "Prioritize stable connection")],
                (v, t) => Session.SendAsync(DataType.DataMdr, [0xE8, 0x01, 0x00, v], t));
            if (await Q1([0xE6, 0x01], 0xE7, ct) is { Length: >= 4 } p) c.Value = p[3];
            if (await Q1([0xE2, 0x01], 0xE3, ct) is { Length: >= 3 } s) c.Enabled = s[2] == 0x00;
            Choices.Add(c);
        }
        if (Has(FT.Upscaling))
        {
            string name = "DSEE";
            if (await Q1([0xE0, 0x02], 0xE1, ct) is { Length: >= 3 } cap)
                name = cap[2] switch { 0x00 => "DSEE HX", 0x02 => "DSEE Extreme (HX AI)", _ => "DSEE" };
            var t = new ToggleSetting("aud:2", name + " (upscaling)", "Sound",
                (on, c) => Session.SendAsync(DataType.DataMdr, [0xE8, 0x02, 0x00, on ? (byte)1 : (byte)0], c));
            if (await Q1([0xE6, 0x02], 0xE7, ct) is { Length: >= 4 } p) t.Value = p[3] == 0x01;
            if (await Q1([0xE2, 0x02], 0xE3, ct) is { Length: >= 3 } s) t.Enabled = s[2] == 0x00;
            Toggles.Add(t);
        }
    }

    private int _volumeSteps = 30;

    private async Task InitPlaybackAsync(CancellationToken ct)
    {
        if (!Has(FT.PlaybackController)) return;
        if (await Q1([0xA0, 0x01], 0xA1, ct) is { Length: >= 3 } cap && cap[2] > 0) _volumeSteps = cap[2];
        Volume = new VolumeInfo(0, _volumeSteps);
        if (await Q1([0xA6, 0x01, 0x20], 0xA7, ct, matchType: false) is { Length: >= 4 } v && v[2] == 0x20)
            Volume = new VolumeInfo(v[3], _volumeSteps);
        await RefreshPlaybackAsync(ct);
    }

    private async Task RefreshPlaybackAsync(CancellationToken ct)
    {
        string status = "";
        if (await Q1([0xA2, 0x01], 0xA3, ct) is { Length: >= 4 } s)
            status = s[3] switch { 1 => "Playing", 2 => "Paused", 3 => "Stopped", _ => "" };
        string track = await TrackField(0x00, ct), album = await TrackField(0x01, ct), artist = await TrackField(0x02, ct);
        Playback = new PlaybackInfo(status, track, album, artist);
        RaiseChanged(nameof(Playback));
    }

    private async Task<string> TrackField(byte kind, CancellationToken ct)
    {
        var p = await QueryAsync(DataType.DataMdr, [0xA6, 0x01, kind], 0xA7, matchType: false, ct);
        if (p is not { Length: >= 5 } || p[2] != kind || p[3] != 0x02) return "";
        try { return new PayloadReader(p, 4).Str(); } catch (FormatException) { return ""; }
    }

    public override async Task SetVolumeAsync(int volume, CancellationToken ct = default)
    {
        await Session.SendAsync(DataType.DataMdr, [0xA8, 0x01, 0x20, (byte)Math.Clamp(volume, 0, 255)], ct);
        Volume = new VolumeInfo(volume, _volumeSteps);
        RaiseChanged(nameof(Volume));
    }

    public override Task SendPlaybackAsync(PlaybackCommand command, CancellationToken ct = default) =>
        Session.SendAsync(DataType.DataMdr, [0xA4, 0x01, 0x00, (byte)command], ct);

    private async Task InitGeneralSettingsAsync(CancellationToken ct)
    {
        foreach (var t in new byte[] { 0xD1, 0xD2, 0xD3 })
        {
            if (!_fn.Contains(t)) continue;
            if (await Q1([0xD0, t, 0x01], 0xD1, ct) is not { } cap) continue;
            var gs = ParseV1GeneralSetting(cap);
            if (gs == null) continue;
            if (await Q1([0xD2, t], 0xD3, ct) is { Length: >= 3 } st) gs = gs with { Enabled = st[2] == 0x00 };
            if (await Q1([0xD6, t], 0xD7, ct) is { Length: >= 4 } p) gs = gs with { Value = p[3] };
            GeneralSettings.Add(gs);
        }
    }

    public static GeneralSetting? ParseV1GeneralSetting(byte[] p)
    {
        var r = new PayloadReader(p, 1);
        byte type = r.U8();
        var (title, summary) = ReadGsString(ref r);
        byte kind = r.U8();
        var items = new List<GeneralSettingItem>();
        if (kind == 0x02)
        {
            int n = r.U8();
            for (int i = 0; i < n && !r.AtEnd; i++)
            {
                var (name, desc) = ReadGsString(ref r);
                items.Add(new GeneralSettingItem(name, desc));
            }
        }
        else if (kind != 0x01) return null;
        return new GeneralSetting(type, kind == 0x01 ? GeneralSettingKind.Boolean : GeneralSettingKind.List, title, summary, items);
    }

    private static (string, string) ReadGsString(ref PayloadReader r)
    {
        byte format = r.U8();
        string a = ReadClamped(ref r), b = ReadClamped(ref r);
        if (format == 0x02) { a = Labels.GsName(a); b = Labels.GsName(b); }
        return (a, b);
    }

    private static string ReadClamped(ref PayloadReader r)
    {
        int len = r.U8();
        if (len == 0 || len > 128) return "";
        return System.Text.Encoding.UTF8.GetString(r.Bytes(len));
    }

    public override async Task SetGeneralSettingAsync(GeneralSetting setting, int value, CancellationToken ct = default)
    {
        byte kind = setting.Kind == GeneralSettingKind.Boolean ? (byte)0x01 : (byte)0x02;
        await Session.SendAsync(DataType.DataMdr, [0xD8, setting.InquiredType, kind, (byte)value], ct);
        int i = GeneralSettings.FindIndex(g => g.InquiredType == setting.InquiredType);
        if (i >= 0) GeneralSettings[i] = GeneralSettings[i] with { Value = value };
        RaiseChanged(nameof(GeneralSettings));
    }

    private async Task InitSystemAsync(CancellationToken ct)
    {
        if (Has(FT.Vibrator)) await AddSysToggle(0x01, "Vibration", "Controls", ct);
        if (Has(FT.PowerSavingMode)) await AddSysToggle(0x02, "Power saving mode", "Power", ct);
        if (Has(FT.ControlByWearing)) await AddSysToggle(0x03, "Pause music when headphones are taken off", "Controls", ct);
        if (Has(FT.AutoPowerOff)) await AddAutoPowerOffAsync(ct);
        if (Has(FT.SmartTalkingMode)) await AddSpeakToChatAsync(ct);
        if (Has(FT.AssignableSettings)) await AddAssignableAsync(ct);
    }

    private async Task AddSysToggle(byte type, string title, string cat, CancellationToken ct)
    {
        var t = new ToggleSetting($"sys:{type}", title, cat,
            (on, c) => Session.SendAsync(DataType.DataMdr, [0xF8, type, 0x00, on ? (byte)1 : (byte)0], c));
        if (await Q1([0xF6, type], 0xF7, ct) is { Length: >= 4 } p) t.Value = p[3] == 0x01;
        if (await Q1([0xF2, type], 0xF3, ct) is { Length: >= 3 } s) t.Enabled = s[2] == 0x00;
        Toggles.Add(t);
    }

    private async Task AddAutoPowerOffAsync(CancellationToken ct)
    {
        static string Label(byte v) => v switch
        {
            0x00 => "After 5 minutes", 0x01 => "After 30 minutes", 0x02 => "After 1 hour", 0x03 => "After 3 hours",
            0x10 => "When taken off", 0x11 => "Never", _ => $"Option 0x{v:X2}",
        };
        var opts = new List<Choice>();
        if (await Q1([0xF0, 0x04], 0xF1, ct) is { Length: >= 3 } cap)
            for (int i = 0; i < cap[2] && 3 + i < cap.Length; i++) opts.Add(new Choice(cap[3 + i], Label(cap[3 + i])));
        if (opts.Count == 0) return;
        byte last = opts.FirstOrDefault(o => o.Value is not (0x10 or 0x11))?.Value ?? 0x00;
        var choice = new ChoiceSetting("sys:4", "Automatic power off", "Power", opts, (v, c) =>
        {
            if (v is not (0x10 or 0x11)) last = v;
            return Session.SendAsync(DataType.DataMdr, [0xF8, 0x04, 0x01, v, last], c);
        });
        if (await Q1([0xF6, 0x04], 0xF7, ct) is { Length: >= 5 } p) { choice.Value = p[3]; if (p[4] is not (0x10 or 0x11)) last = p[4]; }
        Choices.Add(choice);
    }

    private async Task AddSpeakToChatAsync(CancellationToken ct)
    {
        const string cat = "Speak-to-Chat";
        var t = new ToggleSetting("sys:5", "Speak-to-Chat (pause music when you talk)", cat,
            (on, c) => Session.SendAsync(DataType.DataMdr, [0xF8, 0x05, 0x01, on ? (byte)1 : (byte)0], c));
        if (await Q1([0xF6, 0x05], 0xF7, ct) is { Length: >= 4 } p) t.Value = p[3] == 0x01;
        if (await Q1([0xF2, 0x05], 0xF3, ct) is { Length: >= 3 } s) t.Enabled = s[2] == 0x00;
        Toggles.Add(t);

        if (await Q1([0xFA, 0x05], 0xFB, ct) is not { Length: >= 6 } ext || ext[2] != 0x00) return;
        byte sens = ext[3], voice = ext[4], outTime = ext[5];
        byte[] Build() => [0xFC, 0x05, 0x00, sens, voice, outTime];
        Choices.Add(new ChoiceSetting("sysx:5:sens", "Speak-to-Chat voice detection sensitivity", cat,
            [new(0x00, "Auto"), new(0x01, "High"), new(0x02, "Low")],
            (v, c) => { sens = v; return Session.SendAsync(DataType.DataMdr, Build(), c); }) { Value = sens });
        Choices.Add(new ChoiceSetting("sysx:5:out", "Speak-to-Chat: resume music after", cat,
            [new(0x00, "Short (about 15 s)"), new(0x01, "Standard (about 30 s)"), new(0x02, "Long (about 1 min)"), new(0x03, "Don't end automatically")],
            (v, c) => { outTime = v; return Session.SendAsync(DataType.DataMdr, Build(), c); }) { Value = outTime });
        Toggles.Add(new ToggleSetting("sysx:5:voice", "Speak-to-Chat: voice focus", cat,
            (on, c) => { voice = on ? (byte)1 : (byte)0; return Session.SendAsync(DataType.DataMdr, Build(), c); }) { Value = voice == 0x01 });
    }

    private static string PresetLabel(byte p) => p switch
    {
        0x00 => "Ambient sound control", 0x10 => "Volume control", 0x20 => "Playback control",
        0x30 => "Voice assistant (phone)", 0x31 => "Google Assistant", 0x32 => "Amazon Alexa", 0x33 => "Tencent Xiaowei",
        0xFF => "Not assigned", _ => $"Preset 0x{p:X2}",
    };

    private async Task AddAssignableAsync(CancellationToken ct)
    {
        if (await Q1([0xF0, 0x06], 0xF1, ct) is not { } cap) return;
        var r = new PayloadReader(cap, 2);
        int keys = r.U8();
        var keyInfo = new List<(string Label, List<Choice> Presets)>();
        for (int k = 0; k < keys; k++)
        {
            byte key = r.U8(), keyType = r.U8();
            r.U8();
            int presets = r.U8();
            var list = new List<Choice>();
            for (int i = 0; i < presets; i++)
            {
                byte preset = r.U8();
                int actions = r.U8();
                r.Bytes(actions * 2);
                list.Add(new Choice(preset, PresetLabel(preset)));
            }
            string label = (key switch { 0 => "Left", 1 => "Right", 2 => "Custom", 3 => "C", _ => $"Key {key}" })
                         + (keyType == 0 ? " touch sensor" : " button");
            keyInfo.Add((label, list));
        }
        _assignableKeys = keys;
        var current = new byte[keys];
        if (await Q1([0xF6, 0x06], 0xF7, ct) is { } p && p.Length >= 3 + keys) Array.Copy(p, 3, current, 0, keys);
        for (int k = 0; k < keys; k++)
        {
            int idx = k;
            Choices.Add(new ChoiceSetting($"sys:6:{k}", $"{keyInfo[k].Label} function", "Touch & button customization", keyInfo[k].Presets,
                (v, c) => { current[idx] = v; return Session.SendAsync(DataType.DataMdr, [0xF8, 0x06, (byte)keys, .. current], c); })
            { Value = current[k] });
        }
    }

    private async Task InitTable2Async(CancellationToken ct)
    {
        if (Has(FT.VoiceGuidance))
        {
            var t = new ToggleSetting("vg", "Voice guidance (spoken notifications)", "Voice guidance",
                (on, c) => Session.SendAsync(DataType.DataMdrNo2, [0x48, 0x01, 0x01, on ? (byte)1 : (byte)0], c));
            if (await Q2([0x46, 0x01, 0x01], 0x47, ct) is { Length: >= 4 } p && p[2] == 0x01) t.Value = p[3] == 0x01;
            Toggles.Add(t);
        }
    }

    public override bool CanEnterPairingMode => Has(FT.PairingDeviceManagementClassicBt);

    public override Task EnterPairingModeAsync(CancellationToken ct = default) =>
        Session.SendAsync(DataType.DataMdrNo2, [0x34, 0x01, 0x01, 0x00], ct);

    protected override void OnMessage(MdrMessage msg)
    {
        if (HandleExtrasMessage(msg)) return;
        var p = msg.Payload;
        if (p.Length < 2) return;
        if (msg.Type is DataType.DataMdrNo2 or DataType.ShotMdrNo2)
        {
            if (p[0] == 0x49 && p.Length >= 4 && p[2] == 0x01 && Toggles.Find(t => t.Key == "vg") is { } vg)
            { vg.Value = p[3] == 0x01; RaiseChanged("vg"); }
            return;
        }
        switch (p[0])
        {
            case 0x13: ApplyBattery(p); break;
            case 0x1B when p.Length >= 3: ApplyCodec(p[2]); break;
            case 0xA9 when p.Length >= 4 && p[2] == 0x20:
                Volume = new VolumeInfo(p[3], _volumeSteps); RaiseChanged(nameof(Volume)); break;
            case 0xA9 when p[2] == 0x00:
                _ = RefreshPlaybackAsync(CancellationToken.None); break;
            case 0xA5 when p.Length >= 4:
                Playback = (Playback ?? new PlaybackInfo("", "", "", "")) with { Status = p[3] switch { 1 => "Playing", 2 => "Paused", 3 => "Stopped", _ => "" } };
                RaiseChanged(nameof(Playback)); break;
            case 0xD9 when p.Length >= 4:
            {
                int i = GeneralSettings.FindIndex(g => g.InquiredType == p[1]);
                if (i >= 0) { GeneralSettings[i] = GeneralSettings[i] with { Value = p[3] }; RaiseChanged(nameof(GeneralSettings)); }
                break;
            }
            case 0xE9 when p.Length >= 4:
                if (p[1] == 0x02 && Toggles.Find(t => t.Key == "aud:2") is { } dsee) { dsee.Value = p[3] == 0x01; RaiseChanged("aud:2"); }
                if (p[1] == 0x01 && Choices.Find(c => c.Key == "aud:1") is { } cm) { cm.Value = p[3]; RaiseChanged("aud:1"); }
                break;
            case 0xF9 when p.Length >= 4:
                if (p[1] == 0x06)
                {
                    for (int k = 0; k < _assignableKeys && 3 + k < p.Length; k++)
                        if (Choices.Find(c => c.Key == $"sys:6:{k}") is { } kc) { kc.Value = p[3 + k]; RaiseChanged(kc.Key); }
                }
                else if (p[1] == 0x04 && Choices.Find(c => c.Key == "sys:4") is { } apo) { apo.Value = p[3]; RaiseChanged("sys:4"); }
                else if (Toggles.Find(t => t.Key == $"sys:{p[1]}") is { } st) { st.Value = p[3] == 0x01; RaiseChanged(st.Key); }
                break;
            default:
                OnNcEqMessage(p); break;
        }
    }

    partial void OnNcEqMessageCore(byte[] p);
    private void OnNcEqMessage(byte[] p) => OnNcEqMessageCore(p);
}
