using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace SCFlow.App.Services;

public sealed record SonyModel(
    string Name,
    byte ColorCode,
    byte? ModelId,
    byte? ModelNumber,
    bool IsOfficialName,
    string? Category,
    string? ImageUrl,
    string? AnimeUrl,
    int? SourceColor,
    int? HeaderColor1,
    int? HeaderColor2,
    string? ThemeLabel,
    string? TutorialHomePageNumbers,
    string? TutorialPageFilterOnOobe,
    string? WearLeftUrl,
    string? WearRightUrl,
    string? WearCheckLeftUrl,
    string? WearCheckRightUrl);

public sealed record SonyAssets(string? ImagePath, string? AnimePath, SonyModel Model)
{
    public int? HeaderColor1 => Model.HeaderColor1;
    public int? HeaderColor2 => Model.HeaderColor2 ?? Model.HeaderColor1;
    public bool? HeaderIsDark => Model.ThemeLabel switch { "DARK" => true, "LIGHT" => false, _ => null };
    public int? SourceColor => Model.SourceColor is int c && c != SonyModelAssets.NoSourceColor ? c : null;
}

public static class SonyModelAssets
{
    private const string ApiUrl = "https://v1.api.data-gateway.seeds.services/graphql";

    private static readonly string[] Fields =
    [
        "model_id", "model_number", "is_official_model_name", "model_name", "model_color_id",
        "sca_image_image_url", "sca_anime_image_url", "sca_source_color", "model_category",
        "big_header_bg_gradient_color_1", "big_header_bg_gradient_color_2", "big_header_theme_label",
        "tutorial_home_page_numbers", "tutorial_page_filter_displayed_on_oobe",
        "wp_left_image_url", "wp_right_image_url", "wp_check_left_image_url", "wp_check_right_image_url",
    ];

    private static readonly string Query =
        "{\"query\":\"query GetAllCloudModelInfos { HPC { getAllCloudModelInfos { " + string.Join(' ', Fields) + " } } }\"}";

    private const string SchemaMarker = "\"model_category\"";

    internal const int NoSourceColor = unchecked((int)0xFF494948);

    private static readonly string Folder =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SCFlow", "models");
    private static readonly string ListFile = Path.Combine(Folder, "model_list.json");
    private static readonly string GoneFile = Path.Combine(Folder, "service_gone");
    private static readonly TimeSpan ListMaxAge = TimeSpan.FromDays(1);

    private static readonly HttpClient Http = CreateClient();

    private static HttpClient CreateClient()
    {
        var c = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        c.DefaultRequestHeaders.UserAgent.ParseAdd("okhttp/4.12.0");
        return c;
    }
    private static string? _apiKey;
    private static List<SonyModel>? _models;
    private static readonly SemaphoreSlim Gate = new(1, 1);

