using SCFlow.Protocol.Transport;
using SCFlow.Protocol.Update;
using SCFlow.Protocol.Update.Airoha;
using U = SCFlow.Protocol.Device.V2.V2UpdateCodec;
using FT1 = SCFlow.Protocol.Generated.V2.FunctionTypeTable1;

namespace SCFlow.Protocol.Device.V2;

public sealed partial class V2Headset
{
    private const string FwCat = "Firmware update";

    private byte _fwType = 0xFF;
    private U.UpdateParams? _fwParams;
    private FirmwareOffer? _fwOffer;
    private volatile byte _fwStatus = U.StatusInvalid;
    private CancellationTokenSource? _fwCts;
    private int _fwBusy;

    private readonly object _fwWaitLock = new();
    private readonly List<(Func<byte[], bool> Match, TaskCompletionSource<byte[]> Tcs)> _fwWaiters = new();

    internal static TimeSpan FwModeTimeout = TimeSpan.FromSeconds(20), FwStartTimeout = TimeSpan.FromSeconds(150),
        FwStatusPoll = TimeSpan.FromMilliseconds(500);

    private bool FwIsMtk => _fwType is U.TypeMtk or U.TypeMtkAuto or U.TypeMtkRepair or U.TypeMtkAcCheck or U.TypeMcApp;
    private bool FwCanInstall => _fwType == U.TypeTandem || (FwIsMtk && AuxChannelFactory != null);

    private async Task InitFirmwareAsync(CancellationToken ct)
    {
        _fwType = Has1(FT1.FwUpdateTandem) ? U.TypeTandem
            : Has1(FT1.FwUpdateMtkTransferWithoutDisconnectionAutoUpdate) ? U.TypeMtkAuto
            : Has1(FT1.FwUpdateMtkTransferWithRepairMode) ? U.TypeMtkRepair
            : Has1(FT1.FwUpdateMtkTransferWithAcConnectionCheck) ? U.TypeMtkAcCheck
            : Has1(FT1.FwUpdateMtkTransferWithoutDisconnection) ? U.TypeMtk
            : Has1(FT1.FwUpdateUsingMcApp) ? U.TypeMcApp
            : (byte)0xFF;
        if (_fwType == 0xFF) return;

        if (await Q1([U.GetParam, _fwType], U.RetParam, ct) is { } p && U.ParseParams(p) is { } prm) _fwParams = prm;
        if (_fwParams == null) { Trace("Firmware update: the headset did not report its update parameters"); return; }

        SetInfo("fw:status", "Status", FwCat, "Not checked");
        Actions.Add(new ActionSetting("fw:check", "Check for firmware update", FwCat, "Check now", FwCheckAsync)
        {
            Description = "Asks Sony's server if newer firmware exists. Only the model is sent.",
        });
        if (_fwType == U.TypeTandem && await Q1(U.GetTandemStatus(), U.RetStatus, ct) is { } st && U.ParseTandemStatus(st) is { } s) _fwStatus = s;
        if (FwIsMtk) await FwInitMtkAsync(ct);
        BumpLayout();
    }

    private async Task FwCheckAsync(CancellationToken ct)
    {
        if (_fwParams is not { } prm || Info is not { } info) return;
        SetInfo("fw:status", "Status", FwCat, "Checking…");
        try
        {
            var q = new FirmwareQuery(info.ModelName, info.FirmwareVersion, prm.CategoryId, prm.ServiceId, prm.SerialNumber, prm.Nation);
            var (offer, text) = await FirmwareChecker.CheckAsync(FirmwareSource, q, ct);
            _fwOffer = offer;
            SetInfo("fw:status", "Status", FwCat, text);
            if (offer?.Description is { Length: > 0 } d) SetInfo("fw:notes", "What's new", FwCat, d);
            if (offer != null) FwAddInstallActions(offer);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            SetInfo("fw:status", "Status", FwCat, "Check failed: " + ex.Message);
        }
    }

