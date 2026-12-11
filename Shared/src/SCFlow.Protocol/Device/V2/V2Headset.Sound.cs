using SCFlow.Protocol.Transport;
using static SCFlow.Protocol.Device.V2.V2SoundCodec;
using FT1 = SCFlow.Protocol.Generated.V2.FunctionTypeTable1;
using FT2 = SCFlow.Protocol.Generated.V2.FunctionTypeTable2;

namespace SCFlow.Protocol.Device.V2;

public sealed partial class V2Headset
{
    private const string SndCatEq = "Equalizer", SndCatSound = "Sound", SndCatPlay = "Playback", SndCatSar = "Sound AR & auto play",
        SndCatSense = "Adaptive Sound Control", SndCatHr = "Heart rate", SndCatOpt = "Optimization";

    private byte _sndUlt;
    private int[] _sndCustomEq = [];
    private byte[] _sndCseEffects = [];
    private readonly Dictionary<byte, int[]> _sndCseLevels = new();
    private List<(byte Effect, bool Enabled)> _sndUltAssign = new();
    private int _sndUltMin, _sndUltMax = 255;
    private readonly SortedDictionary<int, int> _sndLrValues = new();
    private List<(byte Item, bool Mandatory)> _sndListenItems = new();
    private List<byte> _sndListenAssigned = new();
    private byte _sndCallVolType;
    private int _sndCallVolMax = 15;
    private bool _sndTvOn;
    private byte _sndTvSync;
    private readonly HashSet<byte> _sndOptTypes = new();

    private async Task InitSoundAsync(CancellationToken ct)
    {
        await Guard("sound: EQ extras", () => SndInitEqAsync(ct));
        await Guard("sound: audio extras", () => SndInitAudioAsync(ct));
        await Guard("sound: playback extras", () => SndInitPlayAsync(ct));
        await Guard("sound: SAR / auto play", () => SndInitSarAsync(ct));
        await Guard("sound: sense", () => SndInitSenseAsync(ct));
        await Guard("sound: optimizers", () => SndInitOptAsync(ct));
    }

    private Task SndSend(byte[] payload, CancellationToken ct) => Session.SendAsync(DataType.DataMdr, payload, ct);

    private ToggleSetting SndAddToggle(string key, string title, string cat, Func<bool, byte[]?> build)
    {
        ToggleSetting t = null!;
        t = new ToggleSetting(key, title, cat, async (on, c) =>
        {
            var payload = build(on);
            if (payload == null) { RaiseChanged(key); return; }
            await SndSend(payload, c);
            t.Value = on;
            RaiseChanged(key);
        });
        Toggles.Add(t);
        return t;
    }

    private ChoiceSetting SndAddChoice(string key, string title, string cat, IReadOnlyList<Choice> opts, Func<byte, byte[]> build)
    {
        ChoiceSetting ch = null!;
        ch = new ChoiceSetting(key, title, cat, opts, async (v, c) =>
        {
            await SndSend(build(v), c);
            ch.Value = v;
            RaiseChanged(key);
        });
        Choices.Add(ch);
        return ch;
    }

    private SliderSetting SndAddSlider(string key, string title, string cat, int min, int max, Func<int, byte[]> build,
        Func<int, string>? format = null)
    {
        SliderSetting s = null!;
        s = new SliderSetting(key, title, cat, min, max, async (v, c) =>
        {
            await SndSend(build(v), c);
            s.Value = v;
            RaiseChanged(key);
        }) { Format = format };
        Sliders.Add(s);
        return s;
    }

    private void SndSetEnabled(string key, bool enabled)
    {
        if (Toggles.Find(t => t.Key == key) is { } t) t.Enabled = enabled;
        if (Choices.Find(c => c.Key == key) is { } ch) ch.Enabled = enabled;
        if (Sliders.Find(s => s.Key == key) is { } s) s.Enabled = enabled;
        if (Actions.Find(a => a.Key == key) is { } a) a.Enabled = enabled;
        RaiseChanged(key);
    }

    private void SndSetEnabledPrefix(string prefix, bool enabled)
    {
        foreach (var t in Toggles) if (t.Key.StartsWith(prefix, StringComparison.Ordinal)) t.Enabled = enabled;
        foreach (var c in Choices) if (c.Key.StartsWith(prefix, StringComparison.Ordinal)) c.Enabled = enabled;
        foreach (var s in Sliders) if (s.Key.StartsWith(prefix, StringComparison.Ordinal)) s.Enabled = enabled;
        foreach (var a in Actions) if (a.Key.StartsWith(prefix, StringComparison.Ordinal)) a.Enabled = enabled;
        RaiseChanged(prefix);
    }

    private void SndSetToggle(string key, bool value)
    {
        if (Toggles.Find(t => t.Key == key) is { } t) { t.Value = value; RaiseChanged(key); }
    }

    private void SndSetChoice(string key, byte value)
    {
        if (Choices.Find(c => c.Key == key) is not { } ch) return;
        if (!ch.Options.Any(o => o.Value == value)) Trace($"{key}: unknown value 0x{value:X2}");
        ch.Value = value;
        RaiseChanged(key);
    }

    private void SndSetSlider(string key, int value)
    {
        if (Sliders.Find(s => s.Key == key) is { } s) { s.Value = Math.Clamp(value, s.Min, s.Max); RaiseChanged(key); }
    }

    private List<string> SndBandLabels(byte type, int count, byte[]? ext)
    {
        var labels = new List<string>();
        if (ext != null)
        {
            try { labels = V2Codec.ParseEqExtendedInfo(ext).Select(b => b.Label).ToList(); }
            catch (FormatException) { Trace($"Bad EQ band info for type 0x{type:X2}"); }
        }
        while (labels.Count < count) labels.Add($"Band {labels.Count + 1}");
        return labels;
    }

    private static Func<int, string> SndCentered(int steps)
    {
        int center = Math.Max(0, (steps - 1) / 2);
        return v => (v - center).ToString("+0;-0;0");
    }