    public static async Task<SonyAssets?> GetAsync(string modelName, byte colorCode, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(modelName)) return null;
        await Gate.WaitAsync(ct);
        try
        {
            await EnsureModelListAsync(ct);
            if (_models == null) return null;

            var model = Find(_models, modelName, colorCode);
            if (model == null) return null;

            var imageUrl = model.ImageUrl ?? FindExact(_models, model.Name, 0)?.ImageUrl;
            string? imagePath = await DownloadAsync(imageUrl, ct);
            string? animePath = await DownloadAsync(model.AnimeUrl, ct);
            return new SonyAssets(imagePath, animePath, model);
        }
        catch { return null; }
        finally { Gate.Release(); }
    }

    public static string? GetModelName(byte modelId, byte modelNumber) =>
        _models?.OrderByDescending(m => m.IsOfficialName).ThenBy(m => m.ColorCode)
            .FirstOrDefault(m => m.ModelId == modelId && m.ModelNumber == modelNumber)?.Name;

    internal static SonyModel? Find(IReadOnlyList<SonyModel> models, string modelName, byte colorCode)
    {
        var name = ResolveName(models, modelName);
        if (name == null) return null;
        return FindExact(models, name, colorCode) ?? FindExact(models, name, 0)
            ?? models.FirstOrDefault(m => m.Name == name && (m.AnimeUrl != null || m.ImageUrl != null))
            ?? models.First(m => m.Name == name);
    }

    private static SonyModel? FindExact(IReadOnlyList<SonyModel> models, string name, byte colorCode) =>
        models.FirstOrDefault(m => m.Name == name && m.ColorCode == colorCode);

    private static string? ResolveName(IReadOnlyList<SonyModel> models, string modelName)
    {
        if (modelName.Contains("(h.ear)", StringComparison.OrdinalIgnoreCase) || modelName.Contains("(h.ear ", StringComparison.OrdinalIgnoreCase))
            modelName = modelName.Split(' ')[0];

        var key = Normalize(modelName);
        if (key.Length == 0) return null;
        var exact = models.FirstOrDefault(m => Normalize(m.Name) == key);
        if (exact != null) return exact.Name;

        return models.Select(m => m.Name).Distinct()
                   .Where(n => Normalize(n).Contains(key)).OrderBy(n => Normalize(n).Length).FirstOrDefault()
            ?? models.Select(m => m.Name).Distinct()
                   .Where(n => Normalize(n).Length > 0 && key.Contains(Normalize(n))).OrderByDescending(n => Normalize(n).Length).FirstOrDefault();
    }

    private static string Normalize(string s) => new string(s.Where(c => !char.IsWhiteSpace(c)).ToArray()).ToUpperInvariant();

    private static async Task EnsureModelListAsync(CancellationToken ct)
    {
        if (_models != null) return;

        string? cached = null;
        if (File.Exists(ListFile)) try { cached = await File.ReadAllTextAsync(ListFile, ct); } catch { }
        List<SonyModel>? cachedModels = null;
        if (cached != null) try { cachedModels = Parse(cached); } catch { }

        bool fresh = cachedModels is { Count: > 0 } && cached!.Contains(SchemaMarker)
                     && DateTime.UtcNow - File.GetLastWriteTimeUtc(ListFile) < ListMaxAge;
        if (fresh || File.Exists(GoneFile)) { _models = cachedModels; return; }

        var key = GetApiKey();
        if (key == null) { _models = cachedModels; return; }

        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Post, ApiUrl)
            { Content = new StringContent(Query, Encoding.UTF8, "application/json") };
            req.Headers.Add("x-api-key", key);
            using var resp = await Http.SendAsync(req, ct);
            var json = await resp.Content.ReadAsStringAsync(ct);

            if (resp.StatusCode == HttpStatusCode.Gone || IsServiceGone(json))
            {
                Directory.CreateDirectory(Folder);
                await File.WriteAllTextAsync(GoneFile, DateTime.UtcNow.ToString("O"), ct);
            }
            else if (resp.IsSuccessStatusCode && Parse(json) is { Count: > 0 } parsed)
            {
                _models = parsed;
                Directory.CreateDirectory(Folder);
                await File.WriteAllTextAsync(ListFile, json, ct);
                return;
            }
            else if ((resp.StatusCode == HttpStatusCode.TooManyRequests || (int)resp.StatusCode / 100 == 5) && File.Exists(ListFile))
            {
                File.SetLastWriteTimeUtc(ListFile, DateTime.UtcNow);
            }
        }
        catch { }
        _models = cachedModels;
    }

    private static bool IsServiceGone(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("errors", out var errs) || errs.ValueKind != JsonValueKind.Array) return false;
            foreach (var e in errs.EnumerateArray())
                if (e.TryGetProperty("extensions", out var ext) && ext.TryGetProperty("code", out var code)
                    && code.ValueKind == JsonValueKind.String && code.GetString() == "APP_GRAPH_GONE")
                    return true;
        }
        catch { }
        return false;
    }

    internal static List<SonyModel>? Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        if (!doc.RootElement.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Object ||
            !data.TryGetProperty("HPC", out var hpc) || hpc.ValueKind != JsonValueKind.Object ||
            !hpc.TryGetProperty("getAllCloudModelInfos", out var arr) || arr.ValueKind != JsonValueKind.Array)
            return null;

        var list = new List<SonyModel>(arr.GetArrayLength());
        foreach (var e in arr.EnumerateArray())
        {
            string? name = Str(e, "model_name");
            if (string.IsNullOrEmpty(name)) continue;
            if (Dec(Str(e, "model_color_id")) is not byte color) continue;
            list.Add(new SonyModel(
                name, color, Dec(Str(e, "model_id")), Dec(Str(e, "model_number")),
                Str(e, "is_official_model_name") is { } off && off != "0" && off.Length > 0,
                Text(e, "model_category"),
                Text(e, "sca_image_image_url"), Text(e, "sca_anime_image_url"),
                Argb(Str(e, "sca_source_color")),
                Argb(Str(e, "big_header_bg_gradient_color_1")), Argb(Str(e, "big_header_bg_gradient_color_2")),
                Text(e, "big_header_theme_label"),
                Text(e, "tutorial_home_page_numbers"), Text(e, "tutorial_page_filter_displayed_on_oobe"),
                Text(e, "wp_left_image_url"), Text(e, "wp_right_image_url"),
                Text(e, "wp_check_left_image_url"), Text(e, "wp_check_right_image_url")));
        }
        return list;

        static string? Str(JsonElement e, string n) => e.TryGetProperty(n, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        static string? Text(JsonElement e, string n) { var s = Str(e, n); return string.IsNullOrWhiteSpace(s) ? null : s; }
        static byte? Dec(string? s)
        {
            if (string.IsNullOrWhiteSpace(s)) return null;
            try
            {
                if (s.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) return Convert.ToByte(s[2..], 16);
                if (s.StartsWith('#')) return Convert.ToByte(s[1..], 16);
                return byte.Parse(s);
            }
            catch { return null; }
        }
        static int? Argb(string? s)
        {
            if (string.IsNullOrWhiteSpace(s)) return null;
            s = s.TrimStart('#');
            if (s.Length == 6) s = "FF" + s;
            return s.Length == 8 && uint.TryParse(s, System.Globalization.NumberStyles.HexNumber, null, out var v) ? unchecked((int)v) : null;
        }
    }

    private static async Task<string?> DownloadAsync(string? url, CancellationToken ct)
    {
        if (string.IsNullOrEmpty(url)) return null;
        try
        {
            Directory.CreateDirectory(Folder);
            var name = Path.GetFileName(new Uri(url).LocalPath);
            if (string.IsNullOrEmpty(name)) name = Convert.ToHexString(System.Security.Cryptography.MD5.HashData(Encoding.UTF8.GetBytes(url))) + ".png";
            var target = Path.Combine(Folder, name);
            if (File.Exists(target) && new FileInfo(target).Length > 0) return target;

            var bytes = await Http.GetByteArrayAsync(url, ct);
            if (bytes.Length == 0) return null;
            var tmp = target + ".tmp";
            await File.WriteAllBytesAsync(tmp, bytes, ct);
            File.Move(tmp, target, overwrite: true);
            return target;
        }
        catch { return null; }
    }

    private const string KeyLibraryResource = "SCFlow.Sony.libcloudmodelinfo.so";

    private static string? GetApiKey()
    {
        if (_apiKey != null) return _apiKey;
        try
        {
            using var stream = typeof(SonyModelAssets).Assembly.GetManifestResourceStream(KeyLibraryResource);
            if (stream == null) return null;
            using var ms = new MemoryStream();
            stream.CopyTo(ms);
            _apiKey = KeyFromBytes(ms.ToArray());
        }
        catch { }
        return _apiKey;
    }

    private static string? KeyFromBytes(byte[] bytes)
    {
        var sb = new StringBuilder();
        var found = new List<string>();
        foreach (var b in bytes)
        {
            if (b >= 0x20 && b < 0x7F) sb.Append((char)b);
            else { if (sb.Length >= 4) Consider(sb.ToString(), found); sb.Clear(); }
        }
        if (sb.Length >= 4) Consider(sb.ToString(), found);
        return found.FirstOrDefault();

        static void Consider(string s, List<string> found)
        {
            foreach (Match m in Regex.Matches(s, "[A-Za-z0-9]{32}"))
            {
                var v = m.Value;
                if (v.Any(char.IsLower) && v.Any(char.IsUpper) && v.Any(char.IsDigit) && !found.Contains(v))
                    found.Add(v);
            }
        }
    }
}
