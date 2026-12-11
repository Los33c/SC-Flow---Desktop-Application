using SCFlow.Protocol.Transport;
using FT1 = SCFlow.Protocol.Generated.V2.FunctionTypeTable1;
using FT2 = SCFlow.Protocol.Generated.V2.FunctionTypeTable2;
using T2C = SCFlow.Protocol.Device.V2.V2Table2Codec;

namespace SCFlow.Protocol.Device.V2;

public sealed partial class V2Headset
{
    private const string T2xConnections = "Connections", T2xPower = "Power", T2xVoice = "Voice guidance",
        T2xSafe = "Safe listening", T2xLea = "LE Audio", T2xParty = "Party", T2xSystem = "System",
        T2xLighting = "Lighting", T2xQuickAccess = "Quick Access";

    private static readonly (byte Item, string Key, string Title)[] T2xKaraokeSliders =
    [
        (T2C.KaraokeEcho, "t2x:party:echo", "Karaoke echo"),
        (T2C.KaraokeKey, "t2x:party:key", "Karaoke key control"),
        (T2C.KaraokeBass, "t2x:party:bass", "Karaoke bass"),
        (T2C.KaraokeHigh, "t2x:party:treble", "Karaoke treble"),
    ];

    private byte[] _t2xQaesFallback = [];
    private (int Slot, byte App, int Key, byte Preset)? _t2xQaesPending;

    private readonly SemaphoreSlim _t2xUsbLock = new(1, 1);
    private readonly object _t2xUsbSync = new();
    private T2C.UsbListCollector? _t2xUsbCollector;
    private TaskCompletionSource<bool>? _t2xUsbChunkDone;
    private int _t2xUsbBatch = 1;
    private int _t2xUsbOpenFolder = -1;
    private bool? _t2xUsbAvailable;
    private T2C.UsbLayerState? _t2xUsbLayer;
    private readonly Dictionary<int, string> _t2xUsbFolderNames = new();
    private readonly Dictionary<(int Folder, int File), string> _t2xUsbFileNames = new();

    private byte _t2xPeriType = 0xFF;
    private bool _t2xSvcActive;
    private byte _t2xDjType = 0xFF;
    private byte[]? _t2xDjParams;
    private byte _t2xKaraokeType = 0xFF;
    private byte[] _t2xKaraokeItems = [];
    private byte[]? _t2xKaraokeValues;
    private bool _t2xUsesMicOnOff;
    private bool _t2xMicControl, _t2xMicSound;
    private ushort _t2xLinkHeadsetsValue;
    private byte _t2xRed, _t2xGreen, _t2xBlue;
    private byte _t2xLeaResult = 0xFF;

    public bool CanSwitchSource => Has2(FT2.SourceSwitchControl) && CanManageDevices;

    private Task T2xSend(byte[] payload, CancellationToken ct) => Session.SendAsync(DataType.DataMdrNo2, payload, ct);

    private async Task InitTable2ExtrasAsync(CancellationToken ct)
    {
        if (_fn2.Count == 0) return;
        await Guard("table 2: paired devices", () => T2xInitPeriAsync(ct));
        await Guard("table 2: power extras", () => T2xInitPowerAsync(ct));
        await Guard("table 2: voice guidance language", () => T2xInitVoiceLanguageAsync(ct));
        await Guard("table 2: safe listening", () => T2xInitSafeListeningAsync(ct));
        await Guard("table 2: LE Audio", () => T2xInitLeaAsync(ct));
        await Guard("table 2: party", () => T2xInitPartyAsync(ct));
        await Guard("table 2: Auracast", () => InitAuracastAsync(ct));
        await Guard("table 2: system", () => T2xInitSystemAsync(ct));
        await Guard("table 2: Quick Access easy setting", () => T2xInitQuickAccessEasyAsync(ct));
        await Guard("table 2: USB browser", () => T2xInitUsbAsync(ct));
    }

    private async Task T2xInitPeriAsync(CancellationToken ct)
    {
        _t2xPeriType =
            Has2(FT2.PairingDeviceManagementWithBluetoothClassOfDeviceClassicBtWithDisableReason) ||
            Has2(FT2.PairingDeviceManagementWithBluetoothClassOfDeviceClassicLeWithDisableReason) ? T2C.PeriClassicCodReason :
            Has2(FT2.PairingDeviceManagementWithBluetoothClassOfDeviceClassicBt) ||
            Has2(FT2.PairingDeviceManagementWithBluetoothClassOfDeviceClassicLe) ? T2C.PeriClassicCod :
            Has2(FT2.PairingDeviceManagementClassicBt) ? T2C.PeriClassic : (byte)0xFF;
        if (_t2xPeriType == 0xFF) return;

        if (await Q2([T2C.PeriGetCap, _t2xPeriType], T2C.PeriRetCap, ct) is { } cap && T2C.ParsePeriCapability(cap) is { } c)
        {
            MaxPairedDevices = c.MaxPaired;
            MaxConnectedDevices = c.MaxConnected;
        }
        CanManageDevices = true;
        if (_t2xPeriType == T2C.PeriClassicCodReason &&
            await Q2([T2C.PeriGetStatus, _t2xPeriType], T2C.PeriRetStatus, ct) is { } st)
            T2xApplyPeriStatus(st);
        await RefreshPairedDevicesAsync(ct);
    }

    private bool T2xApplyPeriStatus(byte[] p)
    {
        if (T2C.ParsePeriStatus(p) is not { } s) return false;
        SetInfo("t2x:peri:status", "Adding devices", T2xConnections, T2C.PeriStatusText(s));
        return true;
    }

    public override async Task RefreshPairedDevicesAsync(CancellationToken ct = default)
    {
        if (_t2xPeriType == 0xFF) return;
        if (await Q2([T2C.PeriGetParam, _t2xPeriType], T2C.PeriRetParam, ct) is { } p) T2xApplyDeviceList(p);
    }

    public override Task ManagePeerAsync(PeerDevice device, PeerAction action, CancellationToken ct = default)
    {
        if (_t2xPeriType == 0xFF) return base.ManagePeerAsync(device, action, ct);
        var payload = T2C.ManagePeer(_t2xPeriType, action, device.Address)
            ?? throw new ArgumentException($"Invalid Bluetooth address '{device.Address}'.", nameof(device));
        return T2xSend(payload, ct);
    }

    public Task SwitchSourceAsync(PeerDevice device, CancellationToken ct = default)
    {
        if (!Has2(FT2.SourceSwitchControl)) throw new NotSupportedException("This headset cannot switch its audio source remotely.");
        var payload = T2C.SourceSwitch(device.Address)
            ?? throw new ArgumentException($"Invalid Bluetooth address '{device.Address}'.", nameof(device));
        return T2xSend(payload, ct);
    }

    private void T2xApplyDeviceList(byte[] p)
    {
        if (T2C.ParseDeviceList(p) is not { } list) { Trace($"Unreadable paired-device list {Convert.ToHexString(p)}"); return; }
        PairedDevices.Clear();
        PairedDevices.AddRange(list);
        RaiseChanged(nameof(PairedDevices));
    }

    private void T2xRefreshDevicesLater()
    {
        _ = Task.Run(async () =>
        {
            try { await RefreshPairedDevicesAsync().ConfigureAwait(false); }
            catch (Exception ex) { Trace($"Could not refresh paired devices: {ex.Message}"); }
        });
    }

    private async Task T2xInitPowerAsync(CancellationToken ct)
    {
        if (Has2(FT2.ChargeInUse))
            SetInfo("t2x:pow:chargeinuse", "Use while charging", T2xPower, "Supported");

        if (Has2(FT2.UsbSubmersion))
        {
            string monitor = "";
            if (await Q2([T2C.PowerGetCap, T2C.PowerUsbSubmersion], T2C.PowerRetCap, ct) is { Length: >= 3 } c)
                monitor = $" ({T2C.MonitoringCapabilityText(c[2])})";
            string text = "Unknown";
            if (await Q2([T2C.PowerGetStatus, T2C.PowerUsbSubmersion], T2C.PowerRetStatus, ct) is { Length: >= 3 } s)
                text = T2C.UsbSubmersionText(s[2]);
            SetInfo("t2x:pow:submersion", "USB port moisture" + monitor, T2xPower, text);
        }
        if (Has2(FT2.UsbOverheatDetection))
        {
            string text = "Unknown";
            if (await Q2([T2C.PowerGetStatus, T2C.PowerUsbOverheat], T2C.PowerRetStatus, ct) is { Length: >= 3 } s)
                text = T2C.UsbOverheatText(s[2]);
            SetInfo("t2x:pow:overheat", "USB connector temperature", T2xPower, text);
        }
    }