    private async Task SndInitEqAsync(CancellationToken ct)
    {
        bool ultB = Has1(FT1.PresetEqAndUltTypeBAndErrorcode);
        if (ultB || Has1(FT1.PresetEqAndUltMode))
        {
            byte ultType = ultB ? V2Codec.EqPresetUltB : V2Codec.EqPresetUlt;
            var opts = new List<Choice> { new(0x00, "Off"), new(0x01, ultB ? "ULT" : "ULT 1") };
            if (!ultB && (await Q1(GetEqCap(V2Codec.EqPresetUlt), V2Codec.EqRetCap, ct) is not { Length: >= 5 } cap || cap[4] != 0))
                opts.Add(new Choice(0x02, "ULT 2"));
            var ch = SndAddChoice("snd:eq:ult", "ULT mode", SndCatEq, opts, v =>
            {
                _sndUlt = v;
                return SetPresetUlt(Eq?.PresetId ?? 0x00, v, Eq?.BandLevels ?? [], ultType);
            });
            if (await Q1(V2Codec.GetEqParam(ultType), V2Codec.EqRetParam, ct) is { } p && ParsePresetUltParam(p) is { } u)
                ch.Value = _sndUlt = u.Ult;
        }

        byte errType = ultB ? V2Codec.EqPresetUltB : Has1(FT1.PresetEqAndErrorcode) ? V2Codec.EqPresetErr : (byte)0xFF;
        if (errType != 0xFF &&
            await Q1([V2Codec.EqGetStatus, errType], V2Codec.EqRetStatus, ct) is { } es && ParseStatusWithReasons(es) is { } er)
            SetInfo("snd:eq:err", "Equalizer availability", SndCatEq, ReasonsText(er.Enabled, er.Reasons, EqDisableReason));

        if (Has1(FT1.SoundEffect) && await Q1(GetEqCap(V2Codec.EqSoundEffect), V2Codec.EqRetCap, ct) is { } sc &&
            ParseSoundEffectCapability(sc) is { } seCap && seCap.Effects.Length > 0)
        {
            var opts = seCap.Effects.Where(e => e is not (0xFE or 0xFF)).Select(e => new Choice(e, SoundEffectLabel(e))).ToList();
            var ch = SndAddChoice("snd:eq:se", "Sound effect", SndCatEq, opts, SetSoundEffect);
            if (await Q1(V2Codec.GetEqParam(V2Codec.EqSoundEffect), V2Codec.EqRetParam, ct) is { Length: >= 3 } p) ch.Value = p[2];
            if (await Q1([V2Codec.EqGetStatus, V2Codec.EqSoundEffect], V2Codec.EqRetStatus, ct) is { } s && ParseSoundEffectStatus(s) is { } st)
                SndApplySoundEffectStatus(st);
        }

        if (Has1(FT1.CustomEq) && await Q1(GetEqCap(V2Codec.EqCustom), V2Codec.EqRetCap, ct) is { } cc &&
            ParseCustomEqCapability(cc) is { } ceq && ceq.Bands > 0)
        {
            int steps = ceq.Steps > 1 ? ceq.Steps : 21;
            var ext = await Q1([V2Codec.EqGetExt, V2Codec.EqCustom], V2Codec.EqRetExt, ct);
            var labels = SndBandLabels(V2Codec.EqCustom, ceq.Bands, ext);
            _sndCustomEq = new int[ceq.Bands];
            Array.Fill(_sndCustomEq, (steps - 1) / 2);
            if (await Q1(V2Codec.GetEqParam(V2Codec.EqCustom), V2Codec.EqRetParam, ct) is { } p && ParseBandLevels(p, 2) is { } lv)
                for (int i = 0; i < Math.Min(lv.Length, _sndCustomEq.Length); i++) _sndCustomEq[i] = lv[i];
            for (int i = 0; i < ceq.Bands; i++)
            {
                int band = i;
                var s = SndAddSlider($"snd:eq:ceq:{i}", $"Custom EQ {labels[i]}", SndCatEq, 0, steps - 1, v =>
                {
                    _sndCustomEq[band] = v;
                    return SetCustomEq(_sndCustomEq);
                }, SndCentered(steps));
                s.Value = Math.Clamp(_sndCustomEq[i], 0, steps - 1);
            }
            if (await Q1([V2Codec.EqGetStatus, V2Codec.EqCustom], V2Codec.EqRetStatus, ct) is { Length: >= 3 } st)
                SndSetEnabledPrefix("snd:eq:ceq:", st[2] == 0x00);
        }

        if (Has1(FT1.CustomizableSoundEffect)) await SndInitCseAsync(ct);

        if (Has1(FT1.UltSoundEffectAssign) && await Q1(V2Codec.GetEqParam(EqUltAssign), V2Codec.EqRetParam, ct) is { } ua &&
            ParseUltAssign(ua) is { Count: > 0 } assign)
        {
            if (await Q1(GetEqCap(EqUltAssign), V2Codec.EqRetCap, ct) is { } uc && ParseUltAssignCapability(uc) is { } mm)
                (_sndUltMin, _sndUltMax) = mm;
            _sndUltAssign = assign;
            foreach (var (effect, enabled) in assign)
            {
                byte e = effect;
                var t = SndAddToggle($"snd:eq:ultbtn:{e}", $"ULT button cycles through {SoundEffectLabel(e)}", SndCatEq, on =>
                {
                    var next = _sndUltAssign.Select(x => x.Effect == e ? (x.Effect, on) : x).ToList();
                    int count = next.Count(x => x.Item2);
                    if (count < _sndUltMin || count > _sndUltMax)
                    {
                        Trace($"ULT button needs between {_sndUltMin} and {_sndUltMax} effects; not changing {SoundEffectLabel(e)}");
                        return null;
                    }
                    _sndUltAssign = next;
                    return SetUltAssign(next);
                });
                t.Value = enabled;
            }
        }

        if (Has1(FT1.LrBalanceCorrection)) await SndInitLrBalanceAsync(ct);

        if (Has1(FT1.TurnKeyEqController)) await SndInitTurnKeyAsync(ct);
        SndInitTurnKeyInstall();
    }

    private void SndApplySoundEffectStatus((bool Enabled, List<(byte Effect, bool Enabled)> Effects) st)
    {
        SndSetEnabled("snd:eq:se", st.Enabled);
        var off = st.Effects.Where(e => !e.Enabled).Select(e => SoundEffectLabel(e.Effect)).ToList();
        if (off.Count > 0) SetInfo("snd:eq:se:status", "Sound effects unavailable now", SndCatEq, string.Join(", ", off));
        else if (Infos.Exists(i => i.Key == "snd:eq:se:status")) SetInfo("snd:eq:se:status", "Sound effects unavailable now", SndCatEq, "None");
    }