    private void FwAddInstallActions(FirmwareOffer offer)
    {
        Actions.RemoveAll(a => a.Key is "fw:install" or "fw:cancel");
        if (!FwCanInstall)
        {
            SetInfo("fw:how", "How to install", FwCat,
                "This device installs firmware over a separate Bluetooth channel that is not available here. " +
                "Use Sony's Sound Connect app on a phone to install it.");
        }
        else
        {
            int min = _fwParams?.BatteryThreshold ?? 0;
            Actions.Add(new ActionSetting("fw:install", $"Install firmware {offer.Version}", FwCat, "Install", FwIsMtk ? FwInstallMtkAsync : FwInstallAsync)
            {
                Description = "Downloads and installs the update. Keep the headset on and nearby until it finishes.",
                ConfirmText = $"Install firmware {offer.Version} on the headset?\n\n" +
                              (min > 0 ? $"The battery must be at least {min}%. " : "") +
                              "Keep the headset on and near this PC. Do not switch it off or disconnect it while the update installs: " +
                              "an interrupted installation can leave the headset unusable.\n\n" +
                              (FwIsMtk
                                  ? "SC Flow's installer for this kind of headset follows Sony's app step by step and passes its tests against " +
                                    "a simulated headset, but it has NOT yet been confirmed on real hardware. The image goes to a separate " +
                                    "update partition and the headset verifies it before installing. "
                                  : "SC Flow's installer follows Sony's app step by step, but it has not been tested on every model. ") +
                              "If you prefer, install with Sony's Headphones Connect app instead.",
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

    private void FwProgress(string text) => SetInfo("fw:progress", "Progress", FwCat, text);

    private async Task FwInstallAsync(CancellationToken outer)
    {
        if (_fwOffer is not { } offer || _fwParams is not { } prm || _fwType != U.TypeTandem) return;
        if (Interlocked.Exchange(ref _fwBusy, 1) == 1) throw new InvalidOperationException("A firmware update is already running.");
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(outer);
        _fwCts = cts;
        var ct = cts.Token;
        bool inMode = false, transferring = false;
        try
        {
            if (FwLowestBattery() is { } level && prm.BatteryThreshold > 0 && level < prm.BatteryThreshold)
                throw new InvalidOperationException($"Charge the headset to at least {prm.BatteryThreshold}% first (now {level}%).");

            var files = new List<(string Name, FirmwareFile File, byte[] Data)>();
            for (int i = 0; i < offer.Files.Count; i++)
            {
                var f = offer.Files[i];
                int n = i + 1;
                FwProgress($"Downloading file {n} of {offer.Files.Count}…");
                var data = await FirmwareSource.DownloadAsync(f.Uri,
                    new Progress<double>(x => FwProgress($"Downloading file {n} of {offer.Files.Count}: {x:P0}")), ct);
                if (!FirmwareCatalog.VerifyFile(f, offer.Digest, data))
                    throw new InvalidDataException("The downloaded firmware failed its size or checksum check. Nothing was sent to the headset.");
                files.Add((FirmwareCatalog.TransferFileName(f.Uri), f, data));
            }
            byte macType = offer.Digest switch { FirmwareDigest.Md5 => U.MacMd5, FirmwareDigest.Sha1 => U.MacSha1, _ => U.MacNone };

            FwProgress("Preparing the headset…");
            await FwModeAsync(U.CmdEnter, ct);
            inMode = true;
            await FwWaitStatusAsync(U.StatusIdle, FwModeTimeout, ct);

            for (int i = 0; i < files.Count; i++)
            {
                var (name, file, data) = files[i];
                var start = await FwRequestAsync(U.StartTransfer(offer.Version, name, macType, offer.Digest == FirmwareDigest.None ? "" : file.Mac),
                    p => U.ParseStartResult(p) != null, FwStartTimeout, ct);
                var sr = U.ParseStartResult(start)!;
                if (sr.Result == U.ResultNoNeedOfTransfer) { FwProgress($"File {i + 1}: already on the headset"); continue; }
                if (sr.Result != U.ResultOk) throw new InvalidOperationException(U.ResultText(sr.Result));
                if (sr.MaxPacketSize <= 0 || sr.ResumeOffset < 0 || sr.ResumeOffset > data.Length)
                    throw new InvalidDataException("The headset reported an invalid transfer size.");
                transferring = true;
                await FwWaitStatusAsync(U.StatusReceiving, FwStartTimeout, ct);

                int offset = sr.ResumeOffset, lastPct = -1;
                while (offset < data.Length)
                {
                    ct.ThrowIfCancellationRequested();
                    if (_fwStatus != U.StatusReceiving) throw new InvalidOperationException("The headset stopped the transfer.");
                    if (FwLowestBattery() is { } lvl && lvl <= prm.InterruptBatteryThreshold)
                        throw new InvalidOperationException($"The battery is too low to continue ({lvl}%).");
                    int len = Math.Min(sr.MaxPacketSize, data.Length - offset);
                    await Session.SendAsync(DataType.LargeDataMdr, U.Data(offset, data.AsSpan(offset, len)), ct);
                    offset += len;
                    int pct = (int)(offset * 100L / data.Length);
                    if (pct != lastPct) { FwProgress($"Sending file {i + 1} of {files.Count}: {pct}%"); lastPct = pct; }
                }
                await FwModeAsync(U.CmdFinishTransfer, ct);
                transferring = false;
                await FwWaitStatusAsync(U.StatusIdle, FwModeTimeout, ct);
            }

            Actions.RemoveAll(a => a.Key == "fw:cancel");
            BumpLayout();
            var listen = FwWaitAsync(p => U.ParseMessage(p) == U.MessageUpdateCompleted, TimeSpan.FromHours(1), CancellationToken.None);
            var exec = await FwRequestAsync(U.Execute(offer.Version, files.Select(f => f.Name).ToList()),
                p => U.ParseExecuteResult(p) != null, FwModeTimeout, CancellationToken.None);
            var (result, seconds) = U.ParseExecuteResult(exec)!.Value;
            if (result != U.ResultOk) throw new InvalidOperationException(U.ResultText(result));
            inMode = false;
            FwProgress($"Installing — about {Math.Max(seconds, 1)} s. Keep the headset on and nearby.");
            var waitDone = listen.WaitAsync(TimeSpan.FromSeconds(Math.Max(seconds, 30) * 2));
            try
            {
                await waitDone;
                FwProgress("Update complete. The headset may restart; reconnect if it does.");
            }
            catch (TimeoutException)
            {
                FwProgress("The headset did not confirm the update in time. It may still be installing or restarting: " +
                           "wait a few minutes, then reconnect and check the firmware version.");
            }
            SetInfo("fw:status", "Status", FwCat, $"Installed {offer.Version} (reconnect to confirm)");
        }
        catch (OperationCanceledException)
        {
            FwProgress("Cancelled");
            await FwAbortAsync(inMode, transferring);
        }
        catch (Exception ex)
        {
            FwProgress("Update failed: " + ex.Message);
            await FwAbortAsync(inMode, transferring);
        }
        finally
        {
            _fwCts = null;
            Interlocked.Exchange(ref _fwBusy, 0);
        }
    }

    private async Task FwAbortAsync(bool inMode, bool transferring)
    {
        if (!inMode) return;
        try
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            if (transferring) await Session.SendAsync(DataType.DataMdr, U.Mode(U.CmdCancelTransfer), cts.Token);
            await Session.SendAsync(DataType.DataMdr, U.Mode(U.CmdExit), cts.Token);
        }
        catch (Exception ex) { Trace($"Firmware update: could not leave update mode: {ex.Message}"); }
    }

    private int? FwLowestBattery()
    {
        if (Battery is not { } b) return null;
        var levels = new[] { b.Single, b.Left, b.Right }.Where(l => l != null).Select(l => l!.Percent).ToList();
        return levels.Count > 0 ? levels.Min() : null;
    }

    private async Task FwModeAsync(byte command, CancellationToken ct)
    {
        var reply = await FwRequestAsync(U.Mode(command), p => U.ParseModeResult(p) is { } r && r.Command == command, FwModeTimeout, ct);
        var (_, result) = U.ParseModeResult(reply)!.Value;
        if (result != U.ResultOk) throw new InvalidOperationException(U.ResultText(result));
    }

    private async Task<byte[]> FwRequestAsync(byte[] request, Func<byte[], bool> match, TimeSpan timeout, CancellationToken ct)
    {
        var wait = FwWaitAsync(match, timeout, ct);
        await Session.SendAsync(DataType.DataMdr, request, ct);
        return await wait;
    }

    private async Task FwWaitStatusAsync(byte expected, TimeSpan timeout, CancellationToken ct)
    {
        var deadline = DateTime.UtcNow + timeout;
        while (_fwStatus != expected)
        {
            if (DateTime.UtcNow > deadline) throw new TimeoutException("The headset did not become ready in time.");
            if (expected == U.StatusReceiving && _fwStatus == U.StatusNotReady)
                throw new InvalidOperationException("The headset cancelled the update.");
            if (await Q1(U.GetTandemStatus(), U.RetStatus, ct) is { } st && U.ParseTandemStatus(st) is { } s) _fwStatus = s;
            if (_fwStatus != expected) await Task.Delay(FwStatusPoll, ct);
        }
    }

    private Task<byte[]> FwWaitAsync(Func<byte[], bool> match, TimeSpan timeout, CancellationToken ct)
    {
        var tcs = new TaskCompletionSource<byte[]>(TaskCreationOptions.RunContinuationsAsynchronously);
        var entry = (match, tcs);
        lock (_fwWaitLock) _fwWaiters.Add(entry);
        return Run();

        async Task<byte[]> Run()
        {
            try
            {
                return await tcs.Task.WaitAsync(timeout, ct);
            }
            finally { lock (_fwWaitLock) _fwWaiters.Remove(entry); }
        }
    }

    private bool HandleFirmwareMessage(MdrMessage msg)
    {
        if (_fwType == 0xFF || msg.Type is not (DataType.DataMdr or DataType.ShotMdr)) return false;
        var p = msg.Payload;
        if (p.Length < 2 || p[0] is not (U.NtfyStatus or U.NtfyParam or U.NtfyMessage or U.RetStatus or U.RetCap)) return false;
        if (U.ParseTandemStatus(p) is { } s) _fwStatus = s;
        lock (_fwWaitLock)
            foreach (var (match, tcs) in _fwWaiters.ToArray())
                if (match(p)) tcs.TrySetResult(p);
        return p[0] is not (U.RetStatus or U.RetCap);
    }
}
