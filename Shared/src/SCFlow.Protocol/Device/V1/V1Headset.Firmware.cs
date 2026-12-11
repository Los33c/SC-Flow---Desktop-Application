using System.Text;
using SCFlow.Protocol.Transport;
using SCFlow.Protocol.Update;
using SCFlow.Protocol.Update.Airoha;
using SCFlow.Protocol.Update.Gaia;
using FT = SCFlow.Protocol.Generated.V1.Table1.FunctionType;

namespace SCFlow.Protocol.Device.V1;

public sealed partial class V1Headset
{
    private const string FwCat = "Firmware update";
    private const byte UpdtSetStatus = 0x34, UpdtGetParam = 0x36, UpdtRetParam = 0x37;
    private const byte FwModeType = 0x01, FwCategory = 0x02, FwService = 0x03, FwNation = 0x04, FwSerial = 0x06,
        FwBatteryThreshold = 0x08, FwMethod = 0x09, FwInterruptThreshold = 0x0A;

    private FirmwareQuery? _fwQuery;
    private FirmwareOffer? _fwOffer;
    private byte _fwMethod;
    private int _fwBatteryThreshold, _fwInterruptThreshold;
    private CancellationTokenSource? _fwCts;
    private int _fwBusy;

    internal static TimeSpan FwReopenPause = TimeSpan.FromSeconds(1);

    private bool FwIsGaia => (_fwMethod & 0xF0) == 0x10;
    private bool FwIsMtk => (_fwMethod & 0xF0) == 0x20;
    private bool FwIsPair => (_fwMethod & 0x02) != 0 || Battery is { Left: not null } or { Right: not null };
    private bool FwBackground => (_fwMethod & 0x04) != 0;

    private async Task InitFirmwareAsync(CancellationToken ct)
    {
        if (!Has(FT.FwUpdate) || Info is not { } info) return;
        string? cat = await FwFieldAsync(FwCategory, ct), svc = await FwFieldAsync(FwService, ct);
        if (string.IsNullOrEmpty(cat) || string.IsNullOrEmpty(svc)) { Trace("Firmware update: no update identifiers"); return; }
        _fwQuery = new FirmwareQuery(info.ModelName, info.FirmwareVersion, cat, svc,
            await FwFieldAsync(FwSerial, ct) ?? "", await FwFieldAsync(FwNation, ct) ?? "");
        _fwMethod = info.ProtocolVersion >= 0x4000
            ? await FwByteAsync(FwMethod, ct) ?? 0
            : (byte)(0x11 | (info.ModelName is "WF-1000X" or "WF-SP700N" ? 0x02 : 0));
        _fwBatteryThreshold = await FwByteAsync(FwBatteryThreshold, ct) ?? 0;
        _fwInterruptThreshold = await FwByteAsync(FwInterruptThreshold, ct) ?? 0;
        Trace($"Firmware update: method 0x{_fwMethod:X2} ({(FwIsGaia ? "Qualcomm GAIA" : FwIsMtk ? "MediaTek RACE" : "unknown")}" +
              $"{(FwIsPair ? ", left/right pair" : "")}{(FwBackground ? ", background transfer" : "")})");
        SetInfo("fw:status", "Status", FwCat, "Not checked");
        Actions.Add(new ActionSetting("fw:check", "Check for firmware update", FwCat, "Check now", FwCheckAsync)
        {
            Description = "Asks Sony's server if newer firmware exists. Only the model is sent.",
        });
        BumpLayout();
    }

    private async Task<string?> FwFieldAsync(byte type, CancellationToken ct)
    {
        if (await Q1([UpdtGetParam, type], UpdtRetParam, ct) is not { Length: >= 3 } p) return null;
        int n = Math.Min(p[2], p.Length - 3);
        return Encoding.ASCII.GetString(p, 3, n);
    }

    private async Task<byte?> FwByteAsync(byte type, CancellationToken ct) =>
        await Q1([UpdtGetParam, type], UpdtRetParam, ct) is { Length: >= 3 } p ? p[2] : null;

    private string? FwUnsupportedReason() =>
        AuxChannelFactory == null ? "the headset's update channel is not available in this app"
        : !FwIsGaia && !FwIsMtk ? $"the headset reports an update method SC Flow does not know (0x{_fwMethod:X2})"
        : null;

