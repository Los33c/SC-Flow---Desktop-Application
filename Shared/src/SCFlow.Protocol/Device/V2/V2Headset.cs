using SCFlow.Protocol.Transport;
using static SCFlow.Protocol.Device.V2.V2Codec;
using FT1 = SCFlow.Protocol.Generated.V2.FunctionTypeTable1;
using FT2 = SCFlow.Protocol.Generated.V2.FunctionTypeTable2;

namespace SCFlow.Protocol.Device.V2;

public sealed partial class V2Headset(MdrSession session) : Headset(session)
{
    public override ProtocolGeneration Generation => ProtocolGeneration.V2;

    private readonly HashSet<byte> _fn1 = new();
    private readonly HashSet<byte> _fn2 = new();
    private byte _ncType, _eqType = 0xFF, _volumeType, _playType;
    private bool _hasEbb;
    private readonly List<byte> _batteryTypes = new();

    public bool Has1(FT1 f) => _fn1.Contains((byte)f);
    public bool Has2(FT2 f) => _fn2.Contains((byte)f);

    public override async Task InitializeAsync(CancellationToken ct = default)
    {
        var proto = await Q1([0x00, 0x00], 0x01, ct) ?? throw new IOException("Headset did not answer the protocol handshake.");
        var pr = new PayloadReader(proto, 2);
        uint version = pr.U32();
        bool table1List = proto.Length < 7 || proto[6] == 0x00;
        bool table2List = proto.Length >= 8 && proto[7] == 0x00;
        Trace($"Protocol v2, version 0x{version:X8}, support lists: T1={table1List} T2={table2List}");

        string uniqueId = "";
        if (await Q1([0x02, 0x00], 0x03, ct) is { } cap && cap.Length >= 4)
        {
            var r = new PayloadReader(cap, 3);
            uniqueId = r.Str();
        }

        string model = await DeviceString(0x01, ct), fw = await DeviceString(0x02, ct);
        byte series = 0, color = 0;
        if (await Q1([0x04, 0x03], 0x05, ct) is { Length: >= 4 } sc) { series = sc[2]; color = sc[3]; }
        Info = new DeviceInfo(ProtocolGeneration.V2, version, model, fw, series, color, uniqueId);
        RaiseChanged(nameof(Info));

        if (table1List && await Q1([0x06, 0x00], 0x07, ct) is { } l1) ReadFunctions(l1, 1, _fn1);
        if (table2List && await Q2([0x06, 0x00], 0x07, ct) is { } l2) ReadFunctions(l2, 2, _fn2);
        RaiseChanged(nameof(SupportedFunctions));

        await Guard("battery", () => InitBatteryAsync(ct));
        await Guard("noise cancelling", () => InitNcAsmAsync(ct));
        await Guard("equalizer", () => InitEqAsync(ct));
        await Guard("audio", () => InitAudioAsync(ct));
        await Guard("playback", () => InitPlaybackAsync(ct));
        await Guard("general settings", () => InitGeneralSettingsAsync(ct));
        await Guard("system", () => InitSystemAsync(ct));
        await Guard("power", () => InitPowerAsync(ct));
        await Guard("table 2", () => InitTable2Async(ct));
        await Guard("NC/ambient button", () => InitNcKeyAsync(ct));
        await Guard("sound extras", () => InitSoundAsync(ct));
        await Guard("platform", () => InitPlatformAsync(ct));
        await Guard("table 2 extras", () => InitTable2ExtrasAsync(ct));
        await Guard("firmware update", () => InitFirmwareAsync(ct));
        Trace("Initialization complete");
        RaiseChanged("All");
    }

