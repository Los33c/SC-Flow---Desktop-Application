using System.Globalization;

namespace SCFlow.Protocol.Update;

public static class FirmwareChecker
{
    public static async Task<(FirmwareOffer? Offer, string Text)> CheckAsync(IFirmwareSource source, FirmwareQuery q, CancellationToken ct)
    {
        if (q.CategoryId.Length == 0 || q.ServiceId.Length == 0)
            return (null, "The headset did not report its update identifiers.");
        var data = await source.GetInfoFileAsync(q.CategoryId, q.ServiceId, ct).ConfigureAwait(false);
        var info = FirmwareCatalog.ParseInfoFile(data, q.CategoryId, q.ServiceId);
        var offer = FirmwareCatalog.FindOffer(info, q, CultureInfo.CurrentUICulture.TwoLetterISOLanguageName);
        if (offer == null || offer.Version == q.FirmwareVersion)
            return (null, $"Up to date (version {q.FirmwareVersion}, checked {DateTime.Now:t})");
        return (offer, $"Version {offer.Version} is available (installed: {q.FirmwareVersion})");
    }
}