    private async Task T2xInitVoiceLanguageAsync(CancellationToken ct)
    {
        if (Has2(FT2.VoiceGuidanceSettingSupportLanguageSwitch))
        {
            bool supports = true;
            byte[] langs = [];
            if (await Q2([T2C.VgGetCap, 0x02], T2C.VgRetCap, ct) is { } cap && T2C.ParseVgLanguageCapability(cap) is { } lc)
                (supports, langs) = lc;
            bool on = true; byte current = 0x00;
            if (await Q2([T2C.VgGetParam, 0x02], T2C.VgRetParam, ct) is { } p && T2C.ParseVgParam(p) is { } vp)
            { on = vp.On; current = vp.Language ?? 0x00; }
            var options = langs.Distinct().Select(l => new Choice(l, T2C.LanguageName(l))).ToList();
            if (options.Count == 0) options.Add(new Choice(current, T2C.LanguageName(current)));
            else if (options.All(o => o.Value != current)) options.Insert(0, new Choice(current, T2C.LanguageName(current)));
            var choice = new ChoiceSetting("t2x:vg:lang", "Voice guidance language", T2xVoice, options, (v, c) =>
            {
                bool isOn = Toggles.Find(t => t.Key == "vg:2")?.Value ?? on;
                return T2xSend(T2C.SetVgLanguage(isOn, v), c);
            }) { Value = current, Enabled = supports };
            Choices.Add(choice);
        }
        else if (Has2(FT2.VoiceGuidanceSettingMtkTransferWithoutDisconnectionSupportLanguageSwitch) ||
                 Has2(FT2.VoiceGuidanceSettingMtkTransferWithoutDisconnectionSupportLanguageSwitchAndVolumeAdjustment))
        {
            string available = "";
            if (await Q2([T2C.VgGetCap, 0x01], T2C.VgRetCap, ct) is { } cap && T2C.ParseVgLanguageCapability(cap) is { } lc && lc.Languages.Length > 0)
                available = " (available: " + string.Join(", ", lc.Languages.Select(T2C.LanguageName)) + ")";
            if (await Q2([T2C.VgGetParam, 0x01], T2C.VgRetParam, ct) is { } p && T2C.ParseVgParam(p) is { Language: { } l })
                SetInfo("t2x:vg:lang1", "Voice guidance language", T2xVoice, T2C.LanguageName(l) + available);
        }
    }

    private static string T2xSlLabel(byte type) => type switch
    {
        T2C.SlHbs1 or T2C.SlHbs2 => "headphones", _ => "earbuds",
    };

    private async Task T2xInitSafeListeningAsync(CancellationToken ct)
    {
        foreach (var (fn, type) in new[] { (FT2.SafeListeningHbs1, T2C.SlHbs1), (FT2.SafeListeningTws1, T2C.SlTws1),
                                          (FT2.SafeListeningHbs2, T2C.SlHbs2), (FT2.SafeListeningTws2, T2C.SlTws2) })
        {
            if (!Has2(fn)) continue;
            if (await Q2([T2C.SlGetParam, type], T2C.SlRetParam, ct) is { Length: >= 3 } sp)
                SetInfo($"t2x:sl:{type}:enabled", "Safe listening", T2xSafe, sp[2] == T2C.Enable ? "Enabled" : "Disabled");
            if (await Q2([T2C.SlGetStatus, type], T2C.SlRetStatus, ct) is { } st) T2xApplySafeListeningStatus(st);
            if (await Q2([T2C.SlGetExt, type], T2C.SlRetExt, ct) is { } ex && T2C.ParseCurrentLevel(ex) is { } lv)
                SetInfo($"t2x:sl:{type}:level", "Current sound level", T2xSafe, T2C.CurrentLevelText(lv.Db, lv.Cause));
        }

        if (Has2(FT2.SafeVolumeControl))
        {
            Toggles.Add(new ToggleSetting("t2x:sl:svc", "Safe volume control (limit volume after high weekly exposure)", T2xSafe,
                (on, c) => T2xSend(T2C.SetSafeVolumeControl(_t2xSvcActive, on), c)));
            Choices.Add(new ChoiceSetting("t2x:sl:who", "WHO safe listening standard", T2xSafe,
                [new(0x00, "Normal"), new(0x01, "Sensitive")],
                (v, c) => T2xSend(T2C.SetWhoStandardLevel(v), c)));
        }

        if (Has2(FT2.MaxVolumeLevelLimit))
        {
            if (await Q2([T2C.SlGetCap, T2C.SlMaxVolume], T2C.SlRetCap, ct) is { } cap && T2C.ParseMaxVolumeCapability(cap) is { } mc)
                Trace($"Max volume limit: pattern {(mc.Pattern == 0 ? "closed" : "open-air")}, value {mc.Value}");
            var toggle = new ToggleSetting("t2x:sl:maxvol:on", "Limit maximum volume", T2xSafe,
                (on, c) => T2xSend(T2C.SetMaxVolumeLimitOnOff(on), c));
            if (await Q2([T2C.SlGetStatus, T2C.SlMaxVolume], T2C.SlRetStatus, ct) is { Length: >= 3 } s) toggle.Value = s[2] == T2C.On;
            Toggles.Add(toggle);
            var slider = new SliderSetting("t2x:sl:maxvol:level", "Maximum volume level", T2xSafe, 0, 4,
                (v, c) => T2xSend(T2C.SetMaxVolumeLevel(v), c)) { Format = v => $"Level {v + 1} of 5" };
            if (await Q2([T2C.SlGetParam, T2C.SlMaxVolume], T2C.SlRetParam, ct) is { Length: >= 3 } p && p[2] <= 4) slider.Value = p[2];
            Sliders.Add(slider);
        }
    }

    private void T2xApplySafeListeningStatus(byte[] p)
    {
        if (T2C.ParseSafeListeningStatus(p) is not { } s) { Trace($"Unreadable safe-listening status {Convert.ToHexString(p)}"); return; }
        string status = T2C.LogStatusText(s.StatusLeftOrSingle) + (s.StatusRight is { } r ? $" / {T2C.LogStatusText(r)}" : "");
        string text = $"Log transfer: {status}";
        if (s.Entries.Count > 0)
        {
            var last = s.Entries.Count == 1 || s.StatusRight == null ? s.Entries[^1] : null;
            if (last != null)
                text += $"; accumulated sound pressure {last.AccumulatedSoundPressure} (raw), listening time {last.AccumulatedViewTime} (raw)";
            else
                text += "; " + string.Join(", ", s.Entries.Select(e =>
                    $"{(e.Target == 0x01 ? "L" : e.Target == 0x02 ? "R" : "")} {e.AccumulatedSoundPressure} (raw)"));
        }
        SetInfo($"t2x:sl:{s.Type}:exposure", $"Sound exposure ({T2xSlLabel(s.Type)})", T2xSafe, text);
    }

    private async Task T2xInitLeaAsync(CancellationToken ct)
    {
        if (Has2(FT2.LeAudioSwitchSupportedCompatibility) &&
            await Q2([T2C.LeaGetCap, T2C.LeaSwitchCompatibility], T2C.LeaRetCap, ct) is { Length: 3 } compat)
            SetInfo("t2x:lea:compat", "LE Audio switching compatibility", T2xLea, $"Version {compat[2]}");

        if (Has2(FT2.PasSupportsA2dpLeaUniLeaBroadWithCtkd))
        {
            if (await Q2([T2C.LeaGetCap, T2C.LeaPas], T2C.LeaRetCap, ct) is { Length: 36 } cap &&
                System.Text.Encoding.ASCII.GetString(cap, 19, 17) is var le && T2C.IsValidAddress(le))
                SetInfo("t2x:lea:pas:addr", "LE Audio address", T2xLea, le);
            if (await Q2([T2C.LeaGetStatus, T2C.LeaPas], T2C.LeaRetStatus, ct) is { Length: 4 } st) T2xApplyPasStatus(st);
            if (await Q2([T2C.LeaGetParam, T2C.LeaPas], T2C.LeaRetParam, ct) is { Length: 3 } hp)
                SetInfo("t2x:lea:pas:history", "LE Audio pairing history", T2xLea, V2PlatformCodec.LeaPairedHistoryName(hp[2]));
        }

        if (Has2(FT2.LeAudioConnectionMode))
        {
            byte[] modes = [0x00, 0x01];
            if (await Q2([T2C.LeaGetCap, T2C.LeaConnectionMode], T2C.LeaRetCap, ct) is { } cap && T2C.ParseLeaModes(cap) is { Length: > 0 } m)
                modes = m;
            var choice = new ChoiceSetting("t2x:lea:mode", "LE Audio connection mode", T2xLea,
                modes.Distinct().Select(x => new Choice(x, T2C.LeaModeName(x))).ToList(),
                (v, c) => T2xSend([T2C.LeaSetParam, T2C.LeaConnectionMode, v], c));
            if (await Q2([T2C.LeaGetParam, T2C.LeaConnectionMode], T2C.LeaRetParam, ct) is { Length: >= 3 } p) choice.Value = p[2];
            if (await Q2([T2C.LeaGetStatus, T2C.LeaConnectionMode], T2C.LeaRetStatus, ct) is { Length: >= 3 } s) choice.Enabled = s[2] == T2C.Enable;
            Choices.Add(choice);
            T2xUpdateLeaInfo();
        }
        if (Has2(FT2.LinkAutoSwitchCantBeUsedWithLeaConnection) &&
            await Q2([T2C.LeaGetStatus, T2C.LeaLinkAutoSwitchUnavailable], T2C.LeaRetStatus, ct) is { Length: >= 3 } u)
            SetInfo("t2x:lea:linkauto", "Link auto switch with LE Audio", T2xLea, T2C.UnavailableReasonText(u[2]));
    }

    private void T2xUpdateLeaInfo()
    {
        var c = Choices.Find(x => x.Key == "t2x:lea:mode");
        string text = c == null ? "" : $"{T2C.LeaModeName(c.Value)}, {(c.Enabled ? "available" : "not available now")}";
        if (_t2xLeaResult != 0xFF) text += $"; last change: {T2C.LeaResultText(_t2xLeaResult)}";
        SetInfo("t2x:lea:state", "LE Audio connection", T2xLea, text);
    }

