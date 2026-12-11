using SCFlow.Protocol.Transport;
using static SCFlow.Protocol.Device.V1.V1ExtrasCodec;
using FT = SCFlow.Protocol.Generated.V1.Table1.FunctionType;

namespace SCFlow.Protocol.Device.V1;

public sealed partial class V1Headset
{
    private const string XCatStatus = "Status";
    private const string XCatSound = "Sound";
    private const string XCatNc = "Noise cancelling";
    private const string XCatTraining = "Training mode";
    private const string XCatVoice = "Voice guidance";
    private const string XCatAlerts = "Alerts";

    private bool _xCodecHooked;
    private bool _xHasPeripheral;
    private bool _xAlertsEnabled;
    private byte _xUpscalingType;
    private byte _xTrainingType;
    private TrainingNcAsm? _xTrainingNcAsm;
    private List<byte> _xVgLanguages = new();
    private int _xPeerRefreshBusy;

    private async Task InitExtrasAsync(CancellationToken ct)
    {
        await XGuard("status indicators", () => XInitIndicatorsAsync(ct));
        await XGuard("VPT / sound position", () => XInitVptAsync(ct));
        await XGuard("adaptive sound control", () => XInitSenseAsync(ct));
        await XGuard("NC optimizer", () => XInitOptimizerAsync(ct));
        await XGuard("alerts", () => XInitAlertsAsync(ct));
        await XGuard("training mode", () => XInitTrainingAsync(ct));
        await XGuard("paired devices", () => XInitPeripheralAsync(ct));
        await XGuard("voice guidance language", () => XInitVoiceLanguageAsync(ct));
    }