    private async Task SndInitCseAsync(CancellationToken ct)
    {
        if (await Q1(GetEqCap(EqCseSelect), V2Codec.EqRetCap, ct) is not { } cap || ParseCseCapability(cap) is not { } cc || cc.Effects.Length == 0)
            return;
        _sndCseEffects = cc.Effects;
        int bands = cc.A;
        int steps = cc.B > 1 ? cc.B : 21;
        var ext = await Q1([V2Codec.EqGetExt, EqCseSelect], V2Codec.EqRetExt, ct);
        var labels = SndBandLabels(EqCseSelect, bands, ext);

        byte selected = 0xFF;
        if (await Q1(V2Codec.GetEqParam(EqCseSelect), V2Codec.EqRetParam, ct) is { } p && ParseCseSelectRet(p) is { } ret)
        {
            selected = ret.Selected;
            SndCseExclusiveInfo(ret.Exclusive);
            for (int i = 0; i < Math.Min(ret.Blocks.Count, _sndCseEffects.Length); i++) _sndCseLevels[_sndCseEffects[i]] = ret.Blocks[i];
            if (ret.Blocks.Count > 0) bands = Math.Max(bands, ret.Blocks.Max(b => b.Length));
        }
        labels = SndBandLabels(EqCseSelect, bands, ext);

        var ch = SndAddChoice("snd:eq:cse", "Customizable sound effect", SndCatEq,
            _sndCseEffects.Select(e => new Choice(e, SoundEffectLabel(e))).ToList(), SetCseSelect);
        ch.Value = selected;

        foreach (var effect in _sndCseEffects)
        {
            byte e = effect;
            if (!_sndCseLevels.TryGetValue(e, out var levels) || levels.Length == 0)
            {
                levels = new int[bands];
                Array.Fill(levels, (steps - 1) / 2);
                _sndCseLevels[e] = levels;
            }
            for (int i = 0; i < levels.Length; i++)
            {
                int band = i;
                var s = SndAddSlider($"snd:eq:cse:{e}:{i}", $"{SoundEffectLabel(e)} {(i < labels.Count ? labels[i] : $"Band {i + 1}")}",
                    SndCatEq, 0, steps - 1, v =>
                    {
                        var cur = _sndCseLevels[e];
                        if (band < cur.Length) cur[band] = v;
                        return SetCseCustom(e, cur);
                    }, SndCentered(steps));
                s.Value = Math.Clamp(levels[i], 0, steps - 1);
            }
            Actions.Add(new ActionSetting($"snd:eq:cse:reset:{e}", $"Reset {SoundEffectLabel(e)}", SndCatEq, "Reset",
                c => SndSend(SetCseReset(e), c))
            {
                Description = $"Restores the default band levels of the {SoundEffectLabel(e)} sound effect.",
                ConfirmText = $"Reset the {SoundEffectLabel(e)} sound effect to its default levels?",
            });
        }
    }

    private void SndCseExclusiveInfo(byte[] exclusive)
    {
        if (exclusive.Length > 0)
            SetInfo("snd:eq:cse:excl", "Customizable sound effect", SndCatEq,
                "Unavailable while " + string.Join(", ", exclusive.Select(x => x == 0x00 ? "Stamina mode is on" : $"function 0x{x:X2} is active")));
        else if (Infos.Exists(i => i.Key == "snd:eq:cse:excl"))
            SetInfo("snd:eq:cse:excl", "Customizable sound effect", SndCatEq, "Available");
    }

    private void SndApplyCseLevels(byte effect, int[] levels)
    {
        if (!_sndCseLevels.TryGetValue(effect, out var cur)) return;
        for (int i = 0; i < Math.Min(cur.Length, levels.Length); i++)
        {
            cur[i] = levels[i];
            SndSetSlider($"snd:eq:cse:{effect}:{i}", levels[i]);
        }
    }

    private async Task SndInitLrBalanceAsync(CancellationToken ct)
    {
        var t = SndAddToggle("snd:eq:lr", "L/R balance correction", SndCatEq, SetLrBalance);
        if (await Q1(V2Codec.GetEqParam(EqLrBalance), V2Codec.EqRetParam, ct) is { Length: >= 3 } p) SndApplyLrBalance(p[2]);
        if (await Q1([V2Codec.EqGetStatus, EqLrBalance], V2Codec.EqRetStatus, ct) is { Length: >= 3 } ls) t.Enabled = ls[2] == 0x00;

        if (await Q1(GetEqCap(EqLrAdjust), V2Codec.EqRetCap, ct) is not { } cap || ParseLrAdjustCapability(cap) is not { Steps: > 0 } lc)
            return;
        for (int step = 1; step <= lc.Steps; step++) _sndLrValues[step] = Math.Clamp(0, lc.Min, lc.Max);
        if (await Q1(V2Codec.GetEqParam(EqLrAdjust), V2Codec.EqRetParam, ct) is { } ap && ParseLrAdjustParam(ap) is { } adj)
            foreach (var (st, v) in adj.Entries) _sndLrValues[st] = SndLrValue(v, lc.Min);
        bool signed = lc.Min < 0;
        for (int step = 1; step <= lc.Steps; step++)
        {
            int k = step;
            var s = SndAddSlider($"snd:eq:lradj:{k}", $"L/R balance, step {k}", SndCatEq, lc.Min, lc.Max, v =>
            {
                _sndLrValues[k] = v;
                return SetLrAdjust(LrPhaseApply, _sndLrValues.Select(x => (x.Key, x.Value)).ToList());
            }, signed ? v => v > 0 ? $"R +{v}" : v < 0 ? $"L +{-v}" : "Centre" : null);
            s.Value = Math.Clamp(_sndLrValues.GetValueOrDefault(k), lc.Min, lc.Max);
        }
        if (await Q1([V2Codec.EqGetStatus, EqLrAdjust], V2Codec.EqRetStatus, ct) is { Length: >= 3 } st2)
            SndSetEnabledPrefix("snd:eq:lradj:", st2[2] == 0x00);
    }

    private static int SndLrValue(byte raw, int min) => min < 0 ? (sbyte)raw : raw;

    private void SndApplyLrBalance(byte v)
    {
        SndSetToggle("snd:eq:lr", v == On);
        if (v == 0x02) SetInfo("snd:eq:lr:info", "L/R balance correction", SndCatEq, "Not set up yet (run the balance test in Sony's app)");
        else if (v is not (On or Off)) Trace($"L/R balance: unknown value 0x{v:X2}");
    }

    private const string SndCreatorsEqBlob = "AQERUHJlc2V0TmFtZVN0cmluZzcQIAoJCAcGBggHCAkKLWayo53D06ZPFB/8wRUxvA==";

