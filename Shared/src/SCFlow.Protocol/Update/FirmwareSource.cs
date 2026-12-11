namespace SCFlow.Protocol.Update;

public interface IFirmwareSource
{
    Task<byte[]> GetInfoFileAsync(string categoryId, string serviceId, CancellationToken ct);
    Task<byte[]> DownloadAsync(string uri, IProgress<double>? progress, CancellationToken ct);
}

public sealed class HttpFirmwareSource : IFirmwareSource
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(10) };

    public Task<byte[]> GetInfoFileAsync(string categoryId, string serviceId, CancellationToken ct) =>
        Http.GetByteArrayAsync(FirmwareCatalog.InfoUri(categoryId, serviceId), ct);

    public async Task<byte[]> DownloadAsync(string uri, IProgress<double>? progress, CancellationToken ct)
    {
        if (uri.StartsWith("http://", StringComparison.OrdinalIgnoreCase)) uri = "https://" + uri["http://".Length..];
        if (!Uri.TryCreate(uri, UriKind.Absolute, out var u) || u.Scheme != Uri.UriSchemeHttps)
            throw new InvalidDataException($"Refusing to download firmware from \"{uri}\".");

        using var resp = await Http.GetAsync(u, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        resp.EnsureSuccessStatusCode();
        long? total = resp.Content.Headers.ContentLength;
        await using var stream = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        using var ms = new MemoryStream();
        var buf = new byte[81920];
        int n;
        while ((n = await stream.ReadAsync(buf, ct).ConfigureAwait(false)) > 0)
        {
            ms.Write(buf, 0, n);
            if (total > 0) progress?.Report((double)ms.Length / total.Value);
        }
        return ms.ToArray();
    }
}
