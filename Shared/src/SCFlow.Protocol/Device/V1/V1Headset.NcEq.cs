using SCFlow.Protocol.Device.V2;
using SCFlow.Protocol.Transport;
using static SCFlow.Protocol.Device.V1.V1Codec;
using FT = SCFlow.Protocol.Generated.V1.Table1.FunctionType;

namespace SCFlow.Protocol.Device.V1;

public sealed partial class V1Headset
{
    private NcAsmCaps? _nc;
    private byte _eqType;
    private bool _hasEbb;

    private async Task InitNcAsmAsync(CancellationToken ct)
    {
        byte type = Has(FT.NoiseCancellingAndAmbientSoundMode) ? NcAndAsm
                  : Has(FT.NoiseCancelling) ? NcOnly
                  : Has(FT.AmbientSoundMode) ? AsmOnly : (byte)0;
        if (type == 0) return;
        var cap = await Q1([0x60, type], 0x61, ct);
        _nc = cap is { Length: >= 3 } && cap[1] == type ? ParseNcAsmCaps(cap) : ParseNcAsmCaps([0x61, type]);
        NcAsmCapability = ToCapability(_nc);
        await RefreshNcAsmAsync(ct);
    }

    private async Task RefreshNcAsmAsync(CancellationToken ct)
    {
        if (_nc == null) return;
        if (await Q1([0x66, _nc.Type], 0x67, ct) is { } p && ParseNcAsmParam(p) is { } s)
        {
            NcAsm = s;
            RaiseChanged(nameof(NcAsm));
        }
    }

    public override async Task SetNcAsmAsync(NcAsmState state, bool committed = true, CancellationToken ct = default)
    {
        if (_nc == null) throw new NotSupportedException("This headset has no noise cancelling control.");
        await Session.SendAsync(DataType.DataMdr, SetNcAsmParam(_nc, state, committed), ct);
        NcAsm = state with { Enabled = state.Mode != NcAsmModeKind.Off };
        RaiseChanged(nameof(NcAsm));
    }

    private async Task InitEqAsync(CancellationToken ct)
    {
        _eqType = Has(FT.PresetEq) ? EqPresetType : Has(FT.PresetEqNoncustomizable) ? EqNonCustomType : (byte)0;
        _hasEbb = Has(FT.Ebb);
        if (_eqType == 0 && !_hasEbb) return;

        int bandCount = 0, steps = 0;
        var presets = new List<EqPreset>();
        var bands = new List<EqBand>();
        int? ebbMin = null, ebbMax = null;
        if (_eqType != 0 && await Q1(GetEqCapability(_eqType), 0x51, ct) is { Length: >= 5 } cap)
        {
            (bandCount, steps, presets) = ParseEqCapability(cap);
            if (await Q1([0x5A, _eqType], 0x5B, ct) is { Length: >= 3 } ext)
            {
                bands = V2Codec.ParseEqExtendedInfo(ext);
                if (bands.Count != bandCount) bands.Clear();
            }
        }
        if (_hasEbb && await Q1(GetEqCapability(EqEbbType), 0x51, ct) is { Length: >= 4 } ebb)
        {
            ebbMin = Math.Max((int)(sbyte)ebb[2], -127);
            ebbMax = (sbyte)ebb[3];
        }
        while (bands.Count < bandCount) bands.Add(new EqBand(DefaultBandLabel(bands.Count, bandCount), bandCount == 6 && bands.Count == 0));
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
        if (_eqType != 0 && await Q1([0x56, _eqType], 0x57, ct) is { } p && ParseEqParam(p) is { } pp)
            (preset, levels) = pp;
        if (_hasEbb && await Q1([0x56, EqEbbType], 0x57, ct) is { Length: >= 3 } e && e[1] == EqEbbType)
            ebb = (sbyte)e[2];
        Eq = new EqState(preset, levels, ebb);
        RaiseChanged(nameof(Eq));
    }

    public override async Task SetEqPresetAsync(byte presetId, CancellationToken ct = default)
    {
        if (_eqType == 0) throw new NotSupportedException("This headset has no equalizer presets.");
        await Session.SendAsync(DataType.DataMdr, SetEqPreset(_eqType, presetId), ct);
        if (await Q1([0x56, _eqType], 0x57, ct) is { } p && ParseEqParam(p) is { } pp)
            Eq = (Eq ?? new EqState(0, [], null)) with { PresetId = pp.Preset, BandLevels = pp.Levels };
        else
            Eq = (Eq ?? new EqState(0, [], null)) with { PresetId = presetId };
        RaiseChanged(nameof(Eq));
    }

    public override async Task SetEqBandsAsync(IReadOnlyList<int> levels, CancellationToken ct = default)
    {
        if (_eqType != EqPresetType) throw new NotSupportedException("This headset's equalizer can't be customized.");
        await Session.SendAsync(DataType.DataMdr, SetEqBands(levels), ct);
        Eq = (Eq ?? new EqState(0xA0, levels, null)) with { BandLevels = levels.ToArray() };
        RaiseChanged(nameof(Eq));
    }

    public override async Task SetClearBassAsync(int level, CancellationToken ct = default)
    {
        if (!_hasEbb) throw new NotSupportedException("This headset has no bass boost control.");
        await Session.SendAsync(DataType.DataMdr, SetEbb(level), ct);
        Eq = (Eq ?? new EqState(0, [], level)) with { ClearBass = level };
        RaiseChanged(nameof(Eq));
    }

    partial void OnNcEqMessageCore(byte[] p)
    {
        switch (p[0])
        {
            case 0x69 when _nc != null && p[1] == _nc.Type && ParseNcAsmParam(p) is { } s:
                NcAsm = s; RaiseChanged(nameof(NcAsm)); break;
            case 0x59 when p[1] == EqEbbType && p.Length >= 3:
                Eq = (Eq ?? new EqState(0, [], null)) with { ClearBass = (sbyte)p[2] }; RaiseChanged(nameof(Eq)); break;
            case 0x59 when ParseEqParam(p) is { } eq:
                Eq = (Eq ?? new EqState(0, [], null)) with { PresetId = eq.Preset, BandLevels = eq.Levels.Length > 0 ? eq.Levels : Eq?.BandLevels ?? [] };
                RaiseChanged(nameof(Eq)); break;
        }
    }
}
