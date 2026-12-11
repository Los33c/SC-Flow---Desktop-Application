using SCFlow.Protocol.Transport;
using static SCFlow.Protocol.Device.V2.V2PlatformCodec;
using FT1 = SCFlow.Protocol.Generated.V2.FunctionTypeTable1;

namespace SCFlow.Protocol.Device.V2;

public sealed partial class V2Headset
{
    private const string _platCatConnection = "Connection", _platCatSound = "Sound", _platCatLeAudio = "LE Audio", _platCatControls = "Controls",
        _platCatFit = "Fit", _platCatPower = "Power", _platCatSystem = "System", _platCatCall = "Calls";

    private byte[] _platQuickAccess = [];
    private bool _platCallOn;
    private byte _platCallA, _platCallB;
    private bool _platLeAudioPromptShown;

    private readonly object _platFitLock = new();
    private FitCapability? _platFitCap;
    private volatile bool _platFitModeIn;
    private bool _platFitActive, _platFitMeasuring, _platFitWaitingUser, _platFitCompare;
    private byte[] _platFitSizes = [];
    private int _platFitIndex;
    private byte _platFitSeries;

    private async Task InitPlatformAsync(CancellationToken ct)
    {
        await Guard("common status", () => PlatInitCommonAsync(ct));
        await Guard("alerts", () => PlatInitAlertsAsync(ct));
        await Guard("LE Audio", () => PlatInitLeaAsync(ct));
        await Guard("system extras", () => PlatInitSystemAsync(ct));
        await Guard("power extras", () => PlatInitPowerAsync(ct));
    }

    private async Task PlatInitCommonAsync(CancellationToken ct)
    {
        if (Has1(FT1.ConnectionStatus) && await Q1([CommonGetStatus, ComConnectionStatus], CommonRetStatus, ct) is { } cs)
            PlatApplyCommonStatus(cs);
        if (Has1(FT1.CodecIndicator) && await Q1([CommonGetStatus, ComAudioCodec], CommonRetStatus, ct) is { } codec)
            PlatApplyCommonStatus(codec);
        if (Has1(FT1.UpscalingIndicator) && await Q1([CommonGetStatus, ComUpscaling], CommonRetStatus, ct) is { } up)
            PlatApplyCommonStatus(up);
        if (Has1(FT1.DeviceSpecialMode) && await Q1([CommonGetStatus, ComSpecialMode], CommonRetStatus, ct) is { } sm)
            PlatApplyCommonStatus(sm);
        if (Has1(FT1.DisplayFwVersion) && await Q1([CommonGetCap, ComDisplayFw], CommonRetCap, ct) is { } fw &&
            ParseLengthPrefixedString(fw) is { Length: > 0 } fwText)
            SetInfo("plat:fw", "Firmware version", _platCatSystem, fwText);
        if (Has1(FT1.PhoneAndConnectedDeviceInfomationForClassic) &&
            await Q1([CommonGetCap, ComPhoneAndDevice], CommonRetCap, ct) is { Length: >= 36 } addr)
        {
            if (ReadAddress(addr, 19) is { } dev) SetInfo("plat:addr", "Headset Bluetooth address", _platCatConnection, dev);
        }
        if (Has1(FT1.ConnectionEstablishedTime))
        {
            var now = DateTimeOffset.Now;
            await Session.SendAsync(DataType.DataMdr, ConnectionEstablishedTime(now), ct);
            SetInfo("plat:since", "Connected since", _platCatConnection, now.ToString("g"));
        }
    }

    private async Task PlatInitAlertsAsync(CancellationToken ct)
    {
        if (Has1(FT1.FixedMessage) || Has1(FT1.FixedMessageWithLrSelection))
        {
            await Session.SendAsync(DataType.DataMdr, AlertEnable(AlFixedMessage), ct);
            await Session.SendAsync(DataType.DataMdr, AlertEnable(AlAppForeground), ct);
        }
        if (Has1(FT1.VoiceAssistantAlertNotification) &&
            await Q1([AlertGetStatus, AlVoiceAssistant], AlertRetStatus, ct) is { Length: >= 3 } va)
        {
            var names = new List<string>();
            for (int i = 0; i < va[2] && 3 + i < va.Length; i++) names.Add(VoiceAssistantTypeName(va[3 + i]));
            if (names.Count > 0) SetInfo("plat:va", "Voice assistants you can set up", _platCatControls, string.Join(", ", names));
        }
        if (Has1(FT1.LeAudioAlertNotification) &&
            await Q1([AlertGetStatus, AlLeAudio], AlertRetStatus, ct) is { Length: >= 3 } le)
            PlatOnLeAudioAlert(le[2]);
        if (Has1(FT1.VibratorAlertNotification))
        {
            Actions.Add(new ActionSetting("plat:vibrate", "Vibration alert", _platCatControls, "Vibrate",
                c => Session.SendAsync(DataType.DataMdr, VibratorAlert(), c))
            {
                Description = "Makes the headset vibrate once.",
            });
        }
    }