    private async Task FwCheckAsync(CancellationToken ct)
    {
        if (_fwQuery is not { } q) return;
        SetInfo("fw:status", "Status", FwCat, "Checking…");
        try
        {
            var (offer, text) = await FirmwareChecker.CheckAsync(FirmwareSource, q, ct);
            _fwOffer = offer;
            SetInfo("fw:status", "Status", FwCat, text);
            if (offer == null) return;
            if (offer.Description.Length > 0) SetInfo("fw:notes", "What's new", FwCat, offer.Description);
            Actions.RemoveAll(a => a.Key is "fw:install" or "fw:cancel");
            if (FwUnsupportedReason() is { } why)
            {
                SetInfo("fw:how", "How to install", FwCat, $"SC Flow can't install this update: {why}. Use Sony's Sound Connect app on a phone.");
            }
            else
            {
                Actions.Add(new ActionSetting("fw:install", $"Install firmware {offer.Version}", FwCat, "Install", FwInstallAsync)
                {
                    Description = "Downloads and installs the update. Keep the headset on and nearby until it restarts.",
                    ConfirmText = $"Install firmware {offer.Version} on the headset?\n\n" +
                                  (_fwBatteryThreshold > 0 ? $"The battery must be at least {_fwBatteryThreshold}%. " : "") +
                                  "Keep the headset on and near this PC. Do not switch it off while the update installs: an interrupted " +
                                  "installation can leave the headset unusable.\n\n" +
                                  "SC Flow's installer for this kind of headset follows Sony's app step by step and passes its tests against " +
                                  "a simulated headset, but it has NOT yet been confirmed on real hardware. The headset keeps the new firmware " +
                                  "in a separate update area and checks it before installing.",
                });
                Actions.Add(new ActionSetting("fw:cancel", "Cancel firmware transfer", FwCat, "Cancel", _ =>
                {
                    _fwCts?.Cancel();
                    return Task.CompletedTask;
                })
                {
                    Description = "Stops the download or transfer (not once installing has begun).",
                });
            }
            BumpLayout();
            RaiseChanged("fw");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            SetInfo("fw:status", "Status", FwCat, "Check failed: " + ex.Message);
        }
    }

    private void FwProgress(string text) => SetInfo("fw:progress", "Progress", FwCat, text);

    private int? FwLowestBattery()
    {
        if (Battery is not { } b) return null;
        var levels = new[] { b.Single, b.Left, b.Right }.Where(l => l != null).Select(l => l!.Percent).ToList();
        return levels.Count > 0 ? levels.Min() : null;
    }

    private Task FwSetUpdateModeAsync(bool on) =>
        Session.SendAsync(DataType.DataMdr, [UpdtSetStatus, FwModeType, on ? (byte)0 : (byte)1], CancellationToken.None);