    private async Task T2xInitPartyAsync(CancellationToken ct)
    {
        _t2xDjType = Has2(FT2.DjControlWithStatusDisableReason) ? T2C.PartyDjWithReason : Has2(FT2.DjControl) ? T2C.PartyDj : (byte)0xFF;
        if (_t2xDjType != 0xFF)
        {
            byte[] effects = [];
            if (await Q2([T2C.PartyGetCap, _t2xDjType], T2C.PartyRetCap, ct) is { } cap && T2C.ParseDjCapability(cap) is { } e) effects = e;
            byte current = 0x00;
            if (await Q2([T2C.PartyGetParam, _t2xDjType], T2C.PartyRetParam, ct) is { } p && T2C.ParseDjParam(p) is { } dj)
            { current = dj.Effect; _t2xDjParams = dj.Params; }
            if (_t2xDjParams == null)
                Trace("DJ effect: current parameters unknown, the effect choice is not offered");
            else
            {
                var opts = effects.Prepend(current).Distinct().Select(x => new Choice(x, T2C.DjEffectName(x))).ToList();
                Choices.Add(new ChoiceSetting("t2x:party:dj", "DJ effect", T2xParty, opts, (v, c) =>
                    T2xSend(T2C.SetDjParam(_t2xDjType, v, _t2xDjParams ?? [0x00]), c)) { Value = current });
            }
            if (await Q2([T2C.PartyGetStatus, _t2xDjType], T2C.PartyRetStatus, ct) is { } st) T2xApplyDjStatus(st);
        }

        if (Has2(FT2.Illumination))
        {
            byte[] items = [0x01, 0x02];
            if (await Q2([T2C.PartyGetCap, T2C.PartyIllumination], T2C.PartyRetCap, ct) is { } cap && T2C.ParseIlluminationCapability(cap) is { Length: > 0 } i)
                items = i;
            var choice = new ChoiceSetting("t2x:party:illum", "Illumination", T2xParty,
                items.Distinct().Select(x => new Choice(x, T2C.IlluminationName(x))).ToList(),
                (v, c) => T2xSend(T2C.SetIllumination(v), c));
            if (await Q2([T2C.PartyGetParam, T2C.PartyIllumination], T2C.PartyRetParam, ct) is { Length: 3 } p) choice.Value = p[2];
            if (await Q2([T2C.PartyGetStatus, T2C.PartyIllumination], T2C.PartyRetStatus, ct) is { Length: 3 } s) choice.Enabled = s[2] == T2C.Enable;
            Choices.Add(choice);
            Actions.Add(new ActionSetting("t2x:party:illumreset", "Reset illumination", T2xParty, "Reset",
                c => T2xSend(T2C.SetIllumination(0x00), c)));
        }

        _t2xKaraokeType = Has2(FT2.KaraokeWithStatusDisableReason) ? T2C.PartyKaraokeWithReason : Has2(FT2.Karaoke) ? T2C.PartyKaraoke : (byte)0xFF;
        if (_t2xKaraokeType != 0xFF)
        {
            byte kt = _t2xKaraokeType;
            byte[] items = [], samplers = [];
            if (await Q2([T2C.PartyGetCap, kt], T2C.PartyRetCap, ct) is { } cap && T2C.ParseKaraokeCapability(cap) is { } kc)
                (items, samplers) = kc;
            _t2xKaraokeItems = T2C.KaraokeValueItems(items);
            if (await Q2([T2C.PartyGetParam, kt], T2C.PartyRetParam, ct) is { } p && T2C.ParseKaraokeParam(p) is { } kp)
                T2xApplyKaraokeParam(kp.Values, kp.Score, raise: false);

            if (_t2xKaraokeValues is { } vals && vals.Length == _t2xKaraokeItems.Length)
            {
                int vocal = Array.IndexOf(_t2xKaraokeItems, (byte)0x02), changer = Array.IndexOf(_t2xKaraokeItems, (byte)0x03);
                if (vocal >= 0)
                    Choices.Add(new ChoiceSetting("t2x:party:vocal", "Karaoke vocal", T2xParty,
                        [new(0x00, T2C.VocalName(0)), new(0x01, T2C.VocalName(1)), new(0x02, T2C.VocalName(2))],
                        (v, c) => T2xSetKaraokeValue(vocal, v, c)) { Value = vals[vocal] });
                if (changer >= 0)
                    Choices.Add(new ChoiceSetting("t2x:party:changer", "Karaoke voice changer", T2xParty,
                        Enumerable.Range(0, 5).Select(i => new Choice((byte)i, T2C.VoiceChangerName((byte)i))).ToList(),
                        (v, c) => T2xSetKaraokeValue(changer, v, c)) { Value = vals[changer] });
                foreach (var (item, key, title) in T2xKaraokeSliders)
                {
                    int index = Array.IndexOf(_t2xKaraokeItems, item);
                    if (index < 0) continue;
                    byte it = item;
                    var (min, max) = T2C.KaraokeSliderRange(it);
                    Sliders.Add(new SliderSetting(key, title, T2xParty, min, max,
                        (v, c) => T2xSetKaraokeValue(index, T2C.KaraokeSliderToRaw(it, v), c))
                    {
                        Format = v => T2C.KaraokeSliderLabel(it, v),
                        Value = T2C.KaraokeSliderFromRaw(it, vals[index]) ?? Math.Clamp(0, min, max),
                    });
                }
            }
            else if (_t2xKaraokeItems.Length > 0)
                Trace("Karaoke: current values unknown, karaoke vocal / voice changer / slider settings are not offered");

            foreach (var s in samplers.Distinct())
                Actions.Add(new ActionSetting($"t2x:party:sampler:{s}", $"Sampler: {T2C.SamplerName(s)}", T2xParty, "Play",
                    c => T2xSend(T2C.PlaySampler(kt, s), c)));
            if (items.Contains((byte)0x05))
            {
                Actions.Add(new ActionSetting("t2x:party:score:start", "Karaoke scoring", T2xParty, "Start",
                    c => T2xSend(T2C.SetScoring(kt, true), c)));
                Actions.Add(new ActionSetting("t2x:party:score:stop", "Karaoke scoring", T2xParty, "Stop",
                    c => T2xSend(T2C.SetScoring(kt, false), c)));
            }
            if (await Q2([T2C.PartyGetStatus, kt], T2C.PartyRetStatus, ct) is { } st) T2xApplyKaraokeStatus(st);
        }

        if (Has2(FT2.LiveKaraoke))
        {
            var t = new ToggleSetting("t2x:party:live", "Live karaoke", T2xParty,
                (on, c) => T2xSend([T2C.PartySetParam, T2C.PartyLiveKaraoke, T2C.OnOff(on)], c));
            if (await Q2([T2C.PartyGetParam, T2C.PartyLiveKaraoke], T2C.PartyRetParam, ct) is { Length: >= 3 } p) t.Value = p[2] == T2C.On;
            Toggles.Add(t);
        }
    }

    private async Task T2xSetKaraokeValue(int index, byte value, CancellationToken ct)
    {
        if (_t2xKaraokeValues is not { } vals || index >= vals.Length)
            throw new InvalidOperationException("The current karaoke settings are not known yet.");
        var copy = (byte[])vals.Clone();
        copy[index] = value;
        await T2xSend(T2C.SetKaraokeParam(_t2xKaraokeType, copy), ct);
        _t2xKaraokeValues = copy;
    }

    private void T2xApplyKaraokeParam(byte[] values, int? score, bool raise)
    {
        _t2xKaraokeValues = values;
        if (score is { } s) SetInfo("t2x:party:score", "Karaoke score", T2xParty, s.ToString());
        if (values.Length != _t2xKaraokeItems.Length) return;
        int vocal = Array.IndexOf(_t2xKaraokeItems, (byte)0x02), changer = Array.IndexOf(_t2xKaraokeItems, (byte)0x03);
        if (vocal >= 0 && Choices.Find(c => c.Key == "t2x:party:vocal") is { } v) { v.Value = values[vocal]; if (raise) RaiseChanged(v.Key); }
        if (changer >= 0 && Choices.Find(c => c.Key == "t2x:party:changer") is { } ch) { ch.Value = values[changer]; if (raise) RaiseChanged(ch.Key); }
        foreach (var (item, key, _) in T2xKaraokeSliders)
        {
            int index = Array.IndexOf(_t2xKaraokeItems, item);
            if (index < 0 || Sliders.Find(s => s.Key == key) is not { } sl || T2C.KaraokeSliderFromRaw(item, values[index]) is not { } sv) continue;
            sl.Value = sv;
            if (raise) RaiseChanged(key);
        }
    }

    private void T2xApplyKaraokeStatus(byte[] p)
    {
        if (T2C.ParseKaraokeStatus(p) is not { } s) { Trace($"Unreadable karaoke status {Convert.ToHexString(p)}"); return; }
        string mic = s.Mic == 0x00 ? "Microphone plugged in" : "No microphone";
        string scoring = s.Scoring switch { 0x00 => "scoring stopped", 0x01 => "scoring", 0x02 => "scoring waiting", _ => "" };
        string text = $"{mic}, {scoring}";
        if (s.DisableReasons.Length > 0) text += "; unavailable: " + string.Join(", ", s.DisableReasons.Select(T2C.StatusDisableReasonText));
        SetInfo("t2x:party:karaoke", "Karaoke", T2xParty, text);
    }

