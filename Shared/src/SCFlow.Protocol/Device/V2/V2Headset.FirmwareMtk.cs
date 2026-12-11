using SCFlow.Protocol.Transport;
using SCFlow.Protocol.Update;
using SCFlow.Protocol.Update.Airoha;
using U = SCFlow.Protocol.Device.V2.V2UpdateCodec;

namespace SCFlow.Protocol.Device.V2;

public sealed partial class V2Headset
{
    public static readonly Guid AirohaService = Guid.Parse("8901dfa8-5c7e-4d8f-9f0c-c2b70683f5f0");

    private U.MtkCapability? _fwMtkCap;
    internal static TimeSpan FwReopenPause = TimeSpan.FromSeconds(1);

    private async Task FwInitMtkAsync(CancellationToken ct)
    {
        if (await Q1([U.GetCap, _fwType], U.RetCap, ct) is { } cap) _fwMtkCap = U.ParseMtkCapability(cap);
        if (_fwMtkCap is { } c)
            Trace($"Firmware update (MTK): resumable={c.Resumable}, left/right pair={c.TrueWireless}, background transfer={c.BackgroundTransfer}");
        if (AuxChannelFactory == null) return;
        Actions.Add(new ActionSetting("fw:probe", "Check the update channel", FwCat, "Check", FwProbeAsync)
        {
            Description = "Reads the chip name and update status. Changes nothing.",
        });
    }

    public async Task<string> FirmwareDryRunAsync(CancellationToken ct = default)
    {
        if (!FwIsMtk) throw new NotSupportedException("This headset does not use the MediaTek update channel.");
        if (Interlocked.Exchange(ref _fwBusy, 1) == 1) throw new InvalidOperationException("A firmware update is already running.");
        try
        {
            await using var link = await FwOpenRaceAsync(ct).ConfigureAwait(false);
            var chip = AirohaUpdater.ChipFromName(await new AirohaUpdater(link).ReadChipNameAsync(ct).ConfigureAwait(false));
            if (FwMtkUnsupportedReason(chip) is { } why) throw new NotSupportedException($"Not run: {why}.");
            if (FwIsPair) throw new NotSupportedException("Not run: the dry run only exists for single headsets.");
            var r = await FwUpdater(link, chip).DryRunAsync(ct).ConfigureAwait(false);
            return $"Session opened and cancelled. Storage type {r.Info.StorageType}, update partition {r.Info.PartitionLength / 1024:N0} KB at " +
                   $"0x{r.Info.PartitionAddress:X8}, state 0x{r.Info.State:X4}; {r.ErasedBlocks} of {r.Blocks} blocks blank; " +
                   $"first-block hash {(r.FirstBlockMatchesHash ? "agrees" : "DISAGREES")} with the erase map.";
        }
        finally { Interlocked.Exchange(ref _fwBusy, 0); }
    }

    private AirohaUpdater FwUpdater(RaceLink link, AirohaChip chip) =>
        new(link, _fwMtkCap?.BackgroundTransfer == true, chip);

