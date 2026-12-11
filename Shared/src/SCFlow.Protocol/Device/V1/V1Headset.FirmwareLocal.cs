using SCFlow.Protocol.Update;
using SCFlow.Protocol.Update.Airoha;

namespace SCFlow.Protocol.Device.V1;

public sealed partial class V1Headset
{
    public override FirmwareTarget? FirmwareTarget
    {
        get
        {
            if (_fwQuery is not { } q) return null;
            string method = (FwIsGaia ? "Qualcomm upgrade channel (GAIA)" : FwIsMtk ? "MediaTek/Airoha update channel" : "unknown")
                            + $" (method 0x{_fwMethod:X2}{(FwIsPair ? ", left/right pair" : "")})";
            return new FirmwareTarget(q.Model, q.FirmwareVersion, q.CategoryId, q.ServiceId, q.SerialNumber, q.Nation, method,
                _fwBatteryThreshold, FwUnsupportedReason(), false);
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
        if (_fwQuery == null) throw new NotSupportedException("SC Flow can't install firmware on this headset.");
        if (FwUnsupportedReason() is { } why) throw new NotSupportedException($"SC Flow can't install firmware on this headset: {why}.");
        if (FirmwareBusy) throw new InvalidOperationException("A firmware update is already running.");
        var (source, offer) = (FirmwareSource, _fwOffer);
        _fwOffer = LocalOffer(image, fileName, version, digest);
        FirmwareSource = new MemoryFirmwareSource(image);
        try { await FwInstallAsync(ct).ConfigureAwait(false); }
        finally { FirmwareSource = source; _fwOffer = offer; }
    }
}