    private void SndInitTurnKeyInstall()
    {
        if (!Has1(FT1.TurnKeyEq) || Info?.ModelName.Contains("WH-1000XM4", StringComparison.OrdinalIgnoreCase) != true) return;
        if (EqCapability?.Presets.Any(p => p.Id == 0xB6 || p.Name.Contains("PresetNameString7", StringComparison.Ordinal)) == true) return;
        Actions.Add(new ActionSetting("snd:eq:tk:install", "Add \"Creators 1\" equalizer preset", SndCatEq, "Add preset",
            c => SndSend(InstallTurnKeyPreset(Convert.FromBase64String(SndCreatorsEqBlob)), c))
        {
            Description = "Adds Sony's extra \"Creators 1\" preset. The headset may reconnect.",
            ConfirmText = "Add the \"Creators 1\" equalizer preset to the headset?\n\nThe headset may disconnect and reconnect. " +
                          "You can remove it later with the Delete button for downloaded presets.",
        });
    }

    private async Task SndInitTurnKeyAsync(CancellationToken ct)
    {
        if (await Q1(GetEqCap(EqTurnKeyMgmt), V2Codec.EqRetCap, ct) is { } cap && CountedList(cap, 2) is { } deletable)
            foreach (var preset in deletable)
            {
                byte id = preset;
                string name = EqCapability?.Presets.FirstOrDefault(x => x.Id == id)?.Name ?? Labels.EqPresetName(id);
                Actions.Add(new ActionSetting($"snd:eq:tk:del:{id}", $"Downloaded EQ \"{name}\"", SndCatEq, "Delete",
                    c => SndSend(DeleteTurnKeyPreset(id), c))
                {
                    Description = "Removes this downloaded preset.",
                    ConfirmText = $"Delete the equalizer preset \"{name}\" from the headset?",
                });
            }
        if (await Q1([V2Codec.EqGetStatus, EqTurnKeyMgmt], V2Codec.EqRetStatus, ct) is { Length: >= 3 } s)
            SetInfo("snd:eq:tk:limit", "Downloaded EQ presets", SndCatEq, s[2] == 0x00 ? "Storage full" : "Space available");
    }

    private static string SndTurnKeyResult(byte v) => v switch
    {
        0x00 => "Succeeded", 0x01 => "Not supported", 0x02 => "Failed", _ => $"Result 0x{v:X2}",
    };

    private async Task SndInitAudioAsync(CancellationToken ct)
    {
        if (Has1(FT1.UpscalingAutoOffWithStatusDisableReason) &&
            await Q1([V2Codec.AudGetStatus, V2Codec.AudUpscalingErr], V2Codec.AudRetStatus, ct) is { } ds)
            SndAudioReasons(ds);
        if (Has1(FT1.BgmModeSmallMiddleLargeAndErrorcode) &&
            await Q1([V2Codec.AudGetStatus, V2Codec.AudBgmErr], V2Codec.AudRetStatus, ct) is { } bs)
            SndAudioReasons(bs);

        if (Has1(FT1.ListeningOptionAssignCustomizable)) await SndInitListeningAssignAsync(ct);
        if (Has1(FT1.Audio360UpmixOptimization)) await SndInitUpmix360Async(AudUpmix360Opt, "360 Upmix optimization", ct);
        if (Has1(FT1.Audio360UpmixHeadtracking)) await SndInitUpmix360Async(AudUpmix360Ht, "360 Upmix head tracking", ct);
    }

    private void SndAudioReasons(byte[] p)
    {
        if (ParseStatusWithReasons(p) is not { } r) return;
        if (p[1] == V2Codec.AudUpscalingErr)
            SetInfo("snd:aud:dsee:reason", "DSEE availability", SndCatSound, ReasonsText(r.Enabled, r.Reasons, AudioDisableReason));
        else if (p[1] == V2Codec.AudBgmErr)
            SetInfo("snd:aud:bgm:reason", "BGM effect availability", SndCatSound, ReasonsText(r.Enabled, r.Reasons, AudioDisableReason));
    }

    private async Task SndInitListeningAssignAsync(CancellationToken ct)
    {
        if (await Q1(V2Codec.GetAudioCapability(AudListeningAssign), V2Codec.AudRetCap, ct) is not { } cap ||
            ParseListeningAssignCapability(cap) is not { } lc || lc.Items.Count == 0) return;
        _sndListenItems = lc.Items;
        if (await Q1(V2Codec.GetAudioParam(AudListeningAssign), V2Codec.AudRetParam, ct) is { } p && ParseListeningAssignParam(p) is { } cur)
            _sndListenAssigned = cur.Where(x => x != 0xFF).ToList();
        foreach (var (item, mandatory) in _sndListenItems)
        {
            byte it = item;
            var t = SndAddToggle($"snd:aud:lo:{it}", $"Listening mode button includes {ListeningItemLabel(it)}", SndCatSound, on =>
            {
                var next = _sndListenItems.Where(x => x.Mandatory || (x.Item == it ? on : _sndListenAssigned.Contains(x.Item)))
                    .Select(x => x.Item).ToList();
                _sndListenAssigned = next;
                return SetListeningAssign(next);
            });
            t.Value = mandatory || _sndListenAssigned.Contains(it);
            t.Enabled = lc.Flexible && !mandatory;
        }
        if (await Q1([V2Codec.AudGetStatus, AudListeningAssign], V2Codec.AudRetStatus, ct) is { Length: >= 3 } s)
            SndListenEnabled(s[2] == 0x00);
    }

    private void SndListenEnabled(bool enabled)
    {
        foreach (var (item, mandatory) in _sndListenItems)
            SndSetEnabled($"snd:aud:lo:{item}", enabled && !mandatory);
    }

    private void SndApplyListenAssigned(byte[] items)
    {
        _sndListenAssigned = items.Where(x => x != 0xFF).ToList();
        foreach (var (item, mandatory) in _sndListenItems)
            SndSetToggle($"snd:aud:lo:{item}", mandatory || _sndListenAssigned.Contains(item));
    }

    private async Task SndInitUpmix360Async(byte type, string title, CancellationToken ct)
    {
        var items = new List<byte>();
        if (await Q1(V2Codec.GetAudioCapability(type), V2Codec.AudRetCap, ct) is { } cap && ParseUpmix360Capability(cap) is { } ci)
            items.AddRange(ci.Where(x => x is not (0x00 or 0xFF)));
        List<(byte Item, bool On)> cur = [];
        if (await Q1(V2Codec.GetAudioParam(type), V2Codec.AudRetParam, ct) is { } p && ParseUpmix360Param(p) is { } pl) cur = pl;
        foreach (var (item, _) in cur) if (item is not (0x00 or 0xFF) && !items.Contains(item)) items.Add(item);
        foreach (var item in items)
        {
            byte it = item;
            var t = SndAddToggle($"snd:aud:{type}:{it}", $"{title} ({UpmixItemLabel(it)})", SndCatSound, on => SetUpmix360(type, it, on));
            t.Value = cur.Exists(x => x.Item == it && x.On);
        }
        if (await Q1([V2Codec.AudGetStatus, type], V2Codec.AudRetStatus, ct) is { Length: >= 3 } s) SndUpmix360Status(s);
    }