    private void T2xApplyDjStatus(byte[] p)
    {
        if (p.Length >= 5 && p[1] == T2C.PartyDjWithReason && p.Length == 5 + p[4])
        {
            string text = p[4] == 0 ? "Available" : "Unavailable: " + string.Join(", ", p.Skip(5).Select(T2C.StatusDisableReasonText));
            SetInfo("t2x:party:djstatus", "DJ control", T2xParty, text);
        }
        else Trace($"DJ status {Convert.ToHexString(p)}");
    }

    private async Task T2xInitSystemAsync(CancellationToken ct)
    {
        if (Has2(FT2.WearingStatusChecker) &&
            await Q2([T2C.SysGetStatus, T2C.SysWearingStatus], T2C.SysRetStatus, ct) is { Length: >= 3 } ws)
            SetInfo("t2x:sys:wearing", "Wearing status", T2xSystem, T2C.WearingStatusText(ws[2]));

        if (Has2(FT2.RepeatTapTrainingMode))
        {
            Actions.Add(new ActionSetting("t2x:sys:tap:start", "Repeat-tap training mode", T2xSystem, "Start",
                c => T2xSend([T2C.SysSetStatus, T2C.SysRepeatTap, 0x00], c)) { Description = "Practise repeated taps; each one is shown." });
            Actions.Add(new ActionSetting("t2x:sys:tap:finish", "Repeat-tap training mode", T2xSystem, "Finish",
                c => T2xSend([T2C.SysSetStatus, T2C.SysRepeatTap, 0x01], c)));
            if (await Q2([T2C.SysGetStatus, T2C.SysRepeatTap], T2C.SysRetStatus, ct) is { Length: >= 3 } s)
                SetInfo("t2x:sys:tap", "Repeat-tap training", T2xSystem, s[2] == 0x00 ? "In training mode" : "Not in training mode");
        }

        if (Has2(FT2.AutoVolumeOptimizer))
            await T2xAddSystemToggle(T2C.SysAutoVolumeOptimizer, "t2x:sys:avo", "Auto volume optimizer", ct);

        if (Has2(FT2.AutoVolumeWithLimitation))
        {
            var t = new ToggleSetting("t2x:sys:avl", "Auto volume (with limitation)", T2xSystem,
                (on, c) => T2xSend([T2C.SysSetParam, T2C.SysAutoVolumeLimit, T2C.OnOff(on)], c));
            if (await Q2([T2C.SysGetParam, T2C.SysAutoVolumeLimit], T2C.SysRetParam, ct) is { } p) T2xApplyAutoVolumeLimit(p, t, raise: false);
            await T2xReadSystemEnabled(T2C.SysAutoVolumeLimit, t, ct);
            Toggles.Add(t);
        }

        if (Has2(FT2.SonyVoiceAssistant))
        {
            string langs = "";
            if (await Q2([T2C.SysGetCap, T2C.SysSvaLanguage], T2C.SysRetCap, ct) is { } cap && T2C.ParseSvaLanguages(cap) is { Length: > 0 } l)
                langs = " (available: " + string.Join(", ", l.Select(T2C.LanguageName)) + ")";
            if (await Q2([T2C.SysGetParam, T2C.SysSvaLanguage], T2C.SysRetParam, ct) is { Length: >= 3 } p)
                SetInfo("t2x:sys:sva:lang", "Sony Voice Assistant language", T2xSystem, T2C.LanguageName(p[2]) + langs);
            Toggles.Add(new ToggleSetting("t2x:sys:sva", "Sony Voice Assistant", T2xSystem,
                (on, c) => T2xSend([T2C.SysSetParam, T2C.SysSvaCommand, T2C.OnOff(on)], c)));
        }

        if (Has2(FT2.WearingPosition) || Has2(FT2.WearingPositionWithoutFittingSupporter))
        {
            if (await Q2([T2C.SysGetCap, T2C.SysWearingDeviceInfo], T2C.SysRetCap, ct) is { Length: >= 4 } wd)
                Trace($"Wearing device info: shape {(wd[2] == 0 ? "canal" : wd[2] == 1 ? "open ring driver" : $"0x{wd[2]:X2}")}, value {(sbyte)wd[3]}");
            var a = new ActionSetting("t2x:sys:wearpos", "Wearing position check", T2xSystem, "Check",
                c => T2xSend([T2C.SysSetParam, T2C.SysWearingPosition, 0x00], c))
            { Description = "Checks how the earbuds sit. See Wearing position." };
            if (await Q2([T2C.SysGetStatus, T2C.SysWearingPosition], T2C.SysRetStatus, ct) is { Length: >= 3 } s) a.Enabled = s[2] == T2C.Enable;
            Actions.Add(a);
        }

        if (Has2(FT2.LinkAutoSwitchForSpeaker))
        {
            Actions.Add(new ActionSetting("t2x:sys:link:reg", "Link auto switch: this phone/PC", T2xConnections, "Register",
                c => T2xSend([T2C.SysSetParam, T2C.SysLinkSpeaker, 0x00], c)));
            Actions.Add(new ActionSetting("t2x:sys:link:unreg", "Link auto switch: this phone/PC", T2xConnections, "Unregister",
                c => T2xSend([T2C.SysSetParam, T2C.SysLinkSpeaker, 0x01], c)));
            if (await Q2([T2C.SysGetParam, T2C.SysLinkSpeaker], T2C.SysRetParam, ct) is { } p) T2xApplyLinkSpeakerList(p);
            if (await Q2([T2C.SysGetStatus, T2C.SysLinkSpeaker], T2C.SysRetStatus, ct) is { Length: 6 } s)
                Trace($"Link auto switch: {(s[2] == T2C.Enable ? "enabled" : "disabled")}, stereo pair {(s[3] == T2C.On ? "on" : "off")}, partner {(s[4] << 8) | s[5]}");
        }

        if (Has2(FT2.LinkAutoSwitchForHeadsets))
        {
            var t = new ToggleSetting("t2x:sys:linkhs", "Link auto switch", T2xConnections,
                (on, c) => T2xSend(T2C.SetLinkHeadsets(on, _t2xLinkHeadsetsValue), c));
            if (await Q2([T2C.SysGetParam, T2C.SysLinkHeadsets], T2C.SysRetParam, ct) is { } p && T2C.ParseLinkHeadsets(p) is { } lh)
            { t.Value = lh.On; _t2xLinkHeadsetsValue = lh.Value; }
            await T2xReadSystemEnabled(T2C.SysLinkHeadsets, t, ct);
            Toggles.Add(t);
        }

        if (Has2(FT2.MicOnOffByHeadphoneOperation))
        {
            _t2xUsesMicOnOff = true;
            string micTitle = "Mute microphone with a headphone operation";
            if (await Q2([T2C.SysGetCap, T2C.SysMicOnOff], T2C.SysRetCap, ct) is { Length: 3 } cap)
                micTitle = cap[2] switch
                {
                    0x00 => "Mute microphone with the touch sensor", 0x01 => "Mute microphone with a button",
                    0x02 => "Mute microphone by tapping your face", _ => micTitle,
                };
            var mic = new ToggleSetting("t2x:sys:mic", micTitle, T2xSystem,
                async (on, c) => { await T2xSend(T2C.SetMicOnOff(on, _t2xMicSound), c); _t2xMicControl = on; });
            var snd = new ToggleSetting("t2x:sys:micsound", "Sound when the microphone is muted", T2xSystem,
                async (on, c) => { await T2xSend(T2C.SetMicOnOff(_t2xMicControl, on), c); _t2xMicSound = on; });
            if (await Q2([T2C.SysGetParam, T2C.SysMicOnOff], T2C.SysRetParam, ct) is { } p && T2C.ParseMicOnOff(p) is { } m)
            { _t2xMicControl = mic.Value = m.MicControl; _t2xMicSound = snd.Value = m.MicOffSound; }
            if (await Q2([T2C.SysGetStatus, T2C.SysMicOnOff], T2C.SysRetStatus, ct) is { Length: >= 3 } s)
                mic.Enabled = snd.Enabled = s[2] == T2C.Enable;
            Toggles.Add(mic);
            Toggles.Add(snd);
        }
        else if (Has2(FT2.FunctionChange))
        {
            byte[] fns = [];
            if (await Q2([T2C.SysGetCap, T2C.SysFunctionChange], T2C.SysRetCap, ct) is { } cap && T2C.ParseSystemList(cap, T2C.SysFunctionChange) is { } f) fns = f;
            await T2xAddSystemChoice(T2C.SysFunctionChange, "t2x:sys:fn", "Input (function)", T2xSystem,
                fns.Select(x => new Choice(x, T2C.PlaybackFunctionName(x))).ToList(), ct);
        }

        if (Has2(FT2.LightingMode))
        {
            byte[] modes = [];
            if (await Q2([T2C.SysGetCap, T2C.SysLightingMode], T2C.SysRetCap, ct) is { } cap && T2C.ParseSystemList(cap, T2C.SysLightingMode) is { } m) modes = m;
            await T2xAddSystemChoice(T2C.SysLightingMode, "t2x:sys:light", "Lighting mode", T2xLighting,
                modes.Select(x => new Choice(x, T2C.LightingModeName(x))).ToList(), ct);
        }

        if (Has2(FT2.LightingDefaultColor))
        {
            byte[] types = [];
            if (await Q2([T2C.SysGetCap, T2C.SysLightingColorType], T2C.SysRetCap, ct) is { } cap && T2C.ParseSystemList(cap, T2C.SysLightingColorType) is { } t) types = t;
            await T2xAddSystemChoice(T2C.SysLightingColorType, "t2x:sys:color", "Default lighting colour", T2xLighting,
                types.Select(x => new Choice(x, T2C.LightingColorTypeName(x))).ToList(), ct);
            if (await Q2([T2C.SysGetParam, T2C.SysLightingCustomColor], T2C.SysRetParam, ct) is { } p && T2C.ParseCustomColor(p) is { } rgb)
                (_t2xRed, _t2xGreen, _t2xBlue) = rgb;
            Sliders.Add(new SliderSetting("t2x:sys:rgb:r", "Custom colour: red", T2xLighting, 0, 255,
                async (v, c) => { await T2xSend(T2C.SetCustomColor((byte)v, _t2xGreen, _t2xBlue), c); _t2xRed = (byte)v; }) { Value = _t2xRed });
            Sliders.Add(new SliderSetting("t2x:sys:rgb:g", "Custom colour: green", T2xLighting, 0, 255,
                async (v, c) => { await T2xSend(T2C.SetCustomColor(_t2xRed, (byte)v, _t2xBlue), c); _t2xGreen = (byte)v; }) { Value = _t2xGreen });
            Sliders.Add(new SliderSetting("t2x:sys:rgb:b", "Custom colour: blue", T2xLighting, 0, 255,
                async (v, c) => { await T2xSend(T2C.SetCustomColor(_t2xRed, _t2xGreen, (byte)v), c); _t2xBlue = (byte)v; }) { Value = _t2xBlue });
        }
    }

