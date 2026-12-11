using SCFlow.Protocol.Transport;
using AC = SCFlow.Protocol.Device.V2.V2AuracastCodec;
using FT2 = SCFlow.Protocol.Generated.V2.FunctionTypeTable2;

namespace SCFlow.Protocol.Device.V2;

public sealed partial class V2Headset
{
    private const string AurCat = "Auracast";
    private const string AurSourcePrefix = "aur:src:";

    private readonly object _aurLock = new();
    private readonly Dictionary<string, AC.Source> _aurSources = new();
    private AC.Source? _aurCurrent;
    private bool _aurFull;

    private async Task InitAuracastAsync(CancellationToken ct)
    {
        _aurFull = Has2(FT2.AuracastReceiverAssistant);
        bool classicOnlyVariant = Has2(FT2.AuracastReceiverAssistantCanNotBeUsedWithClassicOnly);
        if (!_aurFull && !classicOnlyVariant) return;

        if (classicOnlyVariant)
        {
            if (await Q2(AC.GetReceiverStatus(AC.ClassicOnlyStatus), AC.RetStatus, ct) is { } cs && AC.ParseStatus(cs) is { } c)
                SetInfo("aur:classic", "Auracast in Classic-only mode", AurCat,
                    c.Enabled ? "Available" : "Not available while the headset is in Classic-Bluetooth-only standby mode. " +
                                              "Set \"Bluetooth connection standby mode\" to \"LE Audio + Classic Bluetooth\" to use it.");
        }
        if (!_aurFull) return;

        if (await Q2(AC.GetReceiverStatus(), AC.RetStatus, ct) is { } st && AC.ParseStatus(st) is { } s) AurApplyStatus(s);
        if (await Q2(AC.GetReceiverParam(), AC.RetParam, ct) is { } p && AC.ParseReceiverParam(p) is { } rp) AurApplyReceiver(rp);
        SetInfo("aur:scan", "Search", AurCat, "Not searching");

        Actions.Add(new ActionSetting("aur:scan:start", "Find Auracast broadcasts", AurCat, "Search", AurStartScanAsync)
        {
            Description = "Finds nearby Auracast broadcasts. Each one appears below with a Listen button.",
        });
        Actions.Add(new ActionSetting("aur:scan:stop", "Stop searching", AurCat, "Stop",
            c => Session.SendAsync(DataType.DataMdrNo2, AC.Scan(false), c)));
        Actions.Add(new ActionSetting("aur:stop", "Stop listening", AurCat, "Stop", AurStopReceivingAsync)
        {
            Description = "Leaves the current broadcast.",
        });
        BumpLayout();
    }

    private async Task AurStartScanAsync(CancellationToken ct)
    {
        lock (_aurLock) _aurSources.Clear();
        AurRebuildSourceActions();
        await Session.SendAsync(DataType.DataMdrNo2, AC.Scan(true), ct);
    }

    private async Task AurStopReceivingAsync(CancellationToken ct)
    {
        AC.Source? cur;
        lock (_aurLock) cur = _aurCurrent;
        if (cur == null) throw new InvalidOperationException("The headset is not receiving a broadcast.");
        await Session.SendAsync(DataType.DataMdrNo2, AC.Receive(false, cur.Id), ct);
    }

    private Task AurListenAsync(AC.Source source, string password, CancellationToken ct)
    {
        SetInfo("aur:result", "Last request", AurCat, $"Joining \"{source.Label}\"…");
        return Session.SendAsync(DataType.DataMdrNo2, AC.Receive(true, source.Id, password), ct);
    }

    private bool HandleAuracastMessage(byte[] p)
    {
        if (!_aurFull || p.Length < 2) return false;
        switch (p[0], p[1])
        {
            case (AC.NtfyStatus, AC.Receiver) when AC.ParseStatus(p) is { } s:
                AurApplyStatus(s); return true;
            case (AC.NtfyParam, AC.Receiver) when AC.ParseReceiverParam(p) is { } rp:
                AurApplyReceiver(rp); return true;
            case (AC.NtfyParam, AC.Scanning) when AC.ParseScanStatus(p) is { } scan:
                bool none;
                lock (_aurLock) none = _aurSources.Count == 0;
                SetInfo("aur:scan", "Search", AurCat,
                    scan == AC.ScanTimedOut && none ? "No Auracast broadcasts found nearby" : AC.ScanStatusText(scan));
                return true;
            case (AC.NtfyExtParam, AC.Scanning) when AC.ParseFoundSource(p) is { } src:
                lock (_aurLock) _aurSources[src.Key] = src;
                AurRebuildSourceActions();
                return true;
            case (AC.NtfyParam, AC.Reception) when AC.ParseReceptionResult(p) is { } r:
                AurOnResult(r); return true;
        }
        return false;
    }

    private void AurApplyStatus(AC.ReceiverStatus s)
    {
        foreach (var a in Actions.Where(a => a.Key.StartsWith("aur:", StringComparison.Ordinal))) a.Enabled = s.Enabled;
        SetInfo("aur:status", "Auracast", AurCat, s.Enabled ? "Available" : AC.DisableReasonText(s.DisableReason));
    }

    private void AurApplyReceiver(AC.ReceiverParam rp)
    {
        lock (_aurLock) _aurCurrent = rp.Source;
        string text = rp.Receiving
            ? $"Receiving \"{rp.Source.Label}\"" + (rp.Source.Program.Length > 0 ? $" — {rp.Source.Program}" : "")
            : "Not receiving a broadcast";
        SetInfo("aur:now", "Now", AurCat, text);
    }

    private void AurOnResult(AC.ReceptionResult r)
    {
        AC.Source? src;
        lock (_aurLock) _aurSources.TryGetValue(Convert.ToHexString(r.Id), out src);
        string name = src?.Label ?? "the broadcast";
        SetInfo("aur:result", "Last request", AurCat, r.Result switch
        {
            AC.ResultStarted => $"Now receiving \"{name}\"",
            AC.ResultWrongPassword => $"Wrong password for \"{name}\". Try Listen again.",
            AC.ResultPasswordRequired => $"\"{name}\" needs a password. Try Listen again and enter it.",
            _ => AC.ResultText(r.Result),
        });
        if (r.Result is AC.ResultWrongPassword or AC.ResultPasswordRequired)
            RaisePrompt(new HeadsetPrompt("Auracast", AC.ResultText(r.Result) + $" (\"{name}\").", false, null));
    }

    private void AurRebuildSourceActions()
    {
        List<AC.Source> sources;
        lock (_aurLock) sources = _aurSources.Values.ToList();
        Actions.RemoveAll(a => a.Key.StartsWith(AurSourcePrefix, StringComparison.Ordinal));
        foreach (var src in sources)
        {
            ActionSetting action = null!;
            action = new ActionSetting(AurSourcePrefix + src.Key, src.Label, AurCat, "Listen",
                c => AurListenAsync(src, action.Input, c))
            {
                Description = (src.Program.Length > 0 ? src.Program + ". " : "") +
                              (src.NeedsPassword ? "Password protected." : "Open broadcast."),
                InputPrompt = src.NeedsPassword ? $"Password for \"{src.Label}\":" : null,
                InputIsSecret = true,
            };
            Actions.Add(action);
        }
        BumpLayout();
        RaiseChanged("aur:sources");
    }
}