    private async Task XGuard(string what, Func<Task> action)
    {
        try { await action().ConfigureAwait(false); }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex) { Trace($"Skipping {what}: {ex.Message}"); }
    }

    private async Task XInitIndicatorsAsync(CancellationToken ct)
    {
        if (Has(FT.UpscalingIndicator) && await Q1([0x14, 0x00], 0x15, ct) is { } up)
            XApplyUpscaling(up);

        if (Has(FT.CodecIndicator))
        {
            if (!_xCodecHooked) { _xCodecHooked = true; Changed += XOnChanged; }
            SetInfo("v1x:codec", "Bluetooth codec", XCatStatus, CodecText(Codec));
        }

        if (Has(FT.LeftRightConnectionStatus) && await Q1([0x24, 0x01], 0x25, ct) is { } lr)
            XApplyLeftRight(lr);

        if (Has(FT.BleSetup) && await Q1([0x1C, 0x00], 0x1D, ct) is { } bt)
        {
            if (ParseBluetoothDeviceInfo(bt) is { Value.Length: > 0 } info)
                SetInfo("v1x:btaddr", "Headset Bluetooth address", XCatStatus, info.Value);
            else
                Trace($"Unexpected Bluetooth device info {Convert.ToHexString(bt)}");
        }
    }

    private void XOnChanged(string what)
    {
        if (what == nameof(Codec)) SetInfo("v1x:codec", "Bluetooth codec", XCatStatus, CodecText(Codec));
    }

    private void XApplyUpscaling(byte[] p)
    {
        if (ParseUpscalingIndicator(p) is not { } u) { Trace($"Unexpected upscaling indicator {Convert.ToHexString(p)}"); return; }
        if (u.Type > 0x02 || u.Status > 0x02) Trace($"Unknown upscaling indicator values type=0x{u.Type:X2} status=0x{u.Status:X2}");
        _xUpscalingType = u.Type;
        SetInfo("v1x:upscaling", "Upscaling", XCatStatus, UpscalingIndicatorText(u.Type, u.Status));
    }

    private void XApplyLeftRight(byte[] p)
    {
        if (ParseLeftRightConnection(p) is not { } lr) { Trace($"Unexpected L/R connection status {Convert.ToHexString(p)}"); return; }
        SetInfo("v1x:lr", "Earbud connection", XCatStatus, LeftRightConnectionText(lr.Left, lr.Right));
    }

    private async Task XInitVptAsync(CancellationToken ct)
    {
        if (Has(FT.Vpt) && await Q1(GetVptCapability(VptType), 0x41, ct) is { } cap && ParseVptCapability(cap) is { Count: > 0 } opts)
        {
            if (!opts.Exists(o => o.Value == 0x00)) opts.Insert(0, new Choice(0x00, "Off"));
            var c = new ChoiceSetting("v1x:vpt", "Surround effect (VPT)", XCatSound, opts,
                (v, t) => Session.SendAsync(DataType.DataMdr, SetVptParam(VptType, v), t));
            await XLoadVptAsync(c, VptType, ct);
            Choices.Add(c);
        }
        if (Has(FT.SoundPosition))
        {
            if (await Q1(GetVptCapability(SoundPositionType), 0x41, ct) is { Length: >= 3 } sp && sp[2] != 0x01)
                Trace($"Unknown sound position type 0x{sp[2]:X2}");
            var c = new ChoiceSetting("v1x:soundpos", "Sound position", XCatSound, SoundPositionChoices,
                (v, t) => Session.SendAsync(DataType.DataMdr, SetVptParam(SoundPositionType, v), t));
            await XLoadVptAsync(c, SoundPositionType, ct);
            Choices.Add(c);
        }
    }

    private async Task XLoadVptAsync(ChoiceSetting c, byte type, CancellationToken ct)
    {
        if (await Q1([0x46, type], 0x47, ct) is { } p && ParseVptParam(p) is { } v) c.Value = v.Preset;
        if (await Q1([0x42, type], 0x43, ct) is { } s && ParseVptStatus(s) is { } st) c.Enabled = st.Enabled;
    }

    private static string XVptKey(byte type) => type == VptType ? "v1x:vpt" : "v1x:soundpos";

    private async Task XInitSenseAsync(CancellationToken ct)
    {
        if (!Has(FT.AutoNcAsm)) return;
        if (await Q1([0x70, 0x01], 0x71, ct) is { Length: >= 3 } cap)
            Trace($"Adaptive Sound Control table type 0x{cap[2]:X2}");
        Actions.Add(new ActionSetting("v1x:sense", "Adaptive Sound Control", XCatNc, "Start",
            t => Session.SendAsync(DataType.DataMdr, SenseStart(), t))
        {
            Description = "Switches noise cancelling and ambient sound to match what you're doing.",
        });
    }

    private async Task XInitOptimizerAsync(CancellationToken ct)
    {
        if (!Has(FT.NcOptimizer)) return;
        OptimizerCapability? cap = null;
        if (await Q1([0x80, 0x01], 0x81, ct) is { } c) cap = ParseOptimizerCapability(c);

        string desc = "Tunes noise cancelling to you. Wear the headset and keep still.";
        if (cap is { OptimizationTime: > 0 }) desc += $" Takes about {cap.OptimizationTime} seconds.";
        Actions.Add(new ActionSetting("v1x:opt:start", "NC Optimizer", XCatNc, "Start optimizing",
            async t =>
            {
                await Session.SendAsync(DataType.DataMdr, OptimizerControl(true), t);
                SetInfo("v1x:opt:status", "NC Optimizer", XCatNc, "Starting...");
            })
        { Description = desc });
        Actions.Add(new ActionSetting("v1x:opt:cancel", "Cancel NC Optimizer", XCatNc, "Cancel",
            t => Session.SendAsync(DataType.DataMdr, OptimizerControl(false), t)) { Enabled = false });

        if (await Q1([0x82, 0x01], 0x83, ct) is { } s) XApplyOptimizerStatus(s);
        else SetInfo("v1x:opt:status", "NC Optimizer", XCatNc, OptimizerStatusText(0x00));
        if (await Q1([0x86, 0x01], 0x87, ct) is { } r) XApplyOptimizerResult(r);
    }

    private void XApplyOptimizerStatus(byte[] p)
    {
        if (ParseOptimizerStatus(p) is not { } s) { Trace($"Unexpected NC Optimizer status {Convert.ToHexString(p)}"); return; }
        string text = OptimizerStatusText(s.Status);
        if (!s.Enabled) text += " (unavailable right now)";
        SetInfo("v1x:opt:status", "NC Optimizer", XCatNc, text);
        bool running = OptimizerRunning(s.Status);
        if (Actions.Find(a => a.Key == "v1x:opt:start") is { } start) start.Enabled = s.Enabled && !running;
        if (Actions.Find(a => a.Key == "v1x:opt:cancel") is { } cancel) cancel.Enabled = running;
        RaiseChanged("v1x:opt");
        if (s.Status == 0x11)
            _ = Task.Run(async () =>
            {
                try { if (await Q1([0x86, 0x01], 0x87, CancellationToken.None) is { } r) XApplyOptimizerResult(r); }
                catch (Exception ex) { Trace($"NC Optimizer result: {ex.Message}"); }
            });
    }

    private void XApplyOptimizerResult(byte[] p)
    {
        if (ParseOptimizerResult(p) is not { } r) { Trace($"Unexpected NC Optimizer result {Convert.ToHexString(p)}"); return; }
        if (r.Personal is not (0x00 or 0x01) || r.Barometric is not (0x00 or >= 0x07 and <= 0x0A))
            Trace($"Unknown NC Optimizer result values {Convert.ToHexString(p)}");
        SetInfo("v1x:opt:result", "NC Optimizer result", XCatNc,
            OptimizerResultText(r.HasPersonal, r.Personal, r.HasBarometric, r.Barometric));
    }

    private async Task XInitAlertsAsync(CancellationToken ct)
    {
        if (Info is { ProtocolVersion: >= 0x4000 })
        {
            await Session.SendAsync(DataType.DataMdr, EnableFixedMessageAlerts(), ct);
            _xAlertsEnabled = true;
        }
        if (Has(FT.VibratorAlertNotification))
        {
            byte pattern = 0x01;
            if (await Q1([0x90, AlertVibrator], 0x91, ct) is { Length: >= 3 } cap) pattern = cap[2];
            if (pattern is 0x00 or 0xFF) { Trace($"Vibrator alert pattern 0x{pattern:X2}: not offered"); return; }
            Actions.Add(new ActionSetting("v1x:vibalert", "Vibration alert", XCatAlerts, "Vibrate",
                t => Session.SendAsync(DataType.DataMdr, VibratorAlert(), t))
            { Description = "Makes the headset vibrate once." });
        }
    }

    private void XHandleAlert(byte[] p)
    {
        if (ParseAlert(p) is not { } a) { Trace($"Unexpected alert {Convert.ToHexString(p)}"); return; }
        if (a.Message is 0x00 or > 0x08) Trace($"Unknown alert message type 0x{a.Message:X2}");
        if (a.ActionType > 0x01) Trace($"Unknown alert action type 0x{a.ActionType:X2}");
        bool ask = a.ActionType == AlertPositiveNegative;
        var (title, message) = AlertText(a.Message, ask);
        byte msgType = a.Message;
        RaisePrompt(new HeadsetPrompt(title, message, ask,
            (yes, ct) => Session.SendAsync(DataType.DataMdr, AlertReply(msgType, ask ? yes : true), ct)));
    }

    private async Task XInitTrainingAsync(CancellationToken ct)
    {
        if (!Has(FT.TrainingMode)) return;
        if (await Q1([0xB0, 0x01], 0xB1, ct) is { } cap && ParseTrainingCapability(cap) is { } type) _xTrainingType = type;
        if (_xTrainingType is not (TrainingType1 or TrainingType2))
        {
            Trace($"Unknown training mode type 0x{_xTrainingType:X2}");
            if (_xTrainingType is 0x00 or 0xFF) _xTrainingType = 0;
        }

        var toggle = new ToggleSetting("v1x:tm", "Training mode", XCatTraining,
            (on, t) => Session.SendAsync(DataType.DataMdr, SetTrainingMode(on), t));
        if (await Q1([0xB6, 0x01], 0xB7, ct) is { } pv && ParseTrainingParam(pv) is { } on) toggle.Value = on;
        if (await Q1([0xB2, 0x01], 0xB3, ct) is { } st && ParseTrainingStatus(st) is { } en) toggle.Enabled = en;
        Toggles.Add(toggle);

        if (_xTrainingType != 0)
        {
            bool ncLayout = _xTrainingType == TrainingType1;
            byte ex = ncLayout ? ExNcAsm : ExAsm;
            if (await Q1(GetTrainingEx(ex), 0xBB, ct) is { } nc && ParseTrainingEx(nc) is { NcAsm: { } s } && nc[2] == ex)
            {
                _xTrainingNcAsm = s;
                bool voice = _nc?.HasVoice ?? true;
                var c = new ChoiceSetting("v1x:tm:ncasm", "Noise cancelling / ambient sound during training", XCatTraining,
                    TrainingNcAsmChoices(ncLayout, voice), async (v, t) =>
                    {
                        var cur = _xTrainingNcAsm ?? s;
                        int lvl = NcAsm?.AmbientLevel ?? 0;
                        byte defLevel = (byte)Math.Clamp(lvl > 0 ? lvl : 10, 1, 255);
                        var msg = SetTrainingNcAsm(ncLayout, cur, v, defLevel);
                        await Session.SendAsync(DataType.DataMdr, msg, t);
                        _xTrainingNcAsm = ncLayout
                            ? new TrainingNcAsm(msg[3], msg[4], msg[5], msg[6], msg[7], msg[8])
                            : new TrainingNcAsm(msg[3], 0, 0, msg[4], msg[5], msg[6]);
                    })
                { Value = TrainingNcAsmValue(s) };
                Choices.Add(c);
            }
        }

        if (await Q1(GetTrainingEx(ExEq), 0xBB, ct) is { } eq && ParseTrainingEx(eq) is { EqPreset: { } preset } && eq[2] == ExEq)
        {
            var opts = EqCapability?.Presets is { Count: > 0 } presets
                ? presets.Where(x => x.Id != 0xFF).Select(x => new Choice(x.Id, x.Name)).ToList()
                : new byte[] { 0x00, 0x10, 0x11, 0x12, 0x13, 0x14, 0x15, 0x16, 0x17 }.Select(id => new Choice(id, Labels.EqPresetName(id))).ToList();
            if (!opts.Exists(o => o.Value == preset)) opts.Add(new Choice(preset, Labels.EqPresetName(preset)));
            Choices.Add(new ChoiceSetting("v1x:tm:eq", "Equalizer during training", XCatTraining, opts,
                (v, t) => Session.SendAsync(DataType.DataMdr, SetTrainingEq(v), t)) { Value = preset });
        }

        Actions.Add(new ActionSetting("v1x:tm:reset", "Reset training mode settings", XCatTraining, "Reset",
            t => Session.SendAsync(DataType.DataMdr, TrainingReset(), t))
        { ConfirmText = "Reset the training mode sound settings to their defaults?" });
    }

    private void XHandleTrainingEx(byte[] p)
    {
        if (ParseTrainingEx(p) is not { } e) { Trace($"Unexpected training mode param {Convert.ToHexString(p)}"); return; }
        switch (e.ExType)
        {
            case ExNcAsm or ExAsm when e.NcAsm is { } s:
                _xTrainingNcAsm = s;
                if (Choices.Find(c => c.Key == "v1x:tm:ncasm") is { } nc) { nc.Value = TrainingNcAsmValue(s); RaiseChanged(nc.Key); }
                break;
            case ExEq when e.EqPreset is { } preset:
                if (Choices.Find(c => c.Key == "v1x:tm:eq") is { } eq) { eq.Value = preset; RaiseChanged(eq.Key); }
                break;
            case ExNcAsmActual or ExAsmActual or ExEqActual or ExReset:
                break;
            default:
                Trace($"Unknown training mode param {Convert.ToHexString(p)}");
                break;
        }
    }

    private async Task XInitPeripheralAsync(CancellationToken ct)
    {
        if (!Has(FT.PairingDeviceManagementClassicBt)) return;
        if (await Q2([0x30, 0x01], 0x31, ct) is { } cap && ParsePeripheralCapability(cap) is { } c)
        {
            MaxPairedDevices = c.MaxPaired;
            MaxConnectedDevices = c.MaxConnected;
        }
        _xHasPeripheral = true;
        CanManageDevices = true;
        await RefreshPairedDevicesAsync(ct);
    }

    public override async Task RefreshPairedDevicesAsync(CancellationToken ct = default)
    {
        if (!_xHasPeripheral) return;
        if (await Q2(GetPairedDevices(), 0x37, ct) is { } p) XApplyDeviceList(p);
    }

    public override Task ManagePeerAsync(PeerDevice device, PeerAction action, CancellationToken ct = default)
    {
        if (!_xHasPeripheral) return base.ManagePeerAsync(device, action, ct);
        return Session.SendAsync(DataType.DataMdrNo2, ManagePeer(device.Address, action), ct);
    }

    private void XApplyDeviceList(byte[] p)
    {
        if (ParsePeripheralDeviceList(p) is not { } list) { Trace($"Unexpected paired device list {Convert.ToHexString(p)}"); return; }
        PairedDevices.Clear();
        PairedDevices.AddRange(list);
        RaiseChanged(nameof(PairedDevices));
    }

    private void XHandlePeripheralResult(byte[] p)
    {
        if (ParsePeripheralResult(p) is not { } r) { Trace($"Unexpected peripheral result {Convert.ToHexString(p)}"); return; }
        Trace($"Paired device {r.Address}: {PeripheralResultText(r.Result)}");
        if (!PeripheralResultIsSuccess(r.Result)) return;
        if (Interlocked.Exchange(ref _xPeerRefreshBusy, 1) == 1) return;
        _ = Task.Run(async () =>
        {
            try { await RefreshPairedDevicesAsync(CancellationToken.None); }
            catch (Exception ex) { Trace($"Paired device refresh: {ex.Message}"); }
            finally { Volatile.Write(ref _xPeerRefreshBusy, 0); }
        });
    }

    private async Task XInitVoiceLanguageAsync(CancellationToken ct)
    {
        if (!Has(FT.VoiceGuidance)) return;
        if (await Q2([0x40, 0x01], 0x41, ct) is not { } cap) return;
        if (ParseVoiceGuidanceLanguages(cap) is not { } langs) return;
        _xVgLanguages = langs;
        var p = await Q2([0x46, 0x01, 0x02], 0x47, ct);
        if (p is null || ParseVoiceGuidanceLanguage(p) is not { } lang)
        {
            if (p is not null) Trace($"Unexpected voice guidance language {Convert.ToHexString(p)}");
            return;
        }
        string text = LanguageName(lang);
        if (_xVgLanguages.Count > 1) text += $" ({_xVgLanguages.Count} languages available)";
        SetInfo("v1x:vglang", "Voice guidance language", XCatVoice, text);
    }

    private bool HandleExtrasMessage(MdrMessage msg)
    {
        var p = msg.Payload;
        if (p.Length < 2) return false;
        if (msg.Type is DataType.DataMdrNo2 or DataType.ShotMdrNo2)
        {
            switch (p[0])
            {
                case 0x31: return true;
                case 0x37: return true;
                case 0x39: XApplyDeviceList(p); return true;
                case 0x3D: XHandlePeripheralResult(p); return true;
                default: return false;
            }
        }
        if (msg.Type is not (DataType.DataMdr or DataType.ShotMdr)) return false;
        switch (p[0])
        {
            case 0x15: return true;
            case 0x17: XApplyUpscaling(p); return true;
            case 0x1D: return true;
            case 0x25: return true;
            case 0x27: XApplyLeftRight(p); return true;
            case 0x41 or 0x43 or 0x47: return true;
            case 0x45:
                if (ParseVptStatus(p) is { } vs && Choices.Find(c => c.Key == XVptKey(vs.Type)) is { } vc)
                { vc.Enabled = vs.Enabled; RaiseChanged(vc.Key); }
                else Trace($"Unhandled VPT status {Convert.ToHexString(p)}");
                return true;
            case 0x49:
                if (ParseVptParam(p) is { } vp && Choices.Find(c => c.Key == XVptKey(vp.Type)) is { } pc)
                { pc.Value = vp.Preset; RaiseChanged(pc.Key); }
                else Trace($"Unhandled VPT param {Convert.ToHexString(p)}");
                return true;
            case 0x71: return true;
            case 0x81 or 0x83 or 0x87: return true;
            case 0x85: XApplyOptimizerStatus(p); return true;
            case 0x89: XApplyOptimizerResult(p); return true;
            case 0x91: return true;
            case 0x99:
                if (!_xAlertsEnabled) Trace("Alert received before alerts were enabled");
                XHandleAlert(p); return true;
            case 0xB1 or 0xB3 or 0xB7 or 0xBB: return true;
            case 0xB5:
                if (ParseTrainingStatus(p) is { } ten && Toggles.Find(t => t.Key == "v1x:tm") is { } tt)
                { tt.Enabled = ten; RaiseChanged(tt.Key); }
                else Trace($"Unhandled training mode status {Convert.ToHexString(p)}");
                return true;
            case 0xB9:
                if (ParseTrainingParam(p) is { } ton && Toggles.Find(t => t.Key == "v1x:tm") is { } tp)
                { tp.Value = ton; RaiseChanged(tp.Key); }
                else Trace($"Unhandled training mode param {Convert.ToHexString(p)}");
                return true;
            case 0xBD: XHandleTrainingEx(p); return true;
            default: return false;
        }
    }
}