    private async Task<RaceLink> FwOpenRaceAsync(CancellationToken ct)
    {
        var factory = AuxChannelFactory ?? throw new InvalidOperationException("The update channel is not available in this app.");
        Stream stream;
        try { stream = await factory(AirohaService, ct).ConfigureAwait(false); }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            throw new IOException("Could not open the headset's update channel: " + ex.Message.Split('\n')[0], ex);
        }
        return FwStartRace(stream, "");
    }

    private RaceLink FwStartRace(Stream stream, string label)
    {
        var link = new RaceLink(stream);
        link.Traced += (sent, p) => { if (p.Id is not (RaceId.Program or RaceId.Erase or RaceId.ReadPage)) Trace($"RACE{label} {(sent ? "→" : "←")} {p}"); };
        link.Start();
        return link;
    }

    private async Task<AirohaLeUpdater> FwOpenLeAsync(CancellationToken ct)
    {
        bool pair = FwIsPair;
        var streams = await AuxLeChannelsFactory!(pair, ct).ConfigureAwait(false);
        var links = streams.Select((s, i) => FwStartRace(s, $" LE{i + 1}")).ToList();
        var updater = new AirohaLeUpdater(links, _fwMtkCap?.BackgroundTransfer == true);
        try
        {
            if (links.Count != (pair ? 2 : 1))
                throw new IOException(links.Count < 2 ? "only one earbud could be reached over Bluetooth LE" : "more than one matching headset was found over Bluetooth LE");
            await updater.IdentifyAsync(ct).ConfigureAwait(false);
            return updater;
        }
        catch { await updater.CloseAsync().ConfigureAwait(false); throw; }
    }

    private async Task<(RaceLink? Race, AirohaLeUpdater? Le)> FwOpenAnyAsync(CancellationToken ct)
    {
        if (ControlLinkIsLe && AuxLeChannelsFactory != null) return (null, await FwOpenLeAsync(ct).ConfigureAwait(false));
        try { return (await FwOpenRaceAsync(ct).ConfigureAwait(false), null); }
        catch (IOException classic) when (AuxLeChannelsFactory != null)
        {
            Trace($"{classic.Message} Trying Bluetooth LE…");
            try { return (null, await FwOpenLeAsync(ct).ConfigureAwait(false)); }
            catch (Exception le) when (le is not OperationCanceledException)
            {
                throw new IOException($"{classic.Message.TrimEnd('.')} (Bluetooth LE: {le.Message.Split('\n')[0].TrimEnd('.')}).", classic);
            }
        }
    }

    private async Task FwProbeAsync(CancellationToken ct)
    {
        SetInfo("fw:channel", "Update channel", FwCat, "Checking…");
        try
        {
            var (race, le) = await FwOpenAnyAsync(ct).ConfigureAwait(false);
            if (le != null)
            {
                await le.CloseAsync().ConfigureAwait(false);
                SetInfo("fw:channel", "Update channel", FwCat, $"Reachable over Bluetooth LE. Chipset: MediaTek/Airoha {AirohaUpdater.FamilyName(le.Chip)} family. Installing from SC Flow: supported");
                return;
            }
            await using var link = race!;
            string name = await new AirohaUpdater(link).ReadChipNameAsync(ct).ConfigureAwait(false);
            var chip = AirohaUpdater.ChipFromName(name);
            var updater = FwUpdater(link, chip);
            string text = $"Reachable. Chipset: MediaTek/Airoha {AirohaUpdater.FamilyName(chip)} family " +
                          (name.Length > 0 ? $"(reports itself as \"{name}\")" : "(identified as Sony's app does: this family returns an empty chip name)");
            try
            {
                var info = await updater.QueryAsync(ct).ConfigureAwait(false);
                text += $"; update partition {info.PartitionLength / 1024:N0} KB at 0x{info.PartitionAddress:X8}, state 0x{info.State:X4}" +
                        (info.ImageReady ? " (an image is waiting to be installed)" : "");
            }
            catch (RaceCancelledException)
            {
                text += "; the update partition can only be read during an update session";
            }
            catch (Exception ex) when (ex is not OperationCanceledException) { text += $"; partition query failed: {ex.Message.TrimEnd('.')}"; }
            text += FwMtkUnsupportedReason(chip) is { } why ? $". Installing from SC Flow: no — {why}" : ". Installing from SC Flow: supported";
            SetInfo("fw:channel", "Update channel", FwCat, text);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            SetInfo("fw:channel", "Update channel", FwCat, "Not reachable: " + ex.Message);
        }
    }

    private string? FwMtkUnsupportedReason(AirohaChip chip) =>
        chip == AirohaChip.Ab1562 ? null
        : !AirohaUpdater.Supports(chip) ? $"the {AirohaUpdater.FamilyName(chip)} chip family is not supported yet"
        : FwIsPair && !AirohaUpdater.SupportsPair(chip) ? $"left/right earbud pairs on the {AirohaUpdater.FamilyName(chip)} chip family are not supported yet"
        : null;

    private bool FwIsPair => _fwMtkCap is { TrueWireless: true } || Battery is { Left: not null } or { Right: not null };

    private async Task FwInstallMtkAsync(CancellationToken outer)
    {
        if (_fwOffer is not { } offer || _fwParams is not { } prm || !FwIsMtk) return;
        if (Interlocked.Exchange(ref _fwBusy, 1) == 1) throw new InvalidOperationException("A firmware update is already running.");
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(outer);
        _fwCts = cts;
        var ct = cts.Token;
        RaceLink? link = null;
        AirohaUpdater? active = null;
        AirohaLeUpdater? overLe = null;
        bool committing = false;
        try
        {
            if (FwLowestBattery() is { } level && prm.BatteryThreshold > 0 && level < prm.BatteryThreshold)
                throw new InvalidOperationException($"Charge the headset to at least {prm.BatteryThreshold}% first (now {level}%).");

            FwProgress("Opening the update channel…");
            (link, overLe) = await FwOpenAnyAsync(ct).ConfigureAwait(false);
            var chip = overLe?.Chip ?? AirohaUpdater.ChipFromName(await new AirohaUpdater(link!).ReadChipNameAsync(ct).ConfigureAwait(false));
            if (link != null) await link.DisposeAsync().ConfigureAwait(false);
            link = null;
            if (FwMtkUnsupportedReason(chip) is { } why)
                throw new NotSupportedException($"SC Flow can't install this update: {why}. Use Sony's Sound Connect app on a phone.");

            var file = offer.Files[0];
            FwProgress("Downloading the firmware…");
            var image = await FirmwareSource.DownloadAsync(file.Uri, new Progress<double>(x => FwProgress($"Downloading the firmware: {x:P0}")), ct).ConfigureAwait(false);
            if (!FirmwareCatalog.VerifyFile(file, offer.Digest, image))
                throw new InvalidDataException("The downloaded firmware failed its size or checksum check. Nothing was sent to the headset.");

            await Task.Delay(FwReopenPause, ct).ConfigureAwait(false);
            if (overLe == null) link = await FwOpenRaceAsync(ct).ConfigureAwait(false);
            bool pair = FwIsPair;
            void OnProgress(string text, int pct)
            {
                FwProgress($"{text} ({pct}%)");
                if (FwLowestBattery() is { } lvl && prm.InterruptBatteryThreshold > 0 && lvl <= prm.InterruptBatteryThreshold) cts.Cancel();
            }
            Func<Task> transfer, commit;
            if (overLe is { } leUpdater)
            {
                leUpdater.Progress += OnProgress;
                transfer = () => leUpdater.TransferAsync(image, ct);
                commit = () => leUpdater.CommitAsync(CancellationToken.None);
            }
            else if (chip == AirohaChip.Ab1562)
            {
                var ab1562 = new Ab1562Updater(link!, _fwMtkCap?.BackgroundTransfer == true, pair);
                ab1562.Progress += OnProgress;
                transfer = () => ab1562.TransferAsync(image, prm.InterruptBatteryThreshold, ct);
                commit = () => ab1562.CommitAsync(prm.InterruptBatteryThreshold, CancellationToken.None);
            }
            else
            {
                var updater = active = FwUpdater(link!, chip);
                link = null;
                updater.Progress += OnProgress;
                transfer = () => pair ? updater.TransferPairAsync(image, FwOpenRaceAsync, ct) : updater.TransferAsync(image, ct);
                commit = () => updater.CommitAsync(CancellationToken.None);
            }
            try { await transfer().ConfigureAwait(false); }
            catch (OperationCanceledException) when (!outer.IsCancellationRequested && FwLowestBattery() is { } lvl && lvl <= prm.InterruptBatteryThreshold)
            {
                throw new InvalidOperationException($"The battery is too low to continue ({lvl}%). Charge the headset; the transfer resumes where it stopped.");
            }

            Actions.RemoveAll(a => a.Key == "fw:cancel");
            BumpLayout();
            if (_fwType != U.TypeMcApp)
            {
            FwProgress("Switching the headset to update mode…");
            byte[] mode;
            try
            {
                mode = await FwRequestAsync(U.SetUpdateMode(_fwType, true), p => U.ParseUpdateMode(p, _fwType) != null && p[0] == U.NtfyStatus,
                    FwModeTimeout, CancellationToken.None).ConfigureAwait(false);
            }
            catch (Exception ex) when (pair && chip != AirohaChip.Ab1562 && ex is IOException or ObjectDisposedException or TimeoutException)
            {
                throw new InvalidOperationException("Both earbuds have received and verified the update, but the control connection changed while " +
                    "they swapped roles. Reconnect and press Install again: it goes straight to installing.", ex);
            }
            if (U.ParseUpdateMode(mode, _fwType) != true)
                throw new InvalidOperationException("The headset would not enter update mode. The image stays on the headset: try Install again.");
            }
            committing = true;
            await commit().ConfigureAwait(false);
            string restarting = $"The headset is restarting to install {offer.Version}. This can take a few minutes: keep it switched on, then reconnect.";
            FwProgress(restarting);
            UserNotice?.Invoke($"{Info?.ModelName}: firmware update", restarting);
            SetInfo("fw:status", "Status", FwCat, $"Installing {offer.Version} (reconnect to confirm)");
        }
        catch (OperationCanceledException)
        {
            FwProgress("Cancelled. Nothing was installed; the headset keeps its current firmware.");
        }
        catch (Exception ex)
        {
            FwProgress("Update failed: " + ex.Message + (committing
                ? " The install command had been sent: wait a few minutes, reconnect and check the firmware version."
                : " The headset keeps its current firmware."));
        }
        finally
        {
            if (link != null) { try { await link.DisposeAsync().ConfigureAwait(false); } catch (Exception) { } }
            if (active != null) await active.CloseAsync().ConfigureAwait(false);
            if (overLe != null) await overLe.CloseAsync().ConfigureAwait(false);
            _fwCts = null;
            Interlocked.Exchange(ref _fwBusy, 0);
        }
    }
}
