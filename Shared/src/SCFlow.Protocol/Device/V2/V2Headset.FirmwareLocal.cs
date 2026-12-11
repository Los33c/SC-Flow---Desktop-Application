using SCFlow.Protocol.Update;
using SCFlow.Protocol.Update.Airoha;
using U = SCFlow.Protocol.Device.V2.V2UpdateCodec;

namespace SCFlow.Protocol.Device.V2;

public sealed partial class V2Headset
{
    public override FirmwareTarget? FirmwareTarget
    {
        get
        {
            if (_fwType == 0xFF || _fwParams is not { } prm || Info is not { } info) return null;
            string method = _fwType switch
            {
                U.TypeTandem => "Sony Tandem (sent over the control connection)",
                U.TypeMcApp => $"MediaTek/Airoha update channel, speaker method (type 0x{_fwType:X2})",
                _ => $"MediaTek/Airoha update channel (type 0x{_fwType:X2}{(FwIsPair ? ", left/right pair" : "")})",
            };
            return new FirmwareTarget(info.ModelName, info.FirmwareVersion, prm.CategoryId, prm.ServiceId, prm.SerialNumber, prm.Nation, method,
                prm.BatteryThreshold, FwCanInstall ? null : "this device's update channel is not available in this app", _fwType == U.TypeTandem);
        }
    }

    public override bool FirmwareBusy => Volatile.Read(ref _fwBusy) == 1;

    public override void CancelFirmwareTransfer() => _fwCts?.Cancel();

    public override string? FirmwareBackupUnsupportedReason =>
        !FwIsMtk ? "reading firmware back is only possible on headsets with a MediaTek/Airoha chip"
        : AuxChannelFactory == null ? "its update channel is not available in this app"
        : null;

    public override async Task<FlashBackup> BackupFirmwareAsync(Action<string, int>? progress = null, CancellationToken ct = default)
    {
        if (FirmwareBackupUnsupportedReason is { } why) throw new NotSupportedException($"SC Flow can't read the firmware of this headset: {why}.");
        if (Interlocked.Exchange(ref _fwBusy, 1) == 1) throw new InvalidOperationException("The headset's update channel is already in use.");
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            _fwCts = cts;
            await using var link = await FwOpenRaceAsync(cts.Token).ConfigureAwait(false);
            var reader = new FlashReader(link);
            if (progress != null) reader.Progress += progress;
            return await reader.ReadAsync(cts.Token).ConfigureAwait(false);
        }
        finally
        {
            _fwCts = null;
            Interlocked.Exchange(ref _fwBusy, 0);
        }
    }

    public override async Task InstallFirmwareFileAsync(byte[] image, string fileName, string version,
        FirmwareDigest digest = FirmwareDigest.Sha1, CancellationToken ct = default)
    {
        if (_fwParams == null || !FwCanInstall) throw new NotSupportedException("SC Flow can't install firmware on this headset.");
        if (FirmwareBusy) throw new InvalidOperationException("A firmware update is already running.");
        var (source, offer) = (FirmwareSource, _fwOffer);
        _fwOffer = LocalOffer(image, fileName, version, digest);
        FirmwareSource = new MemoryFirmwareSource(image);
        try { await (FwIsMtk ? FwInstallMtkAsync(ct) : FwInstallAsync(ct)).ConfigureAwait(false); }
        finally { FirmwareSource = source; _fwOffer = offer; }
    }
}