    private async Task PlatInitLeaAsync(CancellationToken ct)
    {
        if (Has1(FT1.TwsSupportsA2dpLeaUniLeaBroadWithCtkd)) await PlatInitLeaStreamAsync(LeaTws, ct);
        else if (Has1(FT1.HbsSupportsA2dpLeaUniLeaBroadWithCtkd)) await PlatInitLeaStreamAsync(LeaHbs, ct);

        if (Has1(FT1.ClassicOnlyLeClassicSetting))
        {
            var choice = new ChoiceSetting("plat:lea:12", "Bluetooth connection standby mode", _platCatLeAudio,
                [new(0x00, "LE Audio + Classic Bluetooth"), new(0x01, "Classic Bluetooth only")],
                (v, c) => Session.SendAsync(DataType.DataMdr, LeaSetClassicOnlySetting(v == 0x00), c));
            if (await Q1([LeaGetParam, LeaClassicOnlySetting], LeaRetParam, ct) is { Length: >= 3 } p) choice.Value = p[2];
            if (await Q1([LeaGetStatus, LeaClassicOnlySetting], LeaRetStatus, ct) is { Length: >= 3 } s) choice.Enabled = s[2] == 0x00;
            Choices.Add(choice);
        }

        foreach (var (fn, inquired, _) in LeaCantBeUsedMap)
        {
            if (!_fn1.Contains(fn)) continue;
            if (await Q1([LeaGetStatus, inquired], LeaRetStatus, ct) is { } st) PlatApplyLeaStatus(st);
        }
    }

    private async Task PlatInitLeaStreamAsync(byte type, CancellationToken ct)
    {
        if (await Q1([LeaGetStatus, type], LeaRetStatus, ct) is { } st) PlatApplyLeaStatus(st);
        if (await Q1([LeaGetParam, type], LeaRetParam, ct) is { Length: >= 3 } p)
            SetInfo("plat:lea:history", "LE Audio pairing history", _platCatLeAudio, LeaPairedHistoryName(p[2]));
    }

    private async Task PlatInitSystemAsync(CancellationToken ct)
    {
        if (Has1(FT1.WearingStatusDetector)) await PlatInitFitAsync(ct);

        if (Has1(FT1.CallSettings)) await PlatInitCallSettingsAsync(ct);

        if (Has1(FT1.ResetSettings))
        {
            Actions.Add(new ActionSetting("plat:reset", "Reset headset settings", _platCatSystem, "Reset settings",
                c => Session.SendAsync(DataType.DataMdr, ResetSettingsOnly(), c))
            {
                Description = "Resets sound, noise and control settings to defaults. Pairings are kept.",
                ConfirmText = "Reset all headset settings (sound, noise cancelling, touch/button assignments and other options) " +
                              "to their defaults?\n\nThe headset stays paired with your devices; it may restart or reconnect. " +
                              "This can't be undone.",
            });
        }

        if (Has1(FT1.QuickAccess)) await PlatInitQuickAccessAsync(ct);

        if (Has1(FT1.HeadGestureOnOffTraining))
        {
            Actions.Add(new ActionSetting("plat:hgt", "Practice head gestures", _platCatControls, "Start practice",
                PlatStartHeadGestureTrainingAsync)
            {
                Description = "Nod or shake your head to see the gesture it detects.",
            });
        }
    }

    private async Task PlatInitFitAsync(CancellationToken ct)
    {
        if (await Q1([0xF0, SysWearingDetector], 0xF1, ct) is { } cap) _platFitCap = ParseFitCapability(cap);
        if (await Q1(FitRequestResult(), 0xFB, ct) is { } fit && ParseFitResult(fit) is { } fitText)
            SetInfo("plat:fit", "Last earbud fit test", _platCatFit, fitText);

        Actions.Add(new ActionSetting("plat:fit:start", "Earbud fit test", _platCatFit, "Start fit test",
            c => PlatStartFitAsync(compare: false, c))
        {
            Description = "Plays a short test sound to check each earbud seals well. Wear both and keep still.",
            ConfirmText = "Put both earbuds in your ears and stay in a quiet place.\n\nA test sound will play through the earbuds " +
                          "for a few seconds. Start the fit test now?",
        });
        if (PlatFitCompareSizes() is { Length: >= 2 } sizes)
        {
            Actions.Add(new ActionSetting("plat:fit:compare", "Compare tip sizes", _platCatFit, "Compare sizes",
                c => PlatStartFitAsync(compare: true, c))
            {
                Description = $"Measures the fit with each tip size you have ({string.Join(", ", sizes.Select(EarpieceSizeName))}), " +
                              "then suggests the best size for each ear.",
                ConfirmText = $"You will need the {string.Join(", ", sizes.Select(EarpieceSizeName))} tips. Before each step you are asked " +
                              "to fit one size on both earbuds and put them in your ears; a test sound then plays for a few seconds.\n\nStart?",
            });
        }
        Actions.Add(new ActionSetting("plat:fit:stop", "Stop fit test", _platCatFit, "Stop", PlatStopFitAsync)
        {
            Description = "Stops the fit test.",
        });

        if (await Q1([0xF2, SysWearingDetector], 0xF3, ct) is { } st && ParseFitModeStatus(st) is { } mode)
        {
            _platFitModeIn = mode.ModeIn;
            PlatSetFitEnabled(mode.Enabled);
        }
    }