    private void SndUpmix360Status(byte[] p)
    {
        SndSetEnabledPrefix($"snd:aud:{p[1]}:", p[2] == 0x00);
        if (p[1] == AudUpmix360Opt && p.Length >= 4)
        {
            sbyte st = (sbyte)p[3];
            SetInfo("snd:aud:360opt:status", "360 Upmix optimization", SndCatSound, st < 0 ? "Not optimized" : $"Optimized (profile {st})");
        }
    }

    private async Task SndInitPlayAsync(CancellationToken ct)
    {
        bool callVol = Has1(FT1.PlaybackControllerWithCallVolumeAdjustment) || Has1(FT1.PlaybackControllerWithCallVolumeAdjustmentAndMute) ||
                       Has1(FT1.PlaybackControllerWithCallVolumeAdjustmentAndFunctionChange);
        bool mute = Has1(FT1.PlaybackControllerWithCallVolumeAdjustmentAndMute);
        if (callVol)
        {
            byte capType = Has1(FT1.PlaybackControllerWithCallVolumeAdjustmentAndFunctionChange) &&
                           !Has1(FT1.PlaybackControllerWithCallVolumeAdjustment) && !mute ? V2Codec.PlayCtlCallVolFn : V2Codec.PlayCtlCallVol;
            if (await Q1([V2Codec.PlayGetCap, capType], V2Codec.PlayRetCap, ct) is { Length: >= 4 } c && c[3] > 1) _sndCallVolMax = c[3] - 1;
            _sndCallVolType = mute ? V2Codec.CallVolumeMute : V2Codec.CallVolume;
            var s = SndAddSlider("snd:play:callvol", "Call volume", SndCatPlay, 0, _sndCallVolMax, v => V2Codec.SetVolume(_sndCallVolType, v));
            if (await Q1([V2Codec.PlayGetParam, _sndCallVolType], V2Codec.PlayRetParam, ct) is { } p && ParseVolumeParam(p) is { } vp)
                SndApplyVolume(vp);
        }
        if (mute && await Q1([V2Codec.PlayGetParam, V2Codec.MusicVolumeMute], V2Codec.PlayRetParam, ct) is { } mp && ParseVolumeParam(mp) is { } mv)
            SndApplyVolume(mv);

        if (Has2(FT2.UsbBrowser) && await Q1([V2Codec.PlayGetCap, PlayMode], V2Codec.PlayRetCap, ct) is { } pc && CountedList(pc, 2) is { Length: > 0 } modes)
        {
            var ch = SndAddChoice("snd:play:mode", "Play mode (USB / storage playback)", SndCatPlay,
                modes.Select(m => new Choice(m, PlayModeLabel(m))).ToList(), SetPlayMode);
            if (await Q1([V2Codec.PlayGetParam, PlayMode], V2Codec.PlayRetParam, ct) is { Length: >= 3 } p) ch.Value = p[2];
            if (await Q1([V2Codec.PlayGetStatus, PlayMode], V2Codec.PlayRetStatus, ct) is { Length: >= 3 } s) ch.Enabled = s[2] == 0x00;
        }
    }

    private void SndApplyVolume((byte Type, int Volume, bool? Muted) v)
    {
        bool call = v.Type is V2Codec.CallVolume or V2Codec.CallVolumeMute;
        if (call) SndSetSlider("snd:play:callvol", v.Volume);
        if (v.Muted is { } m)
            SetInfo(call ? "snd:play:callmute" : "snd:play:musicmute", call ? "Call audio" : "Music audio", SndCatPlay, m ? "Muted" : "Not muted");
    }

    private async Task SndInitSarAsync(CancellationToken ct)
    {
        if (Has1(FT1.Sar) && await Q1([SarGetCap, SarSar], SarRetCap, ct) is { } sc && CountedList(sc, 2) is { } sv)
            SetInfo("snd:sar:sar", "Sound AR services", SndCatSar, sv.Length == 0 ? "None" : string.Join(", ", sv.Select(SarServiceLabel)));
        if (Has1(FT1.AutoPlay) && await Q1([SarGetCap, SarAutoPlay], SarRetCap, ct) is { } ac && CountedList(ac, 2) is { } av)
            SetInfo("snd:sar:autoplay", "Auto Play services", SndCatSar, av.Length == 0 ? "None" : string.Join(", ", av.Select(AutoPlayServiceLabel)));
        if (Has1(FT1.IntegratedAutoPlay) && await Q1([SarGetCap, SarIntegratedAutoPlay], SarRetCap, ct) is { Length: >= 4 } ic)
            SetInfo("snd:sar:iautoplay", "Integrated Auto Play", SndCatSar, $"Supported (capability 0x{(ic[2] << 8) | ic[3]:X4})");

        if (Has1(FT1.GattConnectable))
        {
            var t = SndAddToggle("snd:sar:gatt", "Allow apps to connect over Bluetooth LE (GATT)", "Connections", SetGattConnectable);
            if (await Q1([SarGetParam, SarGatt], SarRetParam, ct) is { Length: >= 3 } p) t.Value = p[2] == On;
            if (await Q1([SarGetStatus, SarGatt], SarRetStatus, ct) is { Length: >= 3 } s) t.Enabled = s[2] == 0x00;
        }

        bool headTracker = Has1(FT1.HeadTrackerCompassAccelType) || Has1(FT1.HeadTrackerAccelType);
        byte calType = Has1(FT1.SarOptimizationCompassAccelType) || Has1(FT1.HeadTrackerCompassAccelType) ? SarOptCompassAccel
            : Has1(FT1.SarOptimizationAccelType) || Has1(FT1.HeadTrackerAccelType) ? SarOptAccel : (byte)0xFF;
        if (calType != 0xFF)
        {
            byte ty = calType;
            if (headTracker)
                SetInfo("snd:sar:ht", "Head tracking", SndCatSar,
                    "Supported. Calibrate the head-motion sensor below so spatial sound follows your head accurately.");
            Actions.Add(new ActionSetting("snd:sar:cal:accel", headTracker ? "Head tracking calibration" : "Head-motion sensor calibration", SndCatSar, "Start",
                c => SndSend(SetSarCalibration(ty, CalAccelStart), c))
            {
                Description = "Wear the headset and turn your head slowly. Progress shows below.",
            });
            if (ty == SarOptCompassAccel)
                Actions.Add(new ActionSetting("snd:sar:cal:compass", "Compass calibration", SndCatSar, "Start",
                    c => SndSend(SetSarCalibration(ty, CalCompassStart), c))
                {
                    Description = "Run after the head-motion measurement succeeds.",
                });
            Actions.Add(new ActionSetting("snd:sar:cal:finish", "Finish sensor calibration", SndCatSar, "Finish",
                c => SndSend(SetSarCalibration(ty, CalFinish), c)));
            if (await Q1([SarGetStatus, ty], SarRetStatus, ct) is { } s) SndSarStatus(s);
        }
    }

