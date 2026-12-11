using System.Security.Cryptography;
using System.Xml.Linq;

namespace SCFlow.Protocol.Update;

public sealed record FirmwareTarget(string Model, string FirmwareVersion, string CategoryId, string ServiceId, string SerialNumber,
    string Nation, string Method, int BatteryThreshold, string? CannotInstallReason, bool VersionSentToHeadset);

public sealed record FirmwareModelRule(string Operator, string Value);

public sealed record FirmwareCatalogEntry(string Version, string Uri, string Mac, int Size, IReadOnlyList<FirmwareModelRule> ModelRules, string Rules)
{
    public string FileName => Uri.Split('/')[^1];

    public bool AcceptsModel(string model) => ModelRules.All(r => FirmwareCatalog.CompareText(model, r.Value, r.Operator));
}

public sealed record FirmwareHashes(long Size, string Md5, string Sha1, string Sha256);

public sealed record FirmwareCatalogCheck(string Source, string CategoryId, string ServiceId, bool IdsProven, FirmwareDigest Digest,
    FirmwareCatalogEntry? Entry, IReadOnlyList<string> Versions);

public static class LocalFirmware
{
    public static FirmwareHashes Hash(byte[] data) => new(data.Length,
        FirmwareCatalog.Hex(MD5.HashData(data)), FirmwareCatalog.Hex(SHA1.HashData(data)), FirmwareCatalog.Hex(SHA256.HashData(data)));

    public static IReadOnlyList<FirmwareCatalogEntry> Entries(FirmwareCatalog.InfoFile info)
    {
        var list = new List<FirmwareCatalogEntry>();
        foreach (var cond in info.Body.Root?.Element("ApplyConditions")?.Elements("ApplyCondition") ?? [])
        {
            var rules = cond.Element("Rules")?.Elements("Rule").ToList() ?? [];
            var models = rules.Where(r => (string?)r.Attribute("Key") == "Model")
                .Select(r => new FirmwareModelRule((string?)r.Attribute("Operator") ?? "", (string?)r.Attribute("Value") ?? "")).ToList();
            string text = string.Join("; ", rules.Select(r => $"{(string?)r.Attribute("Key")} {(string?)r.Attribute("Operator")} {(string?)r.Attribute("Value")}"));
            if (cond.Element("Distributions")?.Elements("Distribution").FirstOrDefault(d => (string?)d.Attribute("InstallType") == "binary") is { } d)
            {
                int.TryParse((string?)d.Attribute("Size"), out int size);
                list.Add(new FirmwareCatalogEntry((string?)d.Attribute("Version") ?? "", (string?)d.Attribute("URI") ?? "",
                    (string?)d.Attribute("MAC") ?? "", size, models, text));
            }
        }
        return list;
    }

    public static FirmwareCatalogCheck Check(byte[] catalog, string source, FirmwareHashes file, params (string Category, string Service)[] ids)
    {
        Exception? last = null;
        foreach (var (category, service) in ids.Where(i => i.Category.Length > 0 && i.Service.Length > 0).Distinct())
        {
            FirmwareCatalog.InfoFile info;
            try { info = FirmwareCatalog.ParseInfoFile(catalog, category, service); }
            catch (InvalidDataException ex) { last = ex; continue; }
            var entries = Entries(info);
            string mac = info.Digest == FirmwareDigest.Md5 ? file.Md5 : file.Sha1;
            var entry = info.Digest == FirmwareDigest.None ? null
                : entries.FirstOrDefault(e => e.Mac.Length > 0 && string.Equals(e.Mac, mac, StringComparison.OrdinalIgnoreCase) && (e.Size == 0 || e.Size == file.Size));
            return new FirmwareCatalogCheck(source, category, service, info.Digest != FirmwareDigest.None, info.Digest, entry,
                entries.Select(e => e.Version).Where(v => v.Length > 0).Distinct().ToList());
        }
        throw new InvalidDataException(last?.Message ?? "No category and service id to check the catalog file against.");
    }

    public static (string Category, string Service)? IdsFromPath(string path)
    {
        var parts = Path.GetFullPath(path).Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        int at = Array.FindLastIndex(parts, p => p.Equals("contents", StringComparison.OrdinalIgnoreCase));
        return at >= 2 ? (parts[at - 2], parts[at - 1]) : null;
    }

    public static string? CatalogNear(string path)
    {
        string? dir = Path.GetDirectoryName(Path.GetFullPath(path));
        if (dir == null) return null;
        string[] candidates =
        [
            Path.Combine(dir, "info.xml"),
            Path.Combine(dir, "info", "info.xml"),
            Path.Combine(dir, "..", "info", "info.xml"),
            Path.Combine(dir, "..", "..", "info", "info.xml"),
        ];
        return candidates.Select(Path.GetFullPath).FirstOrDefault(File.Exists);
    }

    public static int? Compare(string version, string installed)
    {
        if (version.Length == 0 || installed.Length == 0) return null;
        try
        {
            return FirmwareCatalog.CompareVersion(version, installed, "LessThan") ? -1
                : FirmwareCatalog.CompareVersion(version, installed, "GreaterThan") ? 1
                : FirmwareCatalog.CompareVersion(version, installed, "Equal") ? 0 : null;
        }
        catch (InvalidDataException) { return null; }
    }
}

public sealed class MemoryFirmwareSource(byte[] image) : IFirmwareSource
{
    public Task<byte[]> GetInfoFileAsync(string categoryId, string serviceId, CancellationToken ct) =>
        throw new NotSupportedException("A local firmware file has no catalog.");

    public Task<byte[]> DownloadAsync(string uri, IProgress<double>? progress, CancellationToken ct)
    {
        progress?.Report(1);
        return Task.FromResult(image);
    }
}