    private byte PlatFitSeries()
    {
        if (Choices.Find(c => c.Key == "sys:7") is { } sel) return sel.Value;
        return _platFitCap is { Earpieces.Count: > 0 } cap ? cap.Earpieces[0].Series : (byte)0x00;
    }

    private byte[]? PlatFitCompareSizes()
    {
        if (_platFitCap is not { } cap) return null;
        byte series = PlatFitSeries();
        var e = cap.Earpieces.FirstOrDefault(x => x.Series == series) ?? (cap.Earpieces.Count > 0 ? cap.Earpieces[0] : null);
        return e?.Sizes.Where(s => s != EarpieceNotDetermined).ToArray();
    }

    private void PlatSetFitEnabled(bool enabled)
    {
        foreach (var a in Actions.Where(a => a.Key is "plat:fit:start" or "plat:fit:compare"))
        {
            if (a.Enabled == enabled) continue;
            a.Enabled = enabled;
            RaiseChanged(a.Key);
        }
    }

    private void PlatFitProgress(string text) => SetInfo("plat:fit:progress", "Earbud fit test", _platCatFit, text);

    private int PlatFitSelectedCount => _platFitCompare ? _platFitSizes.Length : 1;
    private byte PlatFitCurrentSize => _platFitCompare && _platFitIndex < _platFitSizes.Length ? _platFitSizes[_platFitIndex] : EarpieceNotDetermined;

    private async Task PlatStartFitAsync(bool compare, CancellationToken ct)
    {
        byte[] sizes = compare ? PlatFitCompareSizes() ?? [] : [];
        if (compare && sizes.Length < 2) { PlatFitProgress("This headset has no tip sizes to compare"); return; }
        lock (_platFitLock)
        {
            _platFitActive = true; _platFitMeasuring = false; _platFitWaitingUser = false;
            _platFitCompare = compare; _platFitSizes = sizes; _platFitIndex = 0;
            _platFitSeries = PlatFitSeries();
        }
        PlatFitProgress("Preparing — keep the earbuds in your ears");
        var reply = await Q1(FitDetectionMode(true, PlatFitSelectedCount), 0xF5, ct);
        if (reply == null && await Q1([0xF2, SysWearingDetector], 0xF3, ct) is { } st) reply = st;
        var mode = reply is null ? null : ParseFitModeStatus(reply);
        if (mode is { ModeIn: true }) { _platFitModeIn = true; PlatFitOnModeIn(); return; }
        if (mode is null || !mode.Enabled)
        {
            lock (_platFitLock) _platFitActive = false;
            PlatFitProgress(mode is null ? "The headset did not enter fit-test mode" : "The fit test is not available right now");
        }
    }

    private void PlatFitOnModeIn()
    {
        bool compare;
        lock (_platFitLock)
        {
            if (!_platFitActive || _platFitMeasuring || _platFitWaitingUser) return;
            compare = _platFitCompare;
            if (compare) _platFitWaitingUser = true; else _platFitMeasuring = true;
        }
        if (compare) PlatFitAskForTip();
        else PlatFitSendOperation(FitOpStart);
    }

    private void PlatFitAskForTip()
    {
        int index = _platFitIndex;
        string size = TipName(_platFitSeries, PlatFitCurrentSize);
        PlatFitProgress($"Waiting for you to fit the {size} tips ({index + 1} of {_platFitSizes.Length})");
        RaisePrompt(new HeadsetPrompt("Compare tip sizes",
            $"Step {index + 1} of {_platFitSizes.Length}: fit the {size} tips on both earbuds and put them in your ears.\n\n" +
            "A test sound plays while the fit is measured. Measure now? (No stops the comparison.)",
            true, (yes, c) =>
            {
                lock (_platFitLock)
                {
                    if (!_platFitActive || _platFitIndex != index) return Task.CompletedTask;
                    _platFitWaitingUser = false;
                    _platFitMeasuring = yes;
                }
                if (!yes) return PlatFitFinishAsync("Comparison stopped", cancelMeasurement: false, c);
                PlatFitSendOperation(FitOpStart);
                return Task.CompletedTask;
            }));
    }

    private void PlatFitSendOperation(byte op)
    {
        PlatFitProgress(op == FitOpCancel ? "Cancelling" : "Starting the measurement — a test sound plays");
        PlatFire(FitOperation(op, _platFitIndex, _platFitSeries, PlatFitCurrentSize));
    }