    private void SndSarStatus(byte[] p)
    {
        if (p.Length < 3) return;
        if (p[1] == SarGatt) { SndSetEnabled("snd:sar:gatt", p[2] == 0x00); return; }
        if (p[1] is SarOptCompassAccel or SarOptAccel)
        {
            SndSetEnabledPrefix("snd:sar:cal:", p[2] == 0x00);
            if (p.Length >= 4)
                SetInfo("snd:sar:cal:status", "Sensor calibration", SndCatSar, p[3] switch { 0x00 => "Not optimized", 0x01 => "Optimized", _ => $"0x{p[3]:X2}" });
        }
    }

    private async Task SndInitSenseAsync(CancellationToken ct)
    {
        byte type = Has1(FT1.AdaptiveControlWithParameterNotification) ? SenseAdaptiveWithParam : Has1(FT1.AutoNcasm) ? SenseAdaptive : (byte)0xFF;
        if (type != 0xFF)
        {
            byte ty = type;
            byte[] functions = [];
            if (await Q1([SenseGetCap, ty], SenseRetCap, ct) is { } cap && CountedList(cap, 2) is { } fl) functions = fl;
            if (functions.Length > 0)
                SetInfo("snd:sense:cap", "Adaptive Sound Control can change", SndCatSense,
                    string.Join(", ", functions.Select(SenseFunctionLabel).Distinct()));
            SndAddToggle("snd:sense:adaptive", "Adaptive Sound Control (headset side)", SndCatSense, on =>
            {
                var items = SndSenseItems(functions);
                if (items.Count == 0) { Trace("Adaptive Sound Control: no current state to send"); return null; }
                return SetSenseAdaptive(ty, on, items);
            });
        }

        if (Has1(FT1.HeartRateSensorSetting)) await SndInitHrToggleAsync(SenseHrSetting, "Heart rate sensor", ct);
        if (Has1(FT1.HeartRateProfileSetting)) await SndInitHrToggleAsync(SenseHrProfile, "Share heart rate with other apps (Bluetooth profile)", ct);
        if (Has1(FT1.HeartRateSensorInformation))
        {
            if (await Q1([SenseGetCap, SenseHrInfo], SenseRetCap, ct) is { Length: >= 3 } c)
                SetInfo("snd:sense:hr:type", "Heart rate sensor", SndCatHr, c[2] == 0x00 ? "Left earbud" : $"Type 0x{c[2]:X2}");
            if (await Q1([SenseGetStatus, SenseHrInfo], SenseRetStatus, ct) is { Length: >= 3 } s)
                SetInfo("snd:sense:hr:status", "Heart rate sensor status", SndCatHr, HeartRateStatusLabel(s[2]));
        }
        if (Has2(FT2.HeartRateSensorDataForWelviCantBeUsedWithLeaConnection))
            SetInfo("snd:sense:hr:lea", "Heart rate data for Welvi", SndCatHr, "Not available while connected with LE Audio");
    }

    private List<byte[]> SndSenseItems(byte[] functions)
    {
        var items = new List<byte[]>();
        foreach (var f in functions.Distinct())
        {
            if (f <= 0x08 && NcAsm != null && BuildSenseNcItem(_ncType, NcAsm) is { } nc && nc[0] == f) items.Add(nc);
            else if (f == 0x10 && Eq != null) items.Add([0x10, Eq.PresetId]);
            else if (f == 0x20 && Toggles.Find(t => t.Key is "sys:12" or "sys:2") is { } stc) items.Add([0x20, stc.Value ? On : Off]);
        }
        return items;
    }

    private async Task SndInitHrToggleAsync(byte type, string title, CancellationToken ct)
    {
        var t = SndAddToggle($"snd:sense:{type}", title, SndCatHr, on => SetSenseOnOff(type, on));
        if (await Q1([SenseGetParam, type], SenseRetParam, ct) is { Length: >= 3 } p) t.Value = p[2] == On;
        if (await Q1([SenseGetStatus, type], SenseRetStatus, ct) is { } s) SndSenseStatus(s);
    }

    private void SndSenseStatus(byte[] p)
    {
        switch (p[1])
        {
            case SenseAdaptive or SenseAdaptiveWithParam when p.Length >= 3:
                SetInfo("snd:sense:session", "Adaptive Sound Control setting", SndCatSense, p[2] == 0x00 ? "Being changed" : "Idle");
                break;
            case SenseHrSetting or SenseHrProfile when ParseStatusWithReasons(p) is { } r:
                SndSetEnabled($"snd:sense:{p[1]}", r.Enabled);
                if (!r.Enabled || Infos.Exists(i => i.Key == $"snd:sense:{p[1]}:reason"))
                    SetInfo($"snd:sense:{p[1]}:reason", p[1] == SenseHrSetting ? "Heart rate sensor availability" : "Heart rate sharing availability",
                        SndCatHr, ReasonsText(r.Enabled, r.Reasons, HeartRateReason));
                break;
            case SenseHrInfo when p.Length >= 3:
                SetInfo("snd:sense:hr:status", "Heart rate sensor status", SndCatHr, HeartRateStatusLabel(p[2]));
                break;
        }
    }

