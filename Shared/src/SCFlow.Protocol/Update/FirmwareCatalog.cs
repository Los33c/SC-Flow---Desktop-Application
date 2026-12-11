using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace SCFlow.Protocol.Update;

public sealed record FirmwareQuery(
    string Model, string FirmwareVersion, string CategoryId, string ServiceId, string SerialNumber, string Nation)
{
    public string EffectiveSerial => Model switch
    {
        "WF-1000XM4" => "1301211",
        "LinkBuds" => "5630981",
        "LinkBuds S" => "1300112",
        _ => SerialNumber,
    };
}

public enum FirmwareDigest { None, Md5, Sha1 }

public sealed record FirmwareFile(string Uri, string Mac, int Size);

public sealed record FirmwareOffer(string Version, IReadOnlyList<FirmwareFile> Files, FirmwareDigest Digest, string Description);

public static class FirmwareCatalog
{
    public const string Host = "info.update.sony.net";

    private static readonly byte[] AesKey = Convert.FromHexString("4FA27999FFD08B1FE4D260D57B6D3C17");

    public static Uri InfoUri(string categoryId, string serviceId) =>
        new($"https://{Host}/{Uri.EscapeDataString(categoryId)}/{Uri.EscapeDataString(serviceId)}/info/info.xml");

    public sealed record InfoFile(IReadOnlyDictionary<string, string> Header, XDocument Body, FirmwareDigest Digest);

    public static InfoFile ParseInfoFile(byte[] data, string categoryId, string serviceId)
    {
        var header = new Dictionary<string, string>(StringComparer.Ordinal);
        int pos = 0;
        while (true)
        {
            int nl = Array.IndexOf(data, (byte)'\n', pos);
            if (nl < 0) throw new InvalidDataException("The firmware information file has no body.");
            if (nl == pos) { pos = nl + 1; break; }
            var line = Encoding.UTF8.GetString(data, pos, nl - pos).TrimEnd('\r');
            int colon = line.IndexOf(':');
            if (colon > 0) header[line[..colon]] = line[(colon + 1)..];
            pos = nl + 1;
        }
        if (header.Count == 0 || pos >= data.Length) throw new InvalidDataException("The firmware information file is malformed.");
        var body = data[pos..];

        body = header.GetValueOrDefault("eaid") switch
        {
            "ENC0001" => body,
            "ENC0002" => DecryptTripleDesZeroKey(body),
            "ENC0003" => TrimZeros(DecryptAes(body)),
            var e => throw new InvalidDataException($"Unknown firmware information encryption \"{e}\"."),
        };
        var digest = header.GetValueOrDefault("daid") switch
        {
            "HAS0001" => FirmwareDigest.None,
            "HAS0002" => FirmwareDigest.Md5,
            "HAS0003" => FirmwareDigest.Sha1,
            var d => throw new InvalidDataException($"Unknown firmware information digest \"{d}\"."),
        };
        if (digest != FirmwareDigest.None)
        {
            string expected = Hex(Hash(digest, Encoding.UTF8.GetBytes(Hex(Hash(digest, body)) + serviceId + categoryId)));
            if (header.GetValueOrDefault("digest") != expected)
                throw new InvalidDataException("The firmware information file failed its integrity check.");
        }
        XDocument xml;
        try { xml = XDocument.Parse(Encoding.UTF8.GetString(body).TrimEnd('\0')); }
        catch (Exception ex) { throw new InvalidDataException("The firmware information body is not valid XML.", ex); }
        return new InfoFile(header, xml, digest);
    }

    public static FirmwareOffer? FindOffer(InfoFile info, FirmwareQuery q, string language = "en")
    {
        var values = new Dictionary<string, string>
        {
            ["Model"] = q.Model, ["FirmwareVersion"] = q.FirmwareVersion, ["SerialNo"] = q.EffectiveSerial, ["Nation"] = q.Nation,
        };
        XElement? match = null;
        foreach (var cond in info.Body.Root?.Element("ApplyConditions")?.Elements("ApplyCondition") ?? [])
            if (RulesMatch(cond, values)) match = cond;
        if (match == null) return null;

        var distributions = match.Element("Distributions")?.Elements("Distribution").ToList() ?? [];
        var binary = distributions.FirstOrDefault(d => (string?)d.Attribute("InstallType") == "binary");
        if (binary == null) return null;
        var file = new FirmwareFile(
            (string?)binary.Attribute("URI") ?? "", (string?)binary.Attribute("MAC") ?? "",
            int.TryParse((string?)binary.Attribute("Size"), NumberStyles.None, CultureInfo.InvariantCulture, out int s) ? s : 0);
        string version = (string?)binary.Attribute("Version") ?? "";

        var descs = match.Element("Descriptions");
        var desc = descs?.Elements("Description").FirstOrDefault(d => (string?)d.Attribute("Lang") == language)
                   ?? descs?.Elements("Description").FirstOrDefault(d => (string?)d.Attribute("Lang") == (string?)descs.Attribute("DefaultLang"))
                   ?? descs?.Elements("Description").FirstOrDefault();
        return new FirmwareOffer(version, [file], info.Digest, desc?.Value.Trim() ?? "");
    }