    private async Task T2xAddSystemToggle(byte type, string key, string title, CancellationToken ct)
    {
        var t = new ToggleSetting(key, title, T2xSystem, (on, c) => T2xSend([T2C.SysSetParam, type, T2C.OnOff(on)], c));
        if (await Q2([T2C.SysGetParam, type], T2C.SysRetParam, ct) is { Length: >= 3 } p) t.Value = p[2] == T2C.On;
        await T2xReadSystemEnabled(type, t, ct);
        Toggles.Add(t);
    }

    private async Task T2xAddSystemChoice(byte type, string key, string title, string cat, List<Choice> options, CancellationToken ct)
    {
        byte current = 0;
        bool known = false;
        if (await Q2([T2C.SysGetParam, type], T2C.SysRetParam, ct) is { Length: 3 } p) { current = p[2]; known = true; }
        if (known && options.All(o => o.Value != current)) options.Insert(0, new Choice(current, $"0x{current:X2}"));
        if (options.Count == 0) { Trace($"{title}: no options advertised"); return; }
        var c = new ChoiceSetting(key, title, cat, options, (v, token) => T2xSend([T2C.SysSetParam, type, v], token)) { Value = current };
        if (await Q2([T2C.SysGetStatus, type], T2C.SysRetStatus, ct) is { Length: 3 } s) c.Enabled = s[2] == T2C.Enable;
        Choices.Add(c);
    }

    private async Task T2xReadSystemEnabled(byte type, ToggleSetting t, CancellationToken ct)
    {
        if (await Q2([T2C.SysGetStatus, type], T2C.SysRetStatus, ct) is { Length: 3 } s) t.Enabled = s[2] == T2C.Enable;
    }

    private void T2xApplyAutoVolumeLimit(byte[] p, ToggleSetting? t, bool raise)
    {
        if (T2C.ParseAutoVolumeLimit(p) is not { } a) return;
        if (t != null) { t.Value = a.On; if (raise) RaiseChanged(t.Key); }
        SetInfo("t2x:sys:avl:limit", "Auto volume limitation", T2xSystem, a.LimitedBySafeVolume ? "Limited by safe volume control" : "None");
    }

    private void T2xApplyLinkSpeakerList(byte[] p)
    {
        if (T2C.ParseLinkSpeakerList(p) is not { } list) return;
        SetInfo("t2x:sys:link:list", "Link auto switch: registered devices", T2xConnections,
            list.Count == 0 ? "None" : string.Join(", ", list));
    }

    private List<ChoiceSetting> T2xQaSlots() =>
        Choices.Where(c => c.Key.StartsWith("plat:qa:", StringComparison.Ordinal) && int.TryParse(c.Key.AsSpan(8), out _))
            .OrderBy(c => int.Parse(c.Key.AsSpan(8))).ToList();

    private List<ChoiceSetting> T2xAssignableKeys()
    {
        static List<ChoiceSetting> Of(List<ChoiceSetting> all, string prefix) =>
            all.Where(c => c.Key.StartsWith(prefix, StringComparison.Ordinal) && int.TryParse(c.Key.AsSpan(prefix.Length), out _))
               .OrderBy(c => int.Parse(c.Key.AsSpan(prefix.Length))).ToList();
        if (!Has1(FT1.AssignableSetting)) return [];
        var keys = Of(Choices, "sys:3:");
        return keys.Count > 0 ? keys : Of(Choices, "sys:14:");
    }

    private static string T2xSlotTitle(ChoiceSetting c) =>
        c.Title.StartsWith("Quick Access: ", StringComparison.Ordinal) ? c.Title["Quick Access: ".Length..] : c.Title;

    private Task T2xInitQuickAccessEasyAsync(CancellationToken ct)
    {
        if (!Has2(FT2.QuickAccessEasySetting)) return Task.CompletedTask;

        var slots = T2xQaSlots();
        var apps = slots.SelectMany(c => c.Options).Where(o => o.Value != 0x00).DistinctBy(o => o.Value).ToList();
        if (apps.Count == 0) apps.Add(new Choice(0x01, "Spotify Tap"));
        List<Choice> slotOptions;
        byte[] current;
        if (slots.Count > 0)
        {
            slotOptions = slots.Select((c, i) => new Choice((byte)i, T2xSlotTitle(c))).ToList();
            current = slots.Select(c => c.Value).ToArray();
        }
        else
        {
            Trace("Quick Access easy setting: the gesture slots are unknown, assuming double tap and triple tap");
            slotOptions = [new(0x00, "Double tap"), new(0x01, "Triple tap")];
            current = _t2xQaesFallback = [0x00, 0x00];
        }

        var app = new ChoiceSetting("t2x:sys:qaes:app", "Quick Access easy setup: app", T2xQuickAccess, apps,
            (_, _) => Task.CompletedTask) { Value = apps[0].Value };
        Choices.Add(app);
        Choices.Add(new ChoiceSetting("t2x:sys:qaes:slot", "Quick Access easy setup: gesture", T2xQuickAccess, slotOptions,
            (_, _) => Task.CompletedTask) { Value = (byte)T2C.PickQuickAccessSlot(current, app.Value) });

        var keys = T2xAssignableKeys();
        var keyOptions = new List<Choice> { new(0xFF, "Leave the key functions as they are") };
        for (int k = 0; k < keys.Count; k++)
            if (T2C.PickQuickAccessPreset(keys[k].Options.Select(o => o.Value), keys[k].Value) != null)
                keyOptions.Add(new Choice((byte)k, keys[k].Title.EndsWith(" function", StringComparison.Ordinal) ? keys[k].Title[..^9] : keys[k].Title));
        if (keyOptions.Count > 1)
        {
            bool already = keys.Any(k => T2C.IsQuickAccessPreset(k.Value));
            Choices.Add(new ChoiceSetting("t2x:sys:qaes:key", "Quick Access easy setup: key", T2xQuickAccess, keyOptions,
                (_, _) => Task.CompletedTask) { Value = already ? (byte)0xFF : keyOptions[1].Value });
        }

        if (Toggles.Find(t => t.Key == "snd:sar:gatt") is { } gatt)
            Toggles.Add(new ToggleSetting("t2x:sys:qaes:gatt", "Quick Access easy setup: allow Bluetooth LE (GATT) connection",
                T2xQuickAccess, (_, _) => Task.CompletedTask) { Value = gatt.Value });

        Actions.Add(new ActionSetting("t2x:sys:qaes:apply", "Quick Access easy setup", T2xQuickAccess, "Set up",
            T2xRunQuickAccessEasyAsync)
        {
            Description = "Sets the chosen app, gesture and key in one step.",
        });
        SetInfo("t2x:sys:qaes:result", "Quick Access easy setup", T2xQuickAccess, "Not run yet");
        return Task.CompletedTask;
    }

    private async Task T2xRunQuickAccessEasyAsync(CancellationToken ct)
    {
        byte app = Choices.Find(c => c.Key == "t2x:sys:qaes:app")?.Value ?? 0x01;
        int slot = Choices.Find(c => c.Key == "t2x:sys:qaes:slot")?.Value ?? 0;
        var slots = T2xQaSlots();
        byte[] functions = slots.Count > 0 ? slots.Select(c => c.Value).ToArray() : (byte[])_t2xQaesFallback.Clone();
        if (slot >= functions.Length) throw new InvalidOperationException("That Quick Access gesture is not available.");
        functions[slot] = app;

        var keys = T2xAssignableKeys();
        byte[] presets = keys.Select(c => c.Value).ToArray();
        int key = Choices.Find(c => c.Key == "t2x:sys:qaes:key")?.Value is { } kv and not 0xFF ? kv : -1;
        byte preset = 0;
        if (key >= 0 && key < keys.Count &&
            T2C.PickQuickAccessPreset(keys[key].Options.Select(o => o.Value), keys[key].Value) is { } pr)
            presets[key] = preset = pr;
        else key = -1;

        bool gatt = Toggles.Find(t => t.Key == "t2x:sys:qaes:gatt")?.Value ?? false;
        _t2xQaesPending = (slot, app, key, preset);
        SetInfo("t2x:sys:qaes:result", "Quick Access easy setup", T2xQuickAccess, "Sent, waiting for the headset (confirm on it if asked)");
        await T2xSend(T2C.QuickAccessEasySetting(gatt, presets, functions), ct);
    }