    private async Task SndInitOptAsync(CancellationToken ct)
    {
        byte nco = Has1(FT1.NcOptimizerPersonalBarometric) ? OptNcPersonalBaro : Has1(FT1.NcOptimizerPersonal) ? OptNcPersonal :
            Has1(FT1.NcOptimizerBarometric) ? OptNcBaro : (byte)0xFF;
        if (nco != 0xFF)
        {
            byte ty = nco;
            _sndOptTypes.Add(ty);
            string desc = "Tunes noise cancelling to you. Wear the headset and keep still.";
            if (await Q1([OptGetCap, ty], OptRetCap, ct) is { Length: >= 3 } cap) desc += $" Takes about {cap[2]} s.";
            Actions.Add(new ActionSetting("snd:opt:nc:start", "NC Optimizer", SndCatOpt, "Start", c => SndSend(OptimizerControl(ty, true), c))
            {
                Description = desc,
            });
            Actions.Add(new ActionSetting("snd:opt:nc:cancel", "Cancel NC Optimizer", SndCatOpt, "Cancel", c => SndSend(OptimizerControl(ty, false), c)));
            if (await Q1([OptGetStatus, ty], OptRetStatus, ct) is { } s) SndOptStatus(s);
            if (await Q1([OptGetParam, ty], OptRetParam, ct) is { } p) SndOptParam(p);
        }

        if (Has1(FT1.SoundFieldOptimization))
        {
            _sndOptTypes.Add(OptSoundField);
            var t = SndAddToggle("snd:opt:sfo", "Sound field optimization", SndCatSound, SetSoundField);
            if (await Q1([OptGetParam, OptSoundField], OptRetParam, ct) is { } p) SndOptParam(p);
            if (await Q1([OptGetStatus, OptSoundField], OptRetStatus, ct) is { } s) SndOptStatus(s);
        }

        if (Has1(FT1.TvSoundBooster))
        {
            _sndOptTypes.Add(OptTvBooster);
            SndAddToggle("snd:opt:tv", "TV Sound Booster", SndCatSound, on => { _sndTvOn = on; return SetTvBooster(on, _sndTvSync); });
            SndAddChoice("snd:opt:tv:sync", "TV Sound Booster audio sync", SndCatSound,
                Enumerable.Range(0, 6).Select(i => new Choice((byte)i, $"{i * 10} ms")).ToList(),
                v => { _sndTvSync = v; return SetTvBooster(_sndTvOn, v); });
            if (await Q1([OptGetCap, OptTvBooster], OptRetCap, ct) is { } cap && CountedList(cap, 2) is { Length: > 0 } ex &&
                ex.Any(x => x != 0x00))
                SetInfo("snd:opt:tv:excl", "TV Sound Booster can't be used with", SndCatSound,
                    string.Join(", ", ex.Where(x => x != 0x00).Select(OptExclusiveLabel)));
            if (await Q1([OptGetParam, OptTvBooster], OptRetParam, ct) is { } p) SndOptParam(p);
            if (await Q1([OptGetStatus, OptTvBooster], OptRetStatus, ct) is { } s) SndOptStatus(s);
        }
    }

    private void SndOptStatus(byte[] p)
    {
        if (p.Length < 4) return;
        bool enabled = p[2] == 0x00;
        switch (p[1])
        {
            case OptNcPersonalBaro or OptNcPersonal or OptNcBaro:
                SndSetEnabled("snd:opt:nc:start", enabled && p[3] is 0x00 or 0x11);
                SndSetEnabled("snd:opt:nc:cancel", enabled && p[3] is 0x01 or 0x02 or 0x10);
                SetInfo("snd:opt:nc:status", "NC Optimizer", SndCatOpt, enabled ? OptimizerStatusLabel(p[3]) : "Unavailable");
                break;
            case OptSoundField:
                SndSetEnabled("snd:opt:sfo", enabled);
                if (!enabled || Infos.Exists(i => i.Key == "snd:opt:sfo:status"))
                    SetInfo("snd:opt:sfo:status", "Sound field optimization", SndCatSound,
                        enabled ? "Available" : p[3] == 0x00 ? "Unavailable" : $"Unavailable while {OptExclusiveLabel(p[3])} is in use");
                break;
            case OptTvBooster:
                SndSetEnabled("snd:opt:tv", enabled);
                SndSetEnabled("snd:opt:tv:sync", enabled && p[3] == 0x00);
                break;
        }
    }

    private void SndOptParam(byte[] p)
    {
        if (p.Length < 3) return;
        switch (p[1])
        {
            case OptNcPersonalBaro or OptNcPersonal or OptNcBaro when ParseOptimizerResult(p) is { } r:
            {
                var parts = new List<string>();
                if (r.Personal is { } pers) parts.Add(pers ? "personal: measured" : "personal: not measured");
                if (r.Barometric is { } b) parts.Add($"air pressure: {BarometricLabel(b)}");
                SetInfo("snd:opt:nc:result", "NC Optimizer result", SndCatOpt, string.Join(", ", parts));
                break;
            }
            case OptSoundField:
                SndSetToggle("snd:opt:sfo", p[2] == On);
                break;
            case OptTvBooster when p.Length >= 4:
                _sndTvOn = p[2] == On;
                _sndTvSync = p[3];
                SndSetToggle("snd:opt:tv", _sndTvOn);
                SndSetChoice("snd:opt:tv:sync", p[3]);
                break;
        }
    }

    private bool HandleSoundMessage(MdrMessage msg)
    {
        if (msg.Type is not (DataType.DataMdr or DataType.ShotMdr)) return false;
        var p = msg.Payload;
        if (p.Length < 3) return false;
        try
        {
            return p[0] switch
            {
                V2Codec.EqNtfyParam => SndOnEqParam(p),
                V2Codec.EqNtfyStatus => SndOnEqStatus(p),
                V2Codec.AudNtfyParam => SndOnAudioParam(p),
                V2Codec.AudNtfyStatus => SndOnAudioStatus(p),
                V2Codec.PlayNtfyParam => SndOnPlayParam(p),
                V2Codec.PlayNtfyStatus when p[1] == PlayMode => SndDo(() => SndSetEnabled("snd:play:mode", p[2] == 0x00)),
                SarNtfyStatus => SndDo(() => SndSarStatus(p)),
                SarNtfyParam => SndOnSarParam(p),
                SenseNtfyStatus => SndDo(() => SndSenseStatus(p)),
                SenseNtfyParam => SndOnSenseParam(p),
                OptNtfyStatus => SndDo(() => SndOptStatus(p)),
                OptNtfyParam => SndDo(() => SndOptParam(p)),
                _ => false,
            };
        }
        catch (Exception ex)
        {
            Trace($"Sound: could not decode {Convert.ToHexString(p)}: {ex.Message}");
            return false;
        }
    }

    private static bool SndDo(Action a) { a(); return true; }