    private async Task Guard(string what, Func<Task> action)
    {
        try { await action().ConfigureAwait(false); }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex) { Trace($"Skipping {what}: {ex.Message}"); }
    }

    private async Task<string> DeviceString(byte type, CancellationToken ct)
    {
        if (await Q1([0x04, type], 0x05, ct) is { Length: >= 3 } p)
            return new PayloadReader(p, 2).Str();
        return "";
    }

    private void ReadFunctions(byte[] p, int table, HashSet<byte> set)
    {
        int n = p.Length > 2 ? p[2] : 0;
        for (int i = 0; i < n && 3 + i * 2 < p.Length; i++)
        {
            byte f = p[3 + i * 2];
            set.Add(f);
            string name = table == 1 ? Enum.GetName((FT1)f) ?? $"0x{f:X2}" : Enum.GetName((FT2)f) ?? $"0x{f:X2}";
            SupportedFunctions.Add((table, f, name));
        }
    }

    public override async Task RefreshAsync(CancellationToken ct = default)
    {
        await Guard("battery", () => RefreshBatteryAsync(ct));
        if (_ncType != 0) await Guard("nc", () => RefreshNcAsmAsync(ct));
        if (_volumeType != 0 && await Q1([PlayGetParam, _volumeType], PlayRetParam, ct) is { Length: >= 3 } v)
            ApplyVolume(v);
    }

    private async Task InitNcAsmAsync(CancellationToken ct)
    {
        foreach (var (fn, type) in NcAsmFunctionMap)
        {
            if (!_fn1.Contains(fn)) continue;
            _ncType = type;
            var cap = await Q1([NcGetCap, type], NcRetCap, ct);
            NcAsmCapability = cap != null ? ParseNcAsmCapability(type, cap) : ParseNcAsmCapability(type, []);
            break;
        }
        if (_ncType == 0) return;
        await RefreshNcAsmAsync(ct);
    }

    private async Task RefreshNcAsmAsync(CancellationToken ct)
    {
        if (await Q1(GetNcAsmParam(_ncType), NcRetParam, ct) is { } p && ParseNcAsmParam(p) is { } s)
        {
            NcAsm = s;
            RaiseChanged(nameof(NcAsm));
        }
    }

    public override async Task SetNcAsmAsync(NcAsmState state, bool committed = true, CancellationToken ct = default)
    {
        if (_ncType == 0) throw new NotSupportedException("This headset has no noise cancelling control.");
        await Session.SendAsync(DataType.DataMdr, SetNcAsmParam(_ncType, state, committed), ct);
        NcAsm = state with { Enabled = state.Mode != NcAsmModeKind.Off };
        RaiseChanged(nameof(NcAsm));
    }

    private async Task InitEqAsync(CancellationToken ct)
    {
        foreach (var (fn, type) in EqFunctionMap)
            if (_fn1.Contains(fn)) { _eqType = type; break; }
        _hasEbb = Has1(FT1.Ebb);

        int bandCount = 0, steps = 0;
        var presets = new List<EqPreset>();
        List<EqBand> bands = new();
        int? ebbMin = null, ebbMax = null;

        if (_eqType != 0xFF && await Q1(GetEqCapability(_eqType), EqRetCap, ct) is { } cap)
        {
            (bandCount, steps, presets) = ParseEqPresetCapability(cap);
            if (await Q1([EqGetExt, _eqType], EqRetExt, ct) is { } ext)
                bands = ParseEqExtendedInfo(ext);
        }
        if (_hasEbb && await Q1(GetEqCapability(EqEbb), EqRetCap, ct) is { Length: >= 4 } ebb)
            (ebbMin, ebbMax) = ParseEbbCapability(ebb);

        if (_eqType == 0xFF && !_hasEbb) return;
        while (bands.Count < bandCount) bands.Add(new EqBand(DefaultBandLabel(bands.Count, bandCount), false));
        EqCapability = new EqCapability(_eqType, bandCount, steps, presets, bands, ebbMin, ebbMax);
        await RefreshEqAsync(ct);
    }

    private static string DefaultBandLabel(int i, int count) => count switch
    {
        5 => new[] { "400", "1k", "2.5k", "6.3k", "16k" }[i],
        6 => new[] { "Clear Bass", "400", "1k", "2.5k", "6.3k", "16k" }[i],
        10 => new[] { "31", "63", "125", "250", "500", "1k", "2k", "4k", "8k", "16k" }[i],
        _ => $"Band {i + 1}",
    };

    private async Task RefreshEqAsync(CancellationToken ct)
    {
        byte preset = 0; int[] levels = []; int? ebb = null;
        if (_eqType != 0xFF && await Q1(GetEqParam(_eqType), EqRetParam, ct) is { } p && ParseEqPresetParam(p) is { } pp)
            (preset, levels) = pp;
        if (_hasEbb && await Q1(GetEqParam(EqEbb), EqRetParam, ct) is { Length: >= 3 } e)
            ebb = (sbyte)e[2];
        Eq = new EqState(preset, levels, ebb);
        RaiseChanged(nameof(Eq));
    }

    public override async Task SetEqPresetAsync(byte presetId, CancellationToken ct = default)
    {
        await Session.SendAsync(DataType.DataMdr, SetEqPreset(_eqType, presetId, null, _sndUlt), ct);
        if (await Q1(GetEqParam(_eqType), EqRetParam, ct) is { } p && ParseEqPresetParam(p) is { } pp)
            Eq = (Eq ?? new EqState(0, [], null)) with { PresetId = pp.Preset, BandLevels = pp.Levels };
        RaiseChanged(nameof(Eq));
    }

    public override async Task SetEqBandsAsync(IReadOnlyList<int> levels, CancellationToken ct = default)
    {
        byte preset = Eq?.PresetId ?? 0xA0;
        if (preset == 0x00) preset = 0xA0;
        await Session.SendAsync(DataType.DataMdr, SetEqPreset(_eqType, preset, levels, _sndUlt), ct);
        Eq = (Eq ?? new EqState(preset, levels, null)) with { PresetId = preset, BandLevels = levels.ToArray() };
        RaiseChanged(nameof(Eq));
    }

    public override async Task SetClearBassAsync(int level, CancellationToken ct = default)
    {
        await Session.SendAsync(DataType.DataMdr, SetEbb(level), ct);
        Eq = (Eq ?? new EqState(0, [], level)) with { ClearBass = level };
        RaiseChanged(nameof(Eq));
    }

    private async Task InitAudioAsync(CancellationToken ct)
    {
        const string cat = "Sound";
        if (Has1(FT1.UpscalingAutoOff) || Has1(FT1.UpscalingAutoOffWithStatusDisableReason))
        {
            byte t = Has1(FT1.UpscalingAutoOffWithStatusDisableReason) ? AudUpscalingErr : AudUpscaling;
            string name = "DSEE";
            if (await Q1(GetAudioCapability(t), AudRetCap, ct) is { Length: >= 3 } c)
                name = c[2] switch { 0 => "DSEE HX", 1 => "DSEE", 2 => "DSEE Extreme (HX AI)", 3 => "DSEE Ultimate", _ => "DSEE" };
            await AddAudioToggle($"aud:{t}", name + " (upscaling)", cat, t, onByte: 0x01, offByte: 0x00, ct);
        }
        if (Has1(FT1.ConnectionModeSoundQualityConnectionQuality) || Has1(FT1.ConnectionModeSoundQualitySoundWithLdacStatusQualityConnectionQuality))
        {
            byte t = Has1(FT1.ConnectionModeSoundQualitySoundWithLdacStatusQualityConnectionQuality) ? AudConnectionModeLdac : AudConnectionMode;
            await AddAudioChoice($"aud:{t}", "Bluetooth connection quality", cat, t,
                [new(0x00, "Prioritize sound quality"), new(0x01, "Prioritize stable connection")], ct);
            if (t == AudConnectionModeLdac && await Q1([AudGetStatus, t], AudRetStatus, ct) is { } s) ApplyLdacStatus(s);
        }
        if (Has1(FT1.ConnectionModeClassicAudioLeAudio))
        {
            var opts = new List<Choice>();
            if (await Q1(GetAudioCapability(AudClassicLe), AudRetCap, ct) is { Length: >= 3 } c)
                for (int i = 0; i < c[2] && 3 + i < c.Length; i++)
                    opts.Add(new Choice(c[3 + i], c[3 + i] switch { 0 => "Prioritize sound quality", 1 => "Prioritize stable connection", 2 => "Low latency (beta)", _ => $"Mode {c[3 + i]}" }));
            if (opts.Count == 0) opts = [new(0, "Prioritize sound quality"), new(1, "Prioritize stable connection")];
            var choice = new ChoiceSetting($"aud:{AudClassicLe}", "Connection mode (Classic / LE Audio)", cat, opts,
                (v, c) => Session.SendAsync(DataType.DataMdr, [AudSetParam, AudClassicLe, v, 0x00], c));
            if (await Q1(GetAudioParam(AudClassicLe), AudRetParam, ct) is { Length: >= 3 } p) choice.Value = p[2];
            Choices.Add(choice);
        }
        if (Has1(FT1.BgmModeSmallMiddleLarge) || Has1(FT1.BgmModeSmallMiddleLargeAndErrorcode))
        {
            byte t = Has1(FT1.BgmModeSmallMiddleLargeAndErrorcode) ? AudBgmErr : AudBgm;
            byte room = 0;
            var choice = new ChoiceSetting($"aud:{t}", "Background music (BGM) effect", cat,
                [new(0xFF, "Off"), new(0x00, "My room"), new(0x01, "Living room"), new(0x02, "Cafe")],
                (v, c) => Session.SendAsync(DataType.DataMdr, v == 0xFF ? [AudSetParam, t, 0x01, room] : [AudSetParam, t, 0x00, v], c));
            if (await Q1(GetAudioParam(t), AudRetParam, ct) is { Length: >= 4 } p) { room = p[3]; choice.Value = p[2] == 0x00 ? p[3] : (byte)0xFF; }
            Choices.Add(choice);
        }
        if (Has1(FT1.UpmixCinema))
            await AddAudioToggle($"aud:{AudUpmixCinema}", "Cinema upmix", cat, AudUpmixCinema, 0x00, 0x01, ct);
        if (Has1(FT1.UpmixSeries))
        {
            var opts = new List<Choice> { new(0x00, "Off") };
            if (await Q1(GetAudioCapability(AudUpmixSeries), AudRetCap, ct) is { Length: >= 3 } c)
                for (int i = 0; i < c[2] && 3 + i < c.Length; i++)
                    if (c[3 + i] != 0) opts.Add(new Choice(c[3 + i], c[3 + i] switch { 1 => "Cinema", 2 => "Game", 3 => "Music", _ => $"Upmix {c[3 + i]}" }));
            var choice = new ChoiceSetting($"aud:{AudUpmixSeries}", "Listening mode upmix", cat, opts,
                (v, c) => Session.SendAsync(DataType.DataMdr, [AudSetParam, AudUpmixSeries, v], c));
            if (await Q1(GetAudioParam(AudUpmixSeries), AudRetParam, ct) is { Length: >= 3 } p) choice.Value = p[2];
            Choices.Add(choice);
        }
        if (Has1(FT1.VoiceContents))
            await AddAudioToggle($"aud:{AudVoiceContents}", "Voice contents (speech enhancement)", cat, AudVoiceContents, 0x00, 0x01, ct);
        if (Has1(FT1.SoundLeakageReduction))
            await AddAudioToggle($"aud:{AudSoundLeakage}", "Sound leakage reduction", cat, AudSoundLeakage, 0x00, 0x01, ct);
    }

    private async Task AddAudioToggle(string key, string title, string cat, byte type, byte onByte, byte offByte, CancellationToken ct)
    {
        var t = new ToggleSetting(key, title, cat,
            (on, c) => Session.SendAsync(DataType.DataMdr, [AudSetParam, type, on ? onByte : offByte], c));
        if (await Q1(GetAudioParam(type), AudRetParam, ct) is { Length: >= 3 } p) t.Value = p[2] == onByte;
        if (await Q1([AudGetStatus, type], AudRetStatus, ct) is { Length: >= 3 } s) t.Enabled = s[2] == 0x00;
        Toggles.Add(t);
    }

    private void ApplyLdacStatus(byte[] p)
    {
        if (ParseLdacStatus(p) is not { } s) return;
        UpdateEnabled($"aud:{AudConnectionModeLdac}", s.SettingEnabled);
        SetInfo("aud:ldac", "LDAC", "Sound", s.LdacOn ? "On" : "Off");
    }

    private async Task AddAudioChoice(string key, string title, string cat, byte type, IReadOnlyList<Choice> opts, CancellationToken ct)
    {
        var c = new ChoiceSetting(key, title, cat, opts,
            (v, token) => Session.SendAsync(DataType.DataMdr, [AudSetParam, type, v], token));
        if (await Q1(GetAudioParam(type), AudRetParam, ct) is { Length: >= 3 } p) c.Value = p[2];
        Choices.Add(c);
    }

    private async Task InitPlaybackAsync(CancellationToken ct)
    {
        byte capType = 0;
        if (Has1(FT1.PlaybackControllerWithCallVolumeAdjustment) || Has1(FT1.PlaybackControllerWithCallVolumeAdjustmentAndMute)) capType = PlayCtlCallVol;
        else if (Has1(FT1.PlaybackControllerWithCallVolumeAdjustmentAndFunctionChange)) capType = PlayCtlCallVolFn;
        else if (Has1(FT1.PlaybackControllerWithFunctionChange)) capType = PlayCtlFn;
        if (capType == 0) return;
        _playType = capType;

        int max = 30;
        if (await Q1([PlayGetCap, capType], PlayRetCap, ct) is { Length: >= 3 } c && c[2] > 1)
            max = c[2] - 1;
        _volumeType = Has1(FT1.PlaybackControllerWithCallVolumeAdjustmentAndMute) ? MusicVolumeMute : MusicVolume;
        Volume = new VolumeInfo(0, max);
        if (await Q1([PlayGetParam, _volumeType], PlayRetParam, ct) is { Length: >= 3 } v) ApplyVolume(v);
        await RefreshPlaybackAsync(ct);
    }

    private void ApplyVolume(byte[] p)
    {
        Volume = new VolumeInfo(p[2], Volume?.Max ?? 30);
        RaiseChanged(nameof(Volume));
    }

    private async Task RefreshPlaybackAsync(CancellationToken ct)
    {
        string status = "";
        if (await Q1([PlayGetStatus, _playType], PlayRetStatus, ct) is { Length: >= 4 } s)
            status = s[3] switch { 1 => "Playing", 2 => "Paused", 3 => "Stopped", _ => "" };
        var (track, album, artist) = await Q1([PlayGetParam, _playType], PlayRetParam, ct) is { } p && ParseTrackInfo(p) is { } ti ? ti : ("", "", "");
        Playback = new PlaybackInfo(status, track, album, artist);
        RaiseChanged(nameof(Playback));
    }

    public override async Task SetVolumeAsync(int volume, CancellationToken ct = default)
    {
        if (_volumeType == 0) throw new NotSupportedException("This headset has no volume control.");
        await Session.SendAsync(DataType.DataMdr, SetVolume(_volumeType, volume), ct);
        Volume = new VolumeInfo(volume, Volume?.Max ?? 30);
        RaiseChanged(nameof(Volume));
    }

    public override Task SendPlaybackAsync(PlaybackCommand command, CancellationToken ct = default)
    {
        if (_playType == 0) throw new NotSupportedException("This headset has no playback control.");
        return Session.SendAsync(DataType.DataMdr, PlaybackControl(_playType, (byte)command), ct);
    }

    private async Task InitGeneralSettingsAsync(CancellationToken ct)
    {
        foreach (var t in new byte[] { 0xD1, 0xD2, 0xD3, 0xD4 })
        {
            if (!_fn1.Contains(t)) continue;
            if (await Q1(GetGeneralSettingCapability(t), GsRetCap, ct) is not { } cap) continue;
            var gs = ParseGeneralSettingCapability(cap);
            if (await Q1([GsGetStatus, t], GsRetStatus, ct) is { Length: >= 3 } st) gs = gs with { Enabled = st[2] == 0x00 };
            if (await Q1([GsGetParam, t], GsRetParam, ct) is { } p && ParseGeneralSettingParam(p) is { } v) gs = gs with { Value = v.Value };
            GeneralSettings.Add(gs);
        }
    }

    public override async Task SetGeneralSettingAsync(GeneralSetting setting, int value, CancellationToken ct = default)
    {
        await Session.SendAsync(DataType.DataMdr, SetGeneralSetting(setting.InquiredType, setting.Kind, value), ct);
        int i = GeneralSettings.FindIndex(g => g.InquiredType == setting.InquiredType);
        if (i >= 0) GeneralSettings[i] = GeneralSettings[i] with { Value = value };
        RaiseChanged(nameof(GeneralSettings));
    }

    protected override void OnMessage(MdrMessage msg)
    {
        if (HandleFirmwareMessage(msg) || HandleTable2ExtrasMessage(msg) || HandlePlatformMessage(msg) || HandleSoundMessage(msg) || HandleNcKeyMessage(msg)) return;
        var p = msg.Payload;
        if (p.Length < 2) return;
        if (msg.Type == DataType.DataMdrNo2 || msg.Type == DataType.ShotMdrNo2) { OnTable2(p); return; }

        switch (p[0])
        {
            case NcNtfyParam when ParseNcAsmParam(p) is { } s:
                NcAsm = s; RaiseChanged(nameof(NcAsm)); break;
            case EqNtfyParam when p[1] == EqEbb && p.Length >= 3:
                Eq = (Eq ?? new EqState(0, [], null)) with { ClearBass = (sbyte)p[2] }; RaiseChanged(nameof(Eq)); break;
            case EqNtfyParam when ParseEqPresetParam(p) is { } eq:
                Eq = (Eq ?? new EqState(0, [], null)) with { PresetId = eq.Preset, BandLevels = eq.Levels }; RaiseChanged(nameof(Eq)); break;
            case PlayNtfyParam when (p[1] == MusicVolume || p[1] == MusicVolumeMute) && p.Length >= 3:
                ApplyVolume(p); break;
            case PlayNtfyParam when p[1] == _playType && ParseTrackInfo(p) is { } ti:
                Playback = (Playback ?? new PlaybackInfo("", "", "", "")) with { Track = ti.Track, Album = ti.Album, Artist = ti.Artist };
                RaiseChanged(nameof(Playback)); break;
            case PlayNtfyStatus when p[1] == _playType && p.Length >= 4:
                Playback = (Playback ?? new PlaybackInfo("", "", "", "")) with { Status = p[3] switch { 1 => "Playing", 2 => "Paused", 3 => "Stopped", _ => "" } };
                RaiseChanged(nameof(Playback)); break;
            case GsNtfyParam when ParseGeneralSettingParam(p) is { } gs:
            {
                int i = GeneralSettings.FindIndex(g => g.InquiredType == gs.Type);
                if (i >= 0) { GeneralSettings[i] = GeneralSettings[i] with { Value = gs.Value }; RaiseChanged(nameof(GeneralSettings)); }
                break;
            }
            case GsNtfyStatus when p.Length >= 3:
            {
                int i = GeneralSettings.FindIndex(g => g.InquiredType == p[1]);
                if (i >= 0) { GeneralSettings[i] = GeneralSettings[i] with { Enabled = p[2] == 0x00 }; RaiseChanged(nameof(GeneralSettings)); }
                break;
            }
            case AudNtfyParam when p.Length >= 3:
                UpdateSetting($"aud:{p[1]}", p); break;
            case AudNtfyStatus when p.Length >= 3:
                UpdateEnabled($"aud:{p[1]}", p[2] == 0x00);
                ApplyLdacStatus(p); break;
            default:
                OnTable1Other(p); break;
        }
    }

    private void UpdateSetting(string key, byte[] p)
    {
        if (Toggles.Find(t => t.Key == key) is { } t)
        {
            t.Value = key == $"aud:{AudUpscaling}" || key == $"aud:{AudUpscalingErr}" ? p[2] == 0x01 : p[2] == 0x00;
            RaiseChanged(key);
        }
        else if (Choices.Find(c => c.Key == key) is { } c)
        {
            c.Value = key == $"aud:{AudBgm}" || key == $"aud:{AudBgmErr}" ? (p.Length >= 4 && p[2] == 0x00 ? p[3] : (byte)0xFF) : p[2];
            RaiseChanged(key);
        }
    }

    private void UpdateEnabled(string key, bool enabled)
    {
        if (Toggles.Find(t => t.Key == key) is { } t) { t.Enabled = enabled; RaiseChanged(key); }
        else if (Choices.Find(c => c.Key == key) is { } c) { c.Enabled = enabled; RaiseChanged(key); }
    }

    partial void OnTable1OtherCore(byte[] p, ref bool handled);
    partial void OnTable2Core(byte[] p, ref bool handled);

    private void OnTable1Other(byte[] p) { bool h = false; OnTable1OtherCore(p, ref h); }
    private void OnTable2(byte[] p) { bool h = false; OnTable2Core(p, ref h); }
}