    private void T2xOnQuickAccessEasyResult(byte result)
    {
        var pending = _t2xQaesPending;
        _t2xQaesPending = null;
        string text = T2C.QuickAccessEasyResultText(result);
        if (result == 0x00 && pending is { } pd)
        {
            string appName = Choices.Find(c => c.Key == "t2x:sys:qaes:app")?.Options.FirstOrDefault(o => o.Value == pd.App)?.Label ?? $"App 0x{pd.App:X2}";
            string gesture = Choices.Find(c => c.Key == "t2x:sys:qaes:slot")?.Options.FirstOrDefault(o => o.Value == pd.Slot)?.Label ?? $"gesture {pd.Slot + 1}";
            text = $"Done: {appName} on {gesture}";
            if (pd.Slot < _t2xQaesFallback.Length) _t2xQaesFallback[pd.Slot] = pd.App;
            T2xSyncAfterQuickAccessEasy(pd.Key, pd.Preset);
        }
        SetInfo("t2x:sys:qaes:result", "Quick Access easy setup", T2xQuickAccess, text);
    }

    private void T2xSyncAfterQuickAccessEasy(int key, byte preset)
    {
        _ = Task.Run(async () =>
        {
            try
            {
                if (T2xQaSlots().Count > 0) await Session.SendAsync(DataType.DataMdr, [0xF6, 0x0D]).ConfigureAwait(false);
                var keys = T2xAssignableKeys();
                if (key >= 0 && key < keys.Count && keys[key].Value != preset)
                {
                    await SetChoiceAsync(keys[key], preset).ConfigureAwait(false);
                    keys[key].Value = preset;
                    RaiseChanged(keys[key].Key);
                }
            }
            catch (Exception ex) { Trace($"Could not refresh the Quick Access settings: {ex.Message}"); }
        });
    }

    public override bool HasUsbBrowser => Has2(FT2.UsbBrowser);

    private async Task T2xInitUsbAsync(CancellationToken ct)
    {
        if (!HasUsbBrowser) return;
        if (await Q2([T2C.SysGetCap, T2C.SysUsbBrowser], T2C.SysRetCap, ct) is { } cap && T2C.ParseUsbItemsPerRequest(cap) is { } n && n > 0)
            _t2xUsbBatch = Math.Min(n, 255);
        if (await Q2([T2C.SysGetStatus, T2C.SysUsbBrowser], T2C.SysRetStatus, ct) is { Length: 3 } s)
            _t2xUsbAvailable = s[2] == T2C.Enable;
        if (_t2xUsbAvailable != false && await T2xUsbQueryAsync(T2C.UsbInfoCurrentDirectoryStatus, ct) is { } cs &&
            T2C.ParseUsbLayerState(cs) is { } st)
            _t2xUsbLayer = st;
        T2xUpdateUsbStatus();
    }