    private bool SndOnEqParam(byte[] p)
    {
        switch (p[1])
        {
            case V2Codec.EqPresetUlt or V2Codec.EqPresetUltB:
                if (ParsePresetUltParam(p) is { } u) { _sndUlt = u.Ult; SndSetChoice("snd:eq:ult", u.Ult); }
                return false;
            case V2Codec.EqSoundEffect:
                SndSetChoice("snd:eq:se", p[2]);
                return true;
            case V2Codec.EqCustom:
                if (ParseBandLevels(p, 2) is { } lv)
                    for (int i = 0; i < Math.Min(lv.Length, _sndCustomEq.Length); i++) { _sndCustomEq[i] = lv[i]; SndSetSlider($"snd:eq:ceq:{i}", lv[i]); }
                return true;
            case EqTurnKey:
                SetInfo("snd:eq:tk:result", "Downloaded EQ", SndCatEq, SndTurnKeyResult(p[2]));
                return true;
            case EqTurnKeyMgmt:
                SetInfo("snd:eq:tk:result", "Downloaded EQ", SndCatEq, "Delete: " + SndTurnKeyResult(p[2]));
                return true;
            case EqCseSelect:
                if (ParseCseSelectNtfy(p) is { } sel)
                {
                    if (sel.Selected != 0xFF) SndSetChoice("snd:eq:cse", sel.Selected);
                    SndCseExclusiveInfo(sel.Exclusive);
                }
                return true;
            case EqCseReset or EqCseCustom:
                if (ParseCseLevelsNtfy(p) is { } cl) SndApplyCseLevels(cl.Effect, cl.Levels);
                return true;
            case EqCseExternal:
                if (ParseCseExternalUpdate(p) is { } ext)
                {
                    if (ext.Effect != 0xFF) { SndSetChoice("snd:eq:cse", ext.Effect); SndApplyCseLevels(ext.Effect, ext.Levels); }
                    SndCseExclusiveInfo(ext.Exclusive);
                }
                return true;
            case EqUltAssign:
                if (ParseUltAssign(p) is { } ua)
                {
                    _sndUltAssign = ua;
                    foreach (var (e, en) in ua) SndSetToggle($"snd:eq:ultbtn:{e}", en);
                }
                return true;
            case EqLrBalance:
                SndApplyLrBalance(p[2]);
                return true;
            case EqLrAdjust:
                if (ParseLrAdjustParam(p) is { } adj)
                {
                    int min = Sliders.Find(s => s.Key.StartsWith("snd:eq:lradj:", StringComparison.Ordinal))?.Min ?? 0;
                    foreach (var (st, v) in adj.Entries)
                    {
                        int val = SndLrValue(v, min);
                        _sndLrValues[st] = val;
                        SndSetSlider($"snd:eq:lradj:{st}", val);
                    }
                }
                return true;
            default:
                return false;
        }
    }

    private bool SndOnEqStatus(byte[] p)
    {
        switch (p[1])
        {
            case V2Codec.EqPresetErr or V2Codec.EqPresetUltB when ParseStatusWithReasons(p) is { } r:
                SetInfo("snd:eq:err", "Equalizer availability", SndCatEq, ReasonsText(r.Enabled, r.Reasons, EqDisableReason));
                return true;
            case V2Codec.EqSoundEffect when ParseSoundEffectStatus(p) is { } st:
                SndApplySoundEffectStatus(st);
                return true;
            case V2Codec.EqCustom:
                SndSetEnabledPrefix("snd:eq:ceq:", p[2] == 0x00);
                return true;
            case EqTurnKeyMgmt:
                SetInfo("snd:eq:tk:limit", "Downloaded EQ presets", SndCatEq, p[2] == 0x00 ? "Storage full" : "Space available");
                return true;
            case EqLrBalance:
                SndSetEnabled("snd:eq:lr", p[2] == 0x00);
                return true;
            case EqLrAdjust:
                SndSetEnabledPrefix("snd:eq:lradj:", p[2] == 0x00);
                return true;
            default:
                return false;
        }
    }

    private bool SndOnAudioParam(byte[] p)
    {
        switch (p[1])
        {
            case AudListeningAssign:
                if (ParseListeningAssignParam(p) is { } items) SndApplyListenAssigned(items);
                return true;
            case AudUpmix360Opt or AudUpmix360Ht:
                if (ParseUpmix360Param(p) is { } list)
                    foreach (var (item, on) in list) SndSetToggle($"snd:aud:{p[1]}:{item}", on);
                return true;
            default:
                return false;
        }
    }

    private bool SndOnAudioStatus(byte[] p)
    {
        switch (p[1])
        {
            case AudListeningAssign:
                SndListenEnabled(p[2] == 0x00);
                return true;
            case AudUpmix360Opt or AudUpmix360Ht:
                SndUpmix360Status(p);
                return true;
            case V2Codec.AudUpscalingErr or V2Codec.AudBgmErr:
                SndAudioReasons(p);
                return false;
            default:
                return false;
        }
    }

    private bool SndOnPlayParam(byte[] p)
    {
        switch (p[1])
        {
            case V2Codec.CallVolume or V2Codec.CallVolumeMute:
                if (ParseVolumeParam(p) is { } cv) SndApplyVolume(cv);
                return true;
            case V2Codec.MusicVolumeMute:
                if (ParseVolumeParam(p) is { } mv) SndApplyVolume(mv);
                return false;
            case PlayMode:
                SndSetChoice("snd:play:mode", p[2]);
                return true;
            default:
                return false;
        }
    }

    private bool SndOnSarParam(byte[] p)
    {
        switch (p[1])
        {
            case SarGatt:
                SndSetToggle("snd:sar:gatt", p[2] == On);
                return true;
            case SarOptCompassAccel or SarOptAccel:
                SetInfo("snd:sar:cal:progress", "Sensor calibration progress", SndCatSar, CalibrationStateLabel(p[2]));
                return true;
            default:
                Trace($"SAR: unhandled notification type 0x{p[1]:X2}");
                return true;
        }
    }

    private bool SndOnSenseParam(byte[] p)
    {
        switch (p[1])
        {
            case SenseAdaptive or SenseAdaptiveWithParam:
                if (ParseSenseAdaptiveNtfy(p) is { } res)
                    SetInfo("snd:sense:result", "Adaptive Sound Control last change", SndCatSense,
                        string.Join(", ", res.Select(r => (r.Function == 0xFF ? "Request" : SenseFunctionLabel(r.Function)) + (r.Accepted ? ": accepted" : ": declined"))));
                else Trace($"Sense: malformed adaptive control notification {Convert.ToHexString(p)}");
                return true;
            case SenseHrSetting or SenseHrProfile:
                SndSetToggle($"snd:sense:{p[1]}", p[2] == On);
                return true;
            default:
                return false;
        }
    }
}