    private async Task PlatStopFitAsync(CancellationToken ct)
    {
        bool active, modeIn;
        lock (_platFitLock) { active = _platFitActive; modeIn = _platFitModeIn; }
        if (!active && !modeIn) { PlatFitProgress("No fit test is running"); return; }
        await PlatFitFinishAsync("Stopped", cancelMeasurement: true, ct);
    }

    private async Task PlatFitFinishAsync(string progress, bool cancelMeasurement, CancellationToken ct)
    {
        bool measuring; int count;
        lock (_platFitLock)
        {
            measuring = _platFitMeasuring;
            count = PlatFitSelectedCount;
            _platFitActive = false; _platFitMeasuring = false; _platFitWaitingUser = false;
        }
        try
        {
            if (cancelMeasurement && measuring)
                await Session.SendAsync(DataType.DataMdr, FitOperation(FitOpCancel, _platFitIndex, _platFitSeries, PlatFitCurrentSize), ct);
            await Session.SendAsync(DataType.DataMdr, FitDetectionMode(false, count), ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException) { Trace($"Could not leave fit-test mode: {ex.Message}"); }
        PlatFitProgress(progress);
    }

    private void PlatFitFinish(string progress, bool cancelMeasurement) =>
        _ = PlatFitFinishAsync(progress, cancelMeasurement, CancellationToken.None);

    private void PlatOnFitProgress(byte[] p)
    {
        if (ParseFitProgressRecord(p) is not { } f) return;
        if (ParseFitProgress(p) is { } text) PlatFitProgress(text);
        bool active, waiting;
        lock (_platFitLock) { active = _platFitActive; waiting = _platFitWaitingUser; }
        if (!active || waiting || p[0] != 0xF9) return;

        if (f.Status == FitStatusStarted) { lock (_platFitLock) _platFitMeasuring = true; return; }
        if (f.Status == FitStatusFailed)
        {
            PlatFitFinish("Measurement failed", cancelMeasurement: false);
            RaisePrompt(new HeadsetPrompt("Earbud fit test",
                "The fit could not be measured. Make sure both earbuds are in your ears, stay still in a quiet place, and try again.", false, null));
            return;
        }
        switch (f.Error)
        {
            case FitErrLeftFitting or FitErrRightFitting or FitErrBothFitting:
                lock (_platFitLock) { _platFitWaitingUser = true; _platFitMeasuring = false; }
                RaisePrompt(new HeadsetPrompt("Earbud fit test",
                    FitErrorText(f.Error) + "\n\nInsert the earbuds firmly and choose Yes to measure anyway, or No to stop.", true,
                    (yes, c) =>
                    {
                        lock (_platFitLock)
                        {
                            if (!_platFitActive) return Task.CompletedTask;
                            _platFitWaitingUser = false; _platFitMeasuring = yes;
                        }
                        if (!yes) return PlatFitFinishAsync("Stopped", cancelMeasurement: false, c);
                        PlatFitSendOperation(FitOpStartForceful);
                        return Task.CompletedTask;
                    }));
                break;
            case FitErrLeftConnection or FitErrRightConnection or FitErrUnavailable:
                PlatFitFinish(FitErrorText(f.Error).TrimEnd('.'), cancelMeasurement: false);
                RaisePrompt(new HeadsetPrompt("Earbud fit test", FitErrorText(f.Error), false, null));
                break;
        }
    }

    private void PlatOnFitResult(byte[] p)
    {
        if (ParseFitResultRecord(p) is not { } r) return;
        string text = ParseFitResult(p) ?? "";
        SetInfo("plat:fit", "Last earbud fit test", _platCatFit, text);
        if (p[0] != 0xFD) return;
        bool next;
        lock (_platFitLock)
        {
            if (!_platFitActive || !_platFitMeasuring) return;
            _platFitMeasuring = false;
            next = _platFitCompare && _platFitIndex + 1 < _platFitSizes.Length;
            if (next) { _platFitIndex++; _platFitWaitingUser = true; }
        }
        if (next) { PlatFitAskForTip(); return; }
        PlatFitFinish("Completed — " + text, cancelMeasurement: false);
        RaisePrompt(new HeadsetPrompt("Earbud fit test", FitResultMessage(r), false, null));
    }

    private void PlatOnFitStatus(byte[] p)
    {
        if (ParseFitModeStatus(p) is not { } m) return;
        PlatSetFitEnabled(m.Enabled);
        bool wasIn = _platFitModeIn, active;
        _platFitModeIn = m.ModeIn;
        lock (_platFitLock) active = _platFitActive;
        Trace($"Fit test mode {(m.ModeIn ? "in" : "out")}, {m.Selected} tip size(s) selected, result code {m.ResultCode}");
        if (!active) return;
        if (m.ModeIn) PlatFitOnModeIn();
        else if (wasIn || m.ResultCode != 0x00)
        {
            lock (_platFitLock) { _platFitActive = false; _platFitMeasuring = false; _platFitWaitingUser = false; }
            PlatFitProgress(m.ResultCode == 0x01 ? "Stopped by the headset (error)" : "Stopped by the headset");
        }
    }

    private void PlatFire(byte[] payload) => _ = Task.Run(async () =>
    {
        try { await Session.SendAsync(DataType.DataMdr, payload); }
        catch (Exception ex) { Trace($"Could not send {Convert.ToHexString(payload)}: {ex.Message}"); }
    });

    private async Task PlatInitCallSettingsAsync(CancellationToken ct)
    {
        if (await Q1([0xF6, SysCallSettings], 0xF7, ct) is not { } p || ParseCallSettingsParam(p) is not { } cur) return;
        _platCallOn = cur.On; _platCallA = cur.ValueA; _platCallB = cur.ValueB;
        Toggles.Add(new ToggleSetting("plat:call", "Call settings", _platCatCall, (on, c) =>
        {
            _platCallOn = on;
            return Session.SendAsync(DataType.DataMdr, SetCallSettings(on, _platCallA, _platCallB), c);
        }) { Value = _platCallOn });

        if (await Q1([0xF0, SysCallSettings], 0xF1, ct) is { } cap && ParseCallSettingsCapability(cap) is { } steps)
        {
            Sliders.Add(PlatCallSlider("plat:call:a", "Call settings level 1", steps.StepsA, _platCallA,
                v => SetCallSettings(_platCallOn, _platCallA = (byte)v, _platCallB)));
            Sliders.Add(PlatCallSlider("plat:call:b", "Call settings level 2", steps.StepsB, _platCallB,
                v => SetCallSettings(_platCallOn, _platCallA, _platCallB = (byte)v)));
        }

        Toggles.Add(new ToggleSetting("plat:call:mode", "Call settings adjustment mode", _platCatCall,
            (on, c) => Session.SendAsync(DataType.DataMdr, CallSettingsMode(start: on), c)));
        Actions.Add(new ActionSetting("plat:call:test", "Call settings test sound", _platCatCall, "Play test sound",
            c => Session.SendAsync(DataType.DataMdr, CallSettingsTestSound(), c))
        {
            Description = "Plays a test sound with the current call settings. Not available during calls.",
        });

        if (await Q1([0xF2, SysCallSettings], 0xF3, ct) is { } s) PlatApplyCallStatus(s, raise: false);
    }

    private SliderSetting PlatCallSlider(string key, string title, int steps, byte current, Func<int, byte[]> build)
    {
        int min = current >= steps ? 1 : 0, max = min + steps - 1;
        return new SliderSetting(key, title, _platCatCall, min, Math.Max(max, current),
            (v, c) => Session.SendAsync(DataType.DataMdr, build(v), c))
        {
            Value = current,
            Format = v => $"{v - min + 1} of {steps}",
        };
    }

    private void PlatApplyCallStatus(byte[] p, bool raise)
    {
        if (ParseCallSettingsStatus(p) is not { } s) return;
        foreach (var t in Toggles.Where(t => t.Key is "plat:call" or "plat:call:mode"))
        {
            t.Enabled = s.Enabled;
            if (t.Key == "plat:call:mode") t.Value = s.InSettingMode;
            if (raise) RaiseChanged(t.Key);
        }
        foreach (var sl in Sliders.Where(x => x.Key.StartsWith("plat:call:", StringComparison.Ordinal)))
        {
            sl.Enabled = s.Enabled;
            if (raise) RaiseChanged(sl.Key);
        }
        if (Actions.Find(a => a.Key == "plat:call:test") is { } test)
        {
            test.Enabled = s.Enabled && s.TestSoundAvailable;
            if (raise) RaiseChanged(test.Key);
        }
        if (ParseCallStatus(p) is { } text) SetInfo("plat:call:status", "Call settings status", _platCatCall, text);
    }

    private async Task PlatInitQuickAccessAsync(CancellationToken ct)
    {
        if (await Q1([0xF0, SysQuickAccess], 0xF1, ct) is not { } cap || ParseQuickAccessCapability(cap) is not { } qa) return;
        _platQuickAccess = qa.Gestures.Select(g => g.Default).ToArray();
        if (await Q1([0xF6, SysQuickAccess], 0xF7, ct) is { } p && ParseQuickAccessParam(p) is { } cur && cur.Length == _platQuickAccess.Length)
            _platQuickAccess = cur;
        bool enabled = !(await Q1([0xF2, SysQuickAccess], 0xF3, ct) is { Length: >= 3 } st && st[2] != 0x00);

        for (int i = 0; i < qa.Gestures.Count; i++)
        {
            int index = i;
            var g = qa.Gestures[i];
            var opts = g.Functions.Distinct().Select(f => new Choice(f, QuickAccessFunctionName(f))).ToList();
            if (!opts.Any(o => o.Value == _platQuickAccess[i])) opts.Add(new Choice(_platQuickAccess[i], QuickAccessFunctionName(_platQuickAccess[i])));
            Choices.Add(new ChoiceSetting($"plat:qa:{i}", $"Quick Access: {QuickAccessGestureName(qa.Key, qa.KeyType, g.Action)}", _platCatControls, opts, (v, c) =>
            {
                var next = (byte[])_platQuickAccess.Clone();
                next[index] = v;
                _platQuickAccess = next;
                return Session.SendAsync(DataType.DataMdr, SetQuickAccess(next), c);
            }) { Value = _platQuickAccess[i], Enabled = enabled });
        }
    }

    private async Task PlatStartHeadGestureTrainingAsync(CancellationToken ct)
    {
        await Session.SendAsync(DataType.DataMdr, HeadGestureTraining(start: true), ct);
        SetInfo("plat:hgt:last", "Detected head gesture", _platCatControls, "Waiting — nod or shake your head");
        RaisePrompt(new HeadsetPrompt("Head gesture practice",
            "Nod or shake your head. Each gesture the headset detects appears under 'Detected head gesture'.\n\nPress OK to end the practice.",
            false, (_, c) => Session.SendAsync(DataType.DataMdr, HeadGestureTraining(start: false), c)));
    }

    private async Task PlatInitPowerAsync(CancellationToken ct)
    {
        if (Has1(FT1.BatterySafeMode))
        {
            if (await Q1([0x20, 0x0B], 0x21, ct) is { Length: >= 4 } cap)
            {
                int n1 = cap[3];
                var names = new List<string>();
                for (int i = 0; i < n1 && 4 + i < cap.Length; i++)
                    names.Add(Enum.GetName((FT1)cap[4 + i]) is { } nm ? Humanize(PlatSnake(nm)) : $"0x{cap[4 + i]:X2}");
                if (4 + n1 < cap.Length)
                    for (int i = 0; i < cap[4 + n1] && 5 + n1 + i < cap.Length; i++)
                        names.Add(Enum.GetName((Generated.V2.FunctionTypeTable2)cap[5 + n1 + i]) is { } nm2 ? Humanize(PlatSnake(nm2)) : $"0x{cap[5 + n1 + i]:X2}");
                string text = $"Turns on at {Math.Min((int)cap[2], 100)}% battery";
                if (names.Count > 0) text += $"; limits: {string.Join(", ", names)}";
                SetInfo("plat:bsm:cap", "Battery safe mode", _platCatPower, text);
            }
            if (await Q1([0x26, 0x0B], 0x27, ct) is { Length: >= 4 } p) PlatApplyBatterySafeEffect(p[3]);
        }
        if (Has1(FT1.Stamina) && await Q1([0x20, 0x0E], 0x21, ct) is { Length: >= 3 } st)
        {
            var names = new List<string>();
            for (int i = 0; i < st[2] && 3 + i < st.Length; i++)
                names.Add(st[3 + i] switch { 0x00 => "sound effects", 0x01 => "lighting", _ => $"function 0x{st[3 + i]:X2}" });
            if (names.Count > 0) SetInfo("plat:stamina", "Stamina mode turns off", _platCatPower, string.Join(", ", names));
        }
    }

    private static string PlatSnake(string pascal)
    {
        var sb = new System.Text.StringBuilder();
        for (int i = 0; i < pascal.Length; i++)
        {
            if (i > 0 && char.IsUpper(pascal[i]) && !char.IsUpper(pascal[i - 1])) sb.Append('_');
            sb.Append(char.ToUpperInvariant(pascal[i]));
        }
        return sb.ToString();
    }

    private bool HandlePlatformMessage(MdrMessage msg)
    {
        if (msg.Type is not (DataType.DataMdr or DataType.ShotMdr)) return false;
        var p = msg.Payload;
        if (p.Length < 2) return false;
        try
        {
            switch (p[0])
            {
                case CommonRetStatus or CommonNtfyStatus:
                    PlatApplyCommonStatus(p); return true;
                case CommonRetCap:
                    return true;
                case CommonNtfyParam:
                    PlatOnCommonParam(p); return true;

                case LeaRetStatus or LeaNtfyStatus:
                    PlatApplyLeaStatus(p); return true;
                case LeaRetParam or LeaNtfyParam:
                    PlatOnLeaParam(p); return true;
                case LeaRetCap or LeaRetExt or LeaNtfyExt:
                    return true;

                case AlertRetStatus or AlertNtfyStatus:
                    if (p[1] == AlLeAudio && p.Length >= 3 && msg.Payload[0] == AlertNtfyStatus) PlatOnLeAudioAlert(p[2]);
                    return true;
                case AlertNtfyParam:
                    PlatOnAlert(p); return true;

                case LogNtfyParam:
                    Trace($"Headset log notification (type 0x{p[1]:X2}, {p.Length} bytes) ignored");
                    return true;

                case 0xF3 or 0xF5 when p[1] is SysWearingDetector or SysCallSettings or SysQuickAccess or SysHeadGestureTraining:
                    PlatOnSystemStatus(p); return true;
                case 0xF7 or 0xF9 when p[1] is SysWearingDetector or SysCallSettings or SysReset or SysQuickAccess or SysHeadGestureTraining:
                    PlatOnSystemParam(p); return true;
                case 0xFD when p[1] == SysQuickAccess:
                    if (ParseQuickAccessTrigger(p) is { } qa)
                    {
                        Trace($"Quick Access triggered: {QuickAccessFunctionName(qa.Function)}");
                        RaiseQuickAccess(qa);
                    }
                    return true;
                case 0xFB or 0xFD when p[1] is SysWearingDetector or SysCallSettings or SysQuickAccess:
                    if (p[1] == SysWearingDetector) PlatOnFitResult(p);
                    else if (p[1] == SysCallSettings && p[0] == 0xFD) Trace("Headset acknowledged the call settings test sound");
                    return true;

                case 0x27 or 0x29 when p[1] == 0x0B && p.Length >= 4:
                    PlatApplyBatterySafeEffect(p[3]); return false;
            }
        }
        catch (Exception ex)
        {
            Trace($"Could not decode platform message {Convert.ToHexString(p)}: {ex.Message}");
            return true;
        }
        return false;
    }

    private void PlatApplyCommonStatus(byte[] p)
    {
        if (p.Length < 3) { Trace($"Short COMMON status {Convert.ToHexString(p)}"); return; }
        switch (p[1])
        {
            case ComConnectionStatus when p.Length >= 4:
                SetInfo("plat:lr", "Earbud connection", _platCatConnection, ConnectionStatusText(p[2], p[3])); break;
            case ComAudioCodec:
                SetInfo("plat:codec", "Bluetooth codec", _platCatConnection, CodecName(p[2])); break;
            case ComUpscaling when p.Length >= 4:
                SetInfo("plat:dsee", "Upscaling (DSEE)", _platCatSound, UpscalingStatusText(p[2], p[3])); break;
            case ComSpecialMode when ParseSpecialModes(p) is { } modes:
                SetInfo("plat:mode", "Connection mode", _platCatConnection, modes); break;
            case ComConcierge:
                break;
            default:
                Trace($"Unhandled COMMON status {Convert.ToHexString(p)}"); break;
        }
    }

    private void PlatOnCommonParam(byte[] p)
    {
        switch (p[1])
        {
            case ComEstablishedTime:
                Trace("Headset acknowledged the connection time"); break;
            case ComReconnectRequest when p.Length >= 20:
                Trace($"Headset asks the app to reconnect ({(p[2] == 0x01 ? "execute" : "confirming")}) to {ReadAddress(p, 3)}"); break;
            case ComDisconnectGatt:
                Trace("Headset asks the app to drop its Bluetooth LE (GATT) link"); break;
            default:
                Trace($"Unhandled COMMON param {Convert.ToHexString(p)}"); break;
        }
    }

    private void PlatApplyLeaStatus(byte[] p)
    {
        if (p.Length < 3) { Trace($"Short LEA status {Convert.ToHexString(p)}"); return; }
        switch (p[1])
        {
            case LeaTws when p.Length >= 5:
                SetInfo("plat:lea:stream", "LE Audio streaming", _platCatLeAudio,
                    p[2] == 0x00 ? $"Left: {LeaStreamingName(p[3])}; Right: {LeaStreamingName(p[4])}" : "LE Audio unavailable");
                break;
            case LeaHbs when p.Length >= 4:
                SetInfo("plat:lea:stream", "LE Audio streaming", _platCatLeAudio,
                    p[2] == 0x00 ? char.ToUpperInvariant(LeaStreamingName(p[3])[0]) + LeaStreamingName(p[3])[1..] : "LE Audio unavailable");
                break;
            case LeaClassicOnlySetting:
                if (Choices.Find(c => c.Key == "plat:lea:12") is { } ch) { ch.Enabled = p[2] == 0x00; RaiseChanged(ch.Key); }
                break;
            default:
                int mi = Array.FindIndex(LeaCantBeUsedMap, m => m.Inquired == p[1]);
                if (mi >= 0 && ParseLeaUnavailable(p) is { } text)
                {
                    SetInfo($"plat:lea:{p[1]:X2}", $"{LeaCantBeUsedMap[mi].Feature} with LE Audio", _platCatLeAudio, text);
                    SetRestriction(LeaRestrictedKeys(p[1]), LeaRestrictionNote(p[2]));
                }
                else Trace($"Unhandled LEA status {Convert.ToHexString(p)}");
                break;
        }
    }

    private void PlatOnLeaParam(byte[] p)
    {
        switch (p[1])
        {
            case LeaTws or LeaHbs when p.Length >= 3:
                SetInfo("plat:lea:history", "LE Audio pairing history", _platCatLeAudio, LeaPairedHistoryName(p[2])); break;
            case LeaClassicOnlySetting when p.Length >= 3:
                if (Choices.Find(c => c.Key == "plat:lea:12") is { } ch) { ch.Value = p[2]; RaiseChanged(ch.Key); }
                break;
            case LeaExecuteTargetChange or LeaChangeProfile or LeaNotifyDisconnecting:
                Trace($"LE Audio connection request ignored (type 0x{p[1]:X2})"); break;
            default:
                Trace($"Unhandled LEA param {Convert.ToHexString(p)}"); break;
        }
    }

    private void PlatOnLeAudioAlert(byte onOff)
    {
        if (onOff != 0x00 || _platLeAudioPromptShown) return;
        _platLeAudioPromptShown = true;
        RaisePrompt(new HeadsetPrompt("LE Audio",
            "This headset supports LE Audio, a newer Bluetooth audio technology. To use it, the phone or PC must also " +
            "support LE Audio, and the connection standby mode must include LE Audio.\n\nDon't show this notice again?",
            true, (dontShowAgain, c) => Session.SendAsync(DataType.DataMdr, LeAudioAlertConfirm(dontShowAgain), c)));
    }

    private void PlatOnAlert(byte[] p)
    {
        if (ParseAlertNtfy(p) is not { } a) { Trace($"Unhandled alert {Convert.ToHexString(p)}"); return; }
        switch (a.Type)
        {
            case AlFixedMessageLr:
            {
                byte side = a.DefaultSide == 0x01 ? (byte)0x02 : (byte)0x01;
                RaisePrompt(new HeadsetPrompt("Voice assistant", LrSelectionText(a.Message, a.DefaultSide), true,
                    (yes, c) => Session.SendAsync(DataType.DataMdr, AlertLrReply(a.Message, yes ? side : (byte)0x00), c)));
                break;
            }
            default:
            {
                string text = a.Type == AlFlexible ? FlexibleMessageText(a.Message, a.Items) : AlertMessageText(a.Message);
                bool ask = a.ActionType == 0x01;
                if (ask) text += "\n\nContinue?";
                RaisePrompt(new HeadsetPrompt("Headset message", text, ask,
                    (yes, c) => Session.SendAsync(DataType.DataMdr, AlertReply(a.Type, a.Message, yes), c)));
                break;
            }
        }
    }

    private void PlatOnSystemStatus(byte[] p)
    {
        if (p.Length < 3) return;
        switch (p[1])
        {
            case SysCallSettings:
                PlatApplyCallStatus(p, raise: true); break;
            case SysQuickAccess:
                foreach (var c in Choices.Where(c => c.Key.StartsWith("plat:qa:", StringComparison.Ordinal)))
                { c.Enabled = p[2] == 0x00; RaiseChanged(c.Key); }
                break;
            case SysHeadGestureTraining when p[0] == 0xF5 && p.Length >= 4:
                SetInfo("plat:hgt:mode", "Head gesture practice", _platCatControls, p[2] == 0x00 ? "Running" : "Stopped"); break;
            case SysWearingDetector:
                PlatOnFitStatus(p); break;
        }
    }

    private void PlatOnSystemParam(byte[] p)
    {
        if (p.Length < 3) return;
        switch (p[1])
        {
            case SysWearingDetector:
                PlatOnFitProgress(p); break;
            case SysCallSettings when ParseCallSettingsParam(p) is { } cs:
                _platCallOn = cs.On; _platCallA = cs.ValueA; _platCallB = cs.ValueB;
                if (Toggles.Find(t => t.Key == "plat:call") is { } t) { t.Value = _platCallOn; RaiseChanged(t.Key); }
                if (Sliders.Find(s => s.Key == "plat:call:a") is { } sa) { sa.Value = cs.ValueA; RaiseChanged(sa.Key); }
                if (Sliders.Find(s => s.Key == "plat:call:b") is { } sb) { sb.Value = cs.ValueB; RaiseChanged(sb.Key); }
                break;
            case SysReset when p[0] == 0xF9:
                RaisePrompt(new HeadsetPrompt("Reset settings", ResetResultText(p[2]), false, null)); break;
            case SysQuickAccess when ParseQuickAccessParam(p) is { } fns:
                _platQuickAccess = fns;
                for (int i = 0; i < fns.Length; i++)
                    if (Choices.Find(c => c.Key == $"plat:qa:{i}") is { } c) { c.Value = fns[i]; RaiseChanged(c.Key); }
                break;
            case SysHeadGestureTraining when p[0] == 0xF9:
                SetInfo("plat:hgt:last", "Detected head gesture", _platCatControls, $"{HeadGestureName(p[2])} ({DateTime.Now:T})"); break;
            default:
                Trace($"Unhandled SYSTEM param {Convert.ToHexString(p)}"); break;
        }
    }

    private void PlatApplyBatterySafeEffect(byte effect) =>
        SetInfo("plat:bsm:effect", "Battery safe mode effect", _platCatPower, effect == 0x00 ? "Active" : "Not active");
}