    public override async Task<IReadOnlyList<UsbItem>> BrowseUsbFoldersAsync(CancellationToken ct = default)
    {
        T2xRequireUsb();
        await _t2xUsbLock.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            await T2xUsbCommandAsync(T2C.UsbBrowseDirectories(), T2C.UsbCmdBrowseDirectories, null, ct).ConfigureAwait(false);
            _t2xUsbOpenFolder = -1;
            if (await T2xUsbQueryAsync(T2C.UsbInfoDirectoryStatus, ct).ConfigureAwait(false) is { } ds && T2C.ParseUsbLayerState(ds) is { } st)
                T2xApplyUsbLayer(st);
            var items = await T2xUsbCollectAsync(false, -1, ct).ConfigureAwait(false);
            lock (_t2xUsbSync)
            {
                _t2xUsbFolderNames.Clear();
                foreach (var f in items) _t2xUsbFolderNames[f.Index] = f.Name;
            }
            T2xUpdateUsbStatus();
            return items;
        }
        finally { _t2xUsbLock.Release(); }
    }

    public override async Task<IReadOnlyList<UsbItem>> BrowseUsbFilesAsync(UsbItem folder, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(folder);
        if (!folder.IsFolder) throw new ArgumentException("Choose a folder, not a file.", nameof(folder));
        T2xRequireUsb();
        await _t2xUsbLock.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            await T2xUsbOpenFolderAsync(folder.Index, ct).ConfigureAwait(false);
            var items = await T2xUsbCollectAsync(true, folder.Index, ct).ConfigureAwait(false);
            lock (_t2xUsbSync)
            {
                _t2xUsbFolderNames.TryAdd(folder.Index, folder.Name);
                foreach (var f in items) _t2xUsbFileNames[(f.Folder, f.Index)] = f.Name;
            }
            T2xUpdateUsbStatus();
            return items;
        }
        finally { _t2xUsbLock.Release(); }
    }

    public override async Task PlayUsbItemAsync(UsbItem file, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(file);
        if (file.IsFolder) throw new ArgumentException("Choose a file, not a folder.", nameof(file));
        T2xRequireUsb();
        await _t2xUsbLock.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (_t2xUsbOpenFolder != file.Folder) await T2xUsbOpenFolderAsync(file.Folder, ct).ConfigureAwait(false);
            lock (_t2xUsbSync) _t2xUsbFileNames[(file.Folder, file.Index)] = file.Name;
            await T2xUsbCommandAsync(T2C.UsbPlayItem(file.Index), T2C.UsbCmdPlayItem, file.Index, ct).ConfigureAwait(false);
            _t2xUsbLayer = new T2C.UsbLayerState(T2C.UsbInfoCurrentDirectoryStatus, T2C.UsbLayerPlaying, file.Folder, file.Index);
            if (await T2xUsbQueryAsync(T2C.UsbInfoCurrentDirectoryStatus, ct).ConfigureAwait(false) is { } cs && T2C.ParseUsbLayerState(cs) is { } st)
                _t2xUsbLayer = st;
            T2xUpdateUsbStatus();
        }
        finally { _t2xUsbLock.Release(); }
    }

    private void T2xRequireUsb()
    {
        if (!HasUsbBrowser) throw new NotSupportedException("This device has no USB music browser.");
        if (_t2xUsbAvailable == false)
            throw new InvalidOperationException("No USB drive is available. Plug one in and select the USB input.");
    }

    private async Task T2xUsbOpenFolderAsync(int folder, CancellationToken ct)
    {
        _t2xUsbOpenFolder = -1;
        await T2xUsbCommandAsync(T2C.UsbBrowseFiles(folder), T2C.UsbCmdBrowseFiles, folder, ct).ConfigureAwait(false);
        _t2xUsbOpenFolder = folder;
        if (await T2xUsbQueryAsync(T2C.UsbInfoCurrentDirectoryStatus, ct).ConfigureAwait(false) is { } cs && T2C.ParseUsbLayerState(cs) is { } st)
            T2xApplyUsbLayer(st);
    }

    private async Task T2xUsbCommandAsync(byte[] payload, byte cmd, int? index, CancellationToken ct)
    {
        MdrMessage reply;
        try
        {
            reply = await Session.RequestAsync(DataType.DataMdrNo2, payload,
                m => m.Type is DataType.DataMdrNo2 or DataType.ShotMdrNo2 && T2C.ParseUsbCommandResult(m.Payload) is { } r &&
                     r.Command == cmd && (index == null || r.Index == index),
                TimeSpan.FromSeconds(5), ct).ConfigureAwait(false);
        }
        catch (TimeoutException)
        {
            throw new TimeoutException($"The device did not answer the request to {T2C.UsbCommandName(cmd)}.");
        }
        if (T2C.ParseUsbCommandResult(reply.Payload) is not { Accepted: true })
        {
            T2xSetUsbStatus($"The device declined to {T2C.UsbCommandName(cmd)}");
            throw new InvalidOperationException($"The device declined to {T2C.UsbCommandName(cmd)}.");
        }
    }

    private async Task<byte[]?> T2xUsbQueryAsync(byte info, CancellationToken ct)
    {
        try
        {
            var m = await Session.RequestAsync(DataType.DataMdrNo2, T2C.UsbGetInfo(info),
                x => x.Type is DataType.DataMdrNo2 or DataType.ShotMdrNo2 && x.Payload.Length >= 3 &&
                     x.Payload[0] == T2C.SysRetExt && x.Payload[1] == T2C.SysUsbBrowser && x.Payload[2] == info,
                TimeSpan.FromSeconds(3), ct).ConfigureAwait(false);
            return m.Payload;
        }
        catch (TimeoutException)
        {
            Trace($"No reply to {Convert.ToHexString(T2C.UsbGetInfo(info))}");
            return null;
        }
    }

    private async Task<IReadOnlyList<UsbItem>> T2xUsbCollectAsync(bool files, int folder, CancellationToken ct)
    {
        if (await T2xUsbQueryAsync(T2C.UsbInfoSize, ct).ConfigureAwait(false) is not { } sp || T2C.ParseUsbSize(sp) is not { } size)
        {
            T2xSetUsbStatus("Could not read the number of items on the USB drive");
            throw new InvalidOperationException("The device did not report how many items the USB drive holds.");
        }
        var collector = new T2C.UsbListCollector(files, folder, size, _t2xUsbBatch);
        lock (_t2xUsbSync) _t2xUsbCollector = collector;
        try
        {
            int timeouts = 0;
            while (true)
            {
                TaskCompletionSource<bool> done;
                int start;
                lock (_t2xUsbSync)
                {
                    if (collector.NextRequest() is not { } next) break;
                    start = next;
                    _t2xUsbChunkDone = done = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                }
                await T2xSend(T2C.UsbRequestItems(start), ct).ConfigureAwait(false);
                try
                {
                    await done.Task.WaitAsync(TimeSpan.FromSeconds(5), ct).ConfigureAwait(false);
                    timeouts = 0;
                }
                catch (TimeoutException)
                {
                    if (++timeouts >= 2) break;
                }
            }
        }
        finally
        {
            lock (_t2xUsbSync) { _t2xUsbCollector = null; _t2xUsbChunkDone = null; }
        }
        lock (_t2xUsbSync)
        {
            if (collector.Failed)
            {
                T2xSetUsbStatus("The device stopped listing the USB drive");
                throw new InvalidOperationException("The device declined to list the USB drive, or sent an inconsistent list.");
            }
            if (!collector.IsComplete)
                Trace($"USB listing incomplete: {collector.Received} of {collector.Size} items arrived");
            return collector.Items;
        }
    }

    private void T2xApplyUsbLayer(T2C.UsbLayerState st)
    {
        if (st.Info == T2C.UsbInfoDirectoryStatus && _t2xUsbLayer is { File: { } f } prev && prev.Folder == st.Folder && prev.Layer == st.Layer)
            st = st with { File = f };
        _t2xUsbLayer = st;
        T2xUpdateUsbStatus();
    }

    private void T2xUpdateUsbStatus()
    {
        if (_t2xUsbAvailable == false) { T2xSetUsbStatus("No USB drive (or the USB input is not selected)"); return; }
        if (_t2xUsbLayer is not { } st || st.Layer == T2C.UsbLayerNotSelected) { T2xSetUsbStatus("USB drive ready"); return; }
        string where;
        lock (_t2xUsbSync)
        {
            string folder = _t2xUsbFolderNames.TryGetValue(st.Folder, out var fn) ? fn : $"folder {st.Folder + 1}";
            if (st.File is { } file)
                where = (_t2xUsbFileNames.TryGetValue((st.Folder, file), out var name) ? name : $"file {file + 1}") + $" ({folder})";
            else where = folder;
        }
        T2xSetUsbStatus($"{T2C.UsbLayerText(st.Layer)}: {where}");
    }

    private void T2xSetUsbStatus(string text)
    {
        if (UsbStatus == text) return;
        UsbStatus = text;
        RaiseChanged("Usb");
    }

    private bool HandleTable2ExtrasMessage(MdrMessage msg)
    {
        if (msg.Type is not (DataType.DataMdrNo2 or DataType.ShotMdrNo2)) return false;
        var p = msg.Payload;
        if (p.Length < 2) return false;
        try
        {
            if (HandleAuracastMessage(p)) return true;
            return p[0] switch
            {
                T2C.PowerNtfyStatus or T2C.PowerNtfyParam => T2xOnPower(p),
                T2C.PeriNtfyParam => T2xOnPeriList(p),
                T2C.PeriNtfyStatus when p[1] == T2C.PeriClassicCodReason => T2xApplyPeriStatus(p),
                T2C.PeriNtfyExt => T2xOnPeriResult(p),
                T2C.VgNtfyParam => T2xOnVoiceGuidance(p),
                T2C.SlNtfyStatus or T2C.SlNtfyParam => T2xOnSafeListening(p),
                T2C.LeaNtfyStatus or T2C.LeaNtfyParam => T2xOnLea(p),
                T2C.PartyNtfyStatus or T2C.PartyNtfyParam => T2xOnParty(p),
                T2C.SysNtfyStatus or T2C.SysNtfyParam => T2xOnSystem(p),
                T2C.SysRetExt or T2C.SysNtfyExt => T2xOnSystemExt(p),
                _ => false,
            };
        }
        catch (Exception ex)
        {
            Trace($"Could not decode table-2 notification {Convert.ToHexString(p)}: {ex.Message}");
            return false;
        }
    }

    private bool T2xOnPower(byte[] p)
    {
        if (p[1] is not (T2C.PowerUsbSubmersion or T2C.PowerUsbOverheat) || p.Length < 3) return false;
        if (p[0] == T2C.PowerNtfyParam) { Trace($"Power request result (type {p[1]}): {(p[2] == 0 ? "accepted" : "declined")}"); return true; }
        if (p[1] == T2C.PowerUsbSubmersion)
        {
            var title = Infos.Find(i => i.Key == "t2x:pow:submersion")?.Title ?? "USB port moisture";
            SetInfo("t2x:pow:submersion", title, T2xPower, T2C.UsbSubmersionText(p[2]));
        }
        else SetInfo("t2x:pow:overheat", "USB connector temperature", T2xPower, T2C.UsbOverheatText(p[2]));
        return true;
    }

    private bool T2xOnPeriList(byte[] p)
    {
        if (!T2C.IsPeriListType(p[1])) return false;
        Trace($"Paired-device list update {Convert.ToHexString(p)}");
        T2xApplyDeviceList(p);
        return true;
    }

    private bool T2xOnPeriResult(byte[] p)
    {
        if (T2C.ParsePeriExtNotify(p) is not { } r) { Trace($"Unknown device-management result {Convert.ToHexString(p)}"); return true; }
        string name = PairedDevices.Find(d => d.Address.Equals(r.Address, StringComparison.OrdinalIgnoreCase))?.Name ?? r.Address;
        string text = r.Action == null ? T2C.SourceSwitchResultText(r.Result) : T2C.PeriResultText(r.Result);
        Trace($"Device {name}: {text}");
        SetInfo("t2x:peri:last", "Last device operation", T2xConnections, $"{name}: {text}");
        if (r.Success) T2xRefreshDevicesLater();
        RaiseChanged(nameof(PairedDevices));
        return true;
    }

    private bool T2xOnVoiceGuidance(byte[] p)
    {
        if (p[1] == 0x02 && p.Length >= 4 && Choices.Find(c => c.Key == "t2x:vg:lang") is { } c)
        {
            c.Value = p[3];
            RaiseChanged(c.Key);
        }
        return false;
    }

    private bool T2xOnSafeListening(byte[] p)
    {
        byte type = p[1];
        if (p[0] == T2C.SlNtfyStatus)
        {
            if (type <= T2C.SlTws2) { T2xApplySafeListeningStatus(p); return true; }
            if (type == T2C.SlSafeVolume && p.Length >= 3 && Choices.Find(c => c.Key == "t2x:sl:who") is { } who)
            { who.Value = p[2]; RaiseChanged(who.Key); return true; }
            if (type == T2C.SlMaxVolume && p.Length >= 3 && Toggles.Find(t => t.Key == "t2x:sl:maxvol:on") is { } mt)
            { mt.Value = p[2] == T2C.On; RaiseChanged(mt.Key); return true; }
        }
        else
        {
            if (type <= T2C.SlTws2) { Trace($"Safe listening parameter {Convert.ToHexString(p)}"); return true; }
            if (T2C.ParseSafeVolumeNotify(p) is { } svc)
            {
                _t2xSvcActive = svc.LimitingActive;
                if (Toggles.Find(t => t.Key == "t2x:sl:svc") is { } st) { st.Value = svc.Enabled; RaiseChanged(st.Key); }
                SetInfo("t2x:sl:svc:active", "Safe volume control", T2xSafe,
                    !svc.Enabled ? "Off" : svc.LimitingActive ? "Limiting volume" : "On (not limiting)");
                return true;
            }
            if (type == T2C.SlMaxVolume && p.Length >= 3 && p[2] <= 4 && Sliders.Find(s => s.Key == "t2x:sl:maxvol:level") is { } sl)
            { sl.Value = p[2]; RaiseChanged(sl.Key); return true; }
        }
        Trace($"Unhandled safe-listening notification {Convert.ToHexString(p)}");
        return false;
    }

    private bool T2xOnLea(byte[] p)
    {
        if (p.Length < 3) return false;
        if (p[1] == T2C.LeaLinkAutoSwitchUnavailable && p[0] == T2C.LeaNtfyStatus)
        {
            SetInfo("t2x:lea:linkauto", "Link auto switch with LE Audio", T2xLea, T2C.UnavailableReasonText(p[2]));
            return true;
        }
        if (p[1] == T2C.LeaPas && p[0] == T2C.LeaNtfyStatus && p.Length == 4) { T2xApplyPasStatus(p); return true; }
        if (p[1] != T2C.LeaConnectionMode) { Trace($"LE Audio notification {Convert.ToHexString(p)}"); return false; }
        var c = Choices.Find(x => x.Key == "t2x:lea:mode");
        if (p[0] == T2C.LeaNtfyStatus) { if (c != null) { c.Enabled = p[2] == T2C.Enable; RaiseChanged(c.Key); } }
        else
        {
            if (c != null) { c.Value = p[2]; RaiseChanged(c.Key); }
            if (p.Length >= 4) _t2xLeaResult = p[3];
        }
        T2xUpdateLeaInfo();
        return true;
    }

    private void T2xApplyPasStatus(byte[] p)
    {
        string stream = V2PlatformCodec.LeaStreamingName(p[3]);
        SetInfo("t2x:lea:pas:stream", "LE Audio streaming", T2xLea,
            p[2] == T2C.Enable ? char.ToUpperInvariant(stream[0]) + stream[1..] : "LE Audio unavailable");
    }

    private bool T2xOnParty(byte[] p)
    {
        byte type = p[1];
        if (p[0] == T2C.PartyNtfyStatus)
        {
            if (type is T2C.PartyDj or T2C.PartyDjWithReason) { T2xApplyDjStatus(p); return true; }
            if (type is T2C.PartyKaraoke or T2C.PartyKaraokeWithReason) { T2xApplyKaraokeStatus(p); return true; }
            if (type == T2C.PartyIllumination && p.Length == 3 && Choices.Find(c => c.Key == "t2x:party:illum") is { } il)
            { il.Enabled = p[2] == T2C.Enable; RaiseChanged(il.Key); return true; }
        }
        else
        {
            if (T2C.ParseDjParam(p) is { } dj)
            {
                _t2xDjParams = dj.Params;
                if (Choices.Find(c => c.Key == "t2x:party:dj") is { } d) { d.Value = dj.Effect; RaiseChanged(d.Key); }
                return true;
            }
            if (T2C.ParseKaraokeParam(p) is { } kp) { T2xApplyKaraokeParam(kp.Values, kp.Score, raise: true); return true; }
            if (type == T2C.PartyIllumination && p.Length == 3 && Choices.Find(c => c.Key == "t2x:party:illum") is { } il)
            { il.Value = p[2]; RaiseChanged(il.Key); return true; }
            if (type == T2C.PartyLiveKaraoke && p.Length == 3 && Toggles.Find(t => t.Key == "t2x:party:live") is { } lk)
            { lk.Value = p[2] == T2C.On; RaiseChanged(lk.Key); return true; }
        }
        Trace($"Unhandled party notification {Convert.ToHexString(p)}");
        return false;
    }

    private string? T2xSystemKey(byte type) => type switch
    {
        T2C.SysAutoVolumeOptimizer => "t2x:sys:avo",
        T2C.SysAutoVolumeLimit => "t2x:sys:avl",
        T2C.SysLinkHeadsets => "t2x:sys:linkhs",
        T2C.SysFunctionChange when !_t2xUsesMicOnOff => "t2x:sys:fn",
        T2C.SysLightingMode => "t2x:sys:light",
        T2C.SysLightingColorType => "t2x:sys:color",
        _ => null,
    };

    private bool T2xOnSystem(byte[] p)
    {
        if (p.Length < 3) return false;
        byte type = p[1];
        if (p[0] == T2C.SysNtfyStatus)
        {
            switch (type)
            {
                case T2C.SysWearingStatus:
                    SetInfo("t2x:sys:wearing", "Wearing status", T2xSystem, T2C.WearingStatusText(p[2])); return true;
                case T2C.SysRepeatTap:
                    SetInfo("t2x:sys:tap", "Repeat-tap training", T2xSystem, p[2] == 0x00 ? "In training mode" : "Not in training mode"); return true;
                case T2C.SysWearingPosition when Actions.Find(a => a.Key == "t2x:sys:wearpos") is { } wp:
                    wp.Enabled = p[2] == T2C.Enable; RaiseChanged(wp.Key); return true;
                case T2C.SysMicOnOff when _t2xUsesMicOnOff:
                    foreach (var t in Toggles.Where(t => t.Key is "t2x:sys:mic" or "t2x:sys:micsound")) { t.Enabled = p[2] == T2C.Enable; RaiseChanged(t.Key); }
                    return true;
                case T2C.SysUsbBrowser when HasUsbBrowser:
                    _t2xUsbAvailable = p[2] == T2C.Enable;
                    if (_t2xUsbAvailable == false)
                    {
                        _t2xUsbOpenFolder = -1;
                        _t2xUsbLayer = null;
                        lock (_t2xUsbSync) { _t2xUsbFolderNames.Clear(); _t2xUsbFileNames.Clear(); }
                    }
                    T2xUpdateUsbStatus();
                    return true;
            }
            if (T2xSystemKey(type) is { } k)
            {
                bool en = p[2] == T2C.Enable;
                if (Toggles.Find(t => t.Key == k) is { } tg) { tg.Enabled = en; RaiseChanged(k); return true; }
                if (Choices.Find(c => c.Key == k) is { } ch) { ch.Enabled = en; RaiseChanged(k); return true; }
            }
            Trace($"System status {Convert.ToHexString(p)}");
            return false;
        }

        switch (type)
        {
            case T2C.SysRepeatTap when p.Length >= 4:
                SetInfo("t2x:sys:tap:last", "Repeat-tap training: last tap", T2xSystem,
                    $"{(p[2] == 0x00 ? "Left" : p[2] == 0x01 ? "Right" : $"Key 0x{p[2]:X2}")}: {(p[3] == 0x00 ? "mode entered" : "mode left")}");
                return true;
            case T2C.SysQuickAccessEasy:
                if (T2C.ParseQuickAccessEasyResult(p) is { } qr) T2xOnQuickAccessEasyResult(qr);
                else Trace($"Unreadable Quick Access easy setting result {Convert.ToHexString(p)}");
                return true;
            case T2C.SysUsbBrowser:
                if (T2C.ParseUsbCommandResult(p) is { } ur)
                    Trace($"USB: {T2C.UsbCommandName(ur.Command)}{(ur.Index is { } ix ? $" #{ix}" : "")} {(ur.Accepted ? "accepted" : "declined")}");
                else Trace($"Unreadable USB browser result {Convert.ToHexString(p)}");
                return true;
            case T2C.SysAutoVolumeLimit:
                T2xApplyAutoVolumeLimit(p, Toggles.Find(t => t.Key == "t2x:sys:avl"), raise: true); return true;
            case T2C.SysSvaCommand when p.Length >= 3:
                if (Toggles.Find(t => t.Key == "t2x:sys:sva") is { } sva) { sva.Value = p[2] == T2C.On; RaiseChanged(sva.Key); }
                if (p.Length >= 4) Trace($"Sony Voice Assistant: detect type {p[3]}");
                return true;
            case T2C.SysWearingPosition:
                if (T2C.ParseWearingPosition(p) is { } wp) SetInfo("t2x:sys:wearpos:result", "Wearing position", T2xSystem, T2C.FormatWearingPosition(wp));
                else Trace($"Unreadable wearing-position result {Convert.ToHexString(p)}");
                return true;
            case T2C.SysLinkSpeaker:
                T2xApplyLinkSpeakerList(p); return true;
            case T2C.SysLinkHeadsets when T2C.ParseLinkHeadsets(p) is { } lh:
                _t2xLinkHeadsetsValue = lh.Value;
                if (Toggles.Find(t => t.Key == "t2x:sys:linkhs") is { } lt) { lt.Value = lh.On; RaiseChanged(lt.Key); }
                return true;
            case T2C.SysMicOnOff when _t2xUsesMicOnOff && T2C.ParseMicOnOff(p) is { } m:
                _t2xMicControl = m.MicControl; _t2xMicSound = m.MicOffSound;
                foreach (var t in Toggles.Where(t => t.Key is "t2x:sys:mic" or "t2x:sys:micsound"))
                { t.Value = t.Key == "t2x:sys:mic" ? m.MicControl : m.MicOffSound; RaiseChanged(t.Key); }
                return true;
            case T2C.SysLightingCustomColor when T2C.ParseCustomColor(p) is { } rgb:
                (_t2xRed, _t2xGreen, _t2xBlue) = rgb;
                foreach (var (k, v) in new[] { ("t2x:sys:rgb:r", rgb.R), ("t2x:sys:rgb:g", rgb.G), ("t2x:sys:rgb:b", rgb.B) })
                    if (Sliders.Find(s => s.Key == k) is { } sl) { sl.Value = v; RaiseChanged(k); }
                return true;
        }
        if (T2xSystemKey(type) is { } key && p.Length == 3)
        {
            if (Toggles.Find(t => t.Key == key) is { } tg) { tg.Value = p[2] == T2C.On; RaiseChanged(key); return true; }
            if (Choices.Find(c => c.Key == key) is { } ch) { ch.Value = p[2]; RaiseChanged(key); return true; }
        }
        Trace($"Unhandled system notification {Convert.ToHexString(p)}");
        return false;
    }

    private bool T2xOnSystemExt(byte[] p)
    {
        if (p.Length < 3 || p[1] != T2C.SysUsbBrowser) return false;
        if (p[0] == T2C.SysNtfyExt && p[2] is T2C.UsbInfoDirectory or T2C.UsbInfoFile)
        {
            if (T2C.ParseUsbItemList(p) is not { } list) { Trace($"Unreadable USB item list {Convert.ToHexString(p)}"); return true; }
            lock (_t2xUsbSync)
            {
                if (_t2xUsbCollector is { } c)
                {
                    if (c.Accept(list)) _t2xUsbChunkDone?.TrySetResult(true);
                }
                else Trace($"USB items received outside a listing ({list.Items.Count})");
            }
            return true;
        }
        if (p[2] is T2C.UsbInfoDirectoryStatus or T2C.UsbInfoCurrentDirectoryStatus)
        {
            if (T2C.ParseUsbLayerState(p) is { } st) T2xApplyUsbLayer(st);
            else Trace($"Unreadable USB state {Convert.ToHexString(p)}");
            return true;
        }
        return p[2] == T2C.UsbInfoSize;
    }
}