    private async Task FwInstallAsync(CancellationToken outer)
    {
        if (_fwOffer is not { } offer || FwUnsupportedReason() != null) return;
        if (Interlocked.Exchange(ref _fwBusy, 1) == 1) throw new InvalidOperationException("A firmware update is already running.");
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(outer);
        _fwCts = cts;
        var ct = cts.Token;
        bool installing = false;
        void Tell(string text) { FwProgress(text); UserNotice?.Invoke($"{Info?.ModelName}: firmware update", text); }
        void PointOfNoReturn()
        {
            installing = true;
            Actions.RemoveAll(a => a.Key == "fw:cancel");
            BumpLayout();
        }
        try
        {
            if (FwLowestBattery() is { } level && _fwBatteryThreshold > 0 && level < _fwBatteryThreshold)
                throw new InvalidOperationException($"Charge the headset to at least {_fwBatteryThreshold}% first (now {level}%).");

            AirohaChip chip = AirohaChip.Mt2811;
            if (FwIsMtk)
            {
                FwProgress("Opening the update channel…");
                await using var probe = await FwOpenRaceAsync(ct).ConfigureAwait(false);
                chip = AirohaUpdater.ChipFromName(await new AirohaUpdater(probe).ReadChipNameAsync(ct).ConfigureAwait(false));
                if (chip != AirohaChip.Ab1562 && !AirohaUpdater.Supports(chip))
                    throw new NotSupportedException($"SC Flow can't install this update: the {AirohaUpdater.FamilyName(chip)} chip family is not supported yet. Use Sony's Sound Connect app on a phone.");
            }

            var file = offer.Files[0];
            FwProgress("Downloading the firmware…");
            var image = await FirmwareSource.DownloadAsync(file.Uri, new Progress<double>(x => FwProgress($"Downloading the firmware: {x:P0}")), ct).ConfigureAwait(false);
            if (!FirmwareCatalog.VerifyFile(file, offer.Digest, image))
                throw new InvalidDataException("The downloaded firmware failed its size or checksum check. Nothing was sent to the headset.");

            void OnProgress(string text, int pct)
            {
                if (!installing) FwProgress($"{text} ({pct}%)"); else FwProgress(text);
                if (!installing && FwLowestBattery() is { } lvl && _fwInterruptThreshold > 0 && lvl <= _fwInterruptThreshold) cts.Cancel();
            }

            if (FwIsGaia)
            {
                await FwSetUpdateModeAsync(true).ConfigureAwait(false);
                var factory = AuxChannelFactory!;
                var updater = new GaiaUpdater(c => factory(GaiaUpdater.Service, c), FwIsPair)
                {
                    LeftFirstVersion = GaiaUpdater.NeedsLeftFirst(Info?.ModelName, Info?.FirmwareVersion) ? (Version.TryParse(offer.Version, out _) ? offer.Version : "") : null,
                };
                updater.Progress += OnProgress;
                updater.Traced += (sent, p) => { if (p.Id != GaiaId.UpgradeControl || p.Payload is not [GaiaId.Data, ..]) Trace($"GAIA {(sent ? "→" : "←")} {p}"); };
                await updater.UpdateAsync(image, ct, PointOfNoReturn).ConfigureAwait(false);
                Tell($"Firmware {offer.Version} is installed. Reconnect to see the new version.");
            }
            else
            {
                await Task.Delay(FwReopenPause, ct).ConfigureAwait(false);
                if (chip == AirohaChip.Ab1562)
                {
                    await using var race = await FwOpenRaceAsync(ct).ConfigureAwait(false);
                    var ab1562 = new Ab1562Updater(race, FwBackground, FwIsPair);
                    ab1562.Progress += OnProgress;
                    await ab1562.TransferAsync(image, _fwInterruptThreshold, ct).ConfigureAwait(false);
                    PointOfNoReturn();
                    FwProgress("Switching the headset to update mode…");
                    await FwSetUpdateModeAsync(true).ConfigureAwait(false);
                    await ab1562.CommitAsync(_fwInterruptThreshold, CancellationToken.None).ConfigureAwait(false);
                    Tell($"The headset is restarting to install {offer.Version}. This can take a few minutes: keep it switched on, then reconnect.");
                    SetInfo("fw:status", "Status", FwCat, $"Installing {offer.Version} (reconnect to confirm)");
                    return;
                }
                var updater = new AirohaUpdater(await FwOpenRaceAsync(ct).ConfigureAwait(false), FwBackground, chip);
                try
                {
                    updater.Progress += OnProgress;
                    if (FwIsPair) await updater.TransferPairAsync(image, FwOpenRaceAsync, ct).ConfigureAwait(false);
                    else await updater.TransferAsync(image, ct).ConfigureAwait(false);
                    PointOfNoReturn();
                    FwProgress("Switching the headset to update mode…");
                    await FwSetUpdateModeAsync(true).ConfigureAwait(false);
                    await updater.CommitAsync(CancellationToken.None).ConfigureAwait(false);
                }
                finally { await updater.CloseAsync().ConfigureAwait(false); }
                Tell($"The headset is restarting to install {offer.Version}. This can take a few minutes: keep it switched on, then reconnect.");
            }
            SetInfo("fw:status", "Status", FwCat, $"Installing {offer.Version} (reconnect to confirm)");
        }
        catch (OperationCanceledException) when (!installing)
        {
            FwProgress("Cancelled. Nothing was installed; the headset keeps its current firmware.");
            await FwLeaveUpdateModeAsync().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Tell("Update failed: " + ex.Message + (installing
                ? " The headset had already been told to install: wait a few minutes, reconnect and check the firmware version."
                : " The headset keeps its current firmware."));
            if (!installing) await FwLeaveUpdateModeAsync().ConfigureAwait(false);
        }
        finally
        {
            _fwCts = null;
            Interlocked.Exchange(ref _fwBusy, 0);
        }
    }

    private async Task FwLeaveUpdateModeAsync()
    {
        try { await FwSetUpdateModeAsync(false).ConfigureAwait(false); }
        catch (Exception ex) { Trace($"Firmware update: could not switch update mode off: {ex.Message}"); }
    }

    private async Task<RaceLink> FwOpenRaceAsync(CancellationToken ct)
    {
        var factory = AuxChannelFactory ?? throw new InvalidOperationException("The update channel is not available in this app.");
        Stream stream;
        try { stream = await factory(V2.V2Headset.AirohaService, ct).ConfigureAwait(false); }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            throw new IOException("Could not open the headset's update channel: " + ex.Message.Split('\n')[0], ex);
        }
        var link = new RaceLink(stream);
        link.Traced += (sent, p) => { if (p.Id is not (RaceId.Program or RaceId.Erase or RaceId.ReadPage)) Trace($"RACE {(sent ? "→" : "←")} {p}"); };
        link.Start();
        return link;
    }
}