    public static bool VerifyFile(FirmwareFile file, FirmwareDigest digest, byte[] data)
    {
        if (file.Size > 0 && data.Length != file.Size) return false;
        if (digest == FirmwareDigest.None) return file.Mac.Length == 0;
        return string.Equals(Hex(Hash(digest, data)), file.Mac, StringComparison.OrdinalIgnoreCase);
    }

    public static string TransferFileName(string uri)
    {
        string last = uri.Split('/')[^1];
        int h = 0;
        foreach (char c in last) h = unchecked(31 * h + c);
        return ((uint)h).ToString("x", CultureInfo.InvariantCulture);
    }

    private static bool RulesMatch(XElement condition, Dictionary<string, string> values)
    {
        var rules = condition.Element("Rules");
        if (rules == null) return false;
        foreach (var rule in rules.Elements("Rule"))
        {
            string? type = (string?)rule.Attribute("Type"), key = (string?)rule.Attribute("Key"),
                value = (string?)rule.Attribute("Value"), op = (string?)rule.Attribute("Operator");
            if (type == null || key == null || value == null || op == null) return false;
            if (key == "ClientVersion") continue;
            if (!values.TryGetValue(key, out var actual) || actual.Length == 0 || value.Length == 0) return false;
            bool ok = key is "FirmwareVersion" or "OSVersion" or "FW_VERSION"
                ? CompareVersion(actual, value, op)
                : CompareText(actual, value, op);
            if (!ok) return false;
        }
        return true;
    }

    private static readonly Regex Dotted = new("^[0-9.]+$", RegexOptions.CultureInvariant);

    internal static bool CompareVersion(string a, string b, string op)
    {
        if (!Dotted.IsMatch(a) || !Dotted.IsMatch(b)) return CompareText(a, b, op);
        int c = ParseVersion(a).Zip(ParseVersion(b)).Select(p => p.First.CompareTo(p.Second)).FirstOrDefault(x => x != 0);
        return op switch
        {
            "Equal" => c == 0, "NotEqual" => c != 0, "LessThan" => c < 0, "LessThanEqual" => c <= 0,
            "GreaterThan" => c > 0, "GreaterThanEqual" => c >= 0, _ => false,
        };
    }

    private static int[] ParseVersion(string v)
    {
        var r = new int[4];
        var parts = v.Split('.');
        for (int i = 0; i < Math.Min(4, parts.Length); i++)
            r[i] = int.TryParse(parts[i], NumberStyles.None, CultureInfo.InvariantCulture, out int n)
                ? n : throw new InvalidDataException($"Bad version \"{v}\".");
        return r;
    }

    internal static bool CompareText(string a, string b, string op)
    {
        int Cmp()
        {
            if (long.TryParse(a, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long x) &&
                long.TryParse(b, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out long y)) return x.CompareTo(y);
            if (double.TryParse(a, NumberStyles.Float, CultureInfo.InvariantCulture, out double f) &&
                double.TryParse(b, NumberStyles.Float, CultureInfo.InvariantCulture, out double g)) return f.CompareTo(g);
            return string.CompareOrdinal(a, b);
        }
        return op switch
        {
            "Equal" => a == b, "NotEqual" => a != b,
            "LessThan" => Cmp() < 0, "LessThanEqual" => Cmp() <= 0, "GreaterThan" => Cmp() > 0, "GreaterThanEqual" => Cmp() >= 0,
            "StartWith" => a.StartsWith(b, StringComparison.Ordinal), "NotStartWith" => !a.StartsWith(b, StringComparison.Ordinal),
            "EndWith" => a.EndsWith(b, StringComparison.Ordinal), "NotEndWith" => !a.EndsWith(b, StringComparison.Ordinal),
            "Include" => a.Contains(b, StringComparison.Ordinal), "Exclude" => !a.Contains(b, StringComparison.Ordinal),
            _ => false,
        };
    }

    internal static byte[] DecryptAes(byte[] data)
    {
        using var aes = Aes.Create();
        aes.Key = AesKey;
        return aes.DecryptEcb(data, PaddingMode.None);
    }

    internal static byte[] EncryptAes(byte[] data)
    {
        using var aes = Aes.Create();
        aes.Key = AesKey;
        var padded = new byte[(data.Length + 15) / 16 * 16];
        data.CopyTo(padded, 0);
        return aes.EncryptEcb(padded, PaddingMode.None);
    }

    private static byte[] DecryptTripleDesZeroKey(byte[] data) =>
        throw new InvalidDataException("This firmware information file uses Sony's legacy 3DES encryption, which SC Flow does not support.");

    private static byte[] TrimZeros(byte[] data)
    {
        int n = data.Length;
        while (n > 0 && data[n - 1] == 0) n--;
        return data[..n];
    }

    internal static byte[] Hash(FirmwareDigest d, byte[] data) => d switch
    {
        FirmwareDigest.Md5 => MD5.HashData(data),
        FirmwareDigest.Sha1 => SHA1.HashData(data),
        _ => [],
    };

    internal static string Hex(byte[] b) => Convert.ToHexString(b).ToLowerInvariant();
}
