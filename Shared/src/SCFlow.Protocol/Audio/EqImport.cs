using System.Globalization;
using System.Numerics;
using System.Text.RegularExpressions;

namespace SCFlow.Protocol.Audio;

public static partial class EqImport
{
    public sealed record Filter(char Type, double Fc, double GainDb, double Q);

    private const double SampleRate = 48000;

    public static double? ParseBandHz(string label)
    {
        var m = BandLabel().Match(label.Trim());
        if (!m.Success || !double.TryParse(m.Groups[1].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var v)) return null;
        return m.Groups[2].Value.Length > 0 ? v * 1000 : v;
    }

    public static List<Filter> ParseParametric(string text)
    {
        var list = new List<Filter>();
        foreach (Match m in FilterLine().Matches(text))
        {
            if (!m.Groups[1].Value.Equals("ON", StringComparison.OrdinalIgnoreCase)) continue;
            char type = m.Groups[2].Value.ToUpperInvariant() switch
            {
                "PK" or "PEQ" => 'P', "LS" or "LSC" or "LSQ" => 'L', "HS" or "HSC" or "HSQ" => 'H', _ => '?',
            };
            if (type == '?') continue;
            double fc = Num(m.Groups[3].Value), gain = Num(m.Groups[4].Value);
            double q = m.Groups[5].Success ? Num(m.Groups[5].Value) : 0.707;
            if (fc > 0 && q > 0) list.Add(new Filter(type, fc, gain, q));
        }
        return list;
    }

    public static List<(double Hz, double Db)> ParseGraphic(string text)
    {
        var list = new List<(double, double)>();
        int i = text.IndexOf("GraphicEQ:", StringComparison.OrdinalIgnoreCase);
        if (i < 0) return list;
        string body = text[(i + 10)..];
        int nl = body.IndexOfAny(['\r', '\n']);
        if (nl >= 0) body = body[..nl];
        foreach (var pair in body.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var parts = pair.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 2 && double.TryParse(parts[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var hz) &&
                double.TryParse(parts[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var db) && hz > 0)
                list.Add((hz, db));
        }
        list.Sort((a, b) => a.Item1.CompareTo(b.Item1));
        return list;
    }

    public static double ResponseDb(IReadOnlyList<Filter> filters, double hz)
    {
        double total = 0;
        foreach (var f in filters) total += BiquadDb(f, hz);
        return total;
    }

    private static double BiquadDb(Filter f, double hz)
    {
        double a = Math.Pow(10, f.GainDb / 40), w0 = 2 * Math.PI * Math.Min(f.Fc, SampleRate * 0.49) / SampleRate;
        double cos = Math.Cos(w0), alpha = Math.Sin(w0) / (2 * f.Q), sq = 2 * Math.Sqrt(a) * alpha;
        double b0, b1, b2, a0, a1, a2;
        switch (f.Type)
        {
            case 'L':
                b0 = a * ((a + 1) - (a - 1) * cos + sq); b1 = 2 * a * ((a - 1) - (a + 1) * cos); b2 = a * ((a + 1) - (a - 1) * cos - sq);
                a0 = (a + 1) + (a - 1) * cos + sq; a1 = -2 * ((a - 1) + (a + 1) * cos); a2 = (a + 1) + (a - 1) * cos - sq;
                break;
            case 'H':
                b0 = a * ((a + 1) + (a - 1) * cos + sq); b1 = -2 * a * ((a - 1) + (a + 1) * cos); b2 = a * ((a + 1) + (a - 1) * cos - sq);
                a0 = (a + 1) - (a - 1) * cos + sq; a1 = 2 * ((a - 1) - (a + 1) * cos); a2 = (a + 1) - (a - 1) * cos - sq;
                break;
            default:
                b0 = 1 + alpha * a; b1 = -2 * cos; b2 = 1 - alpha * a;
                a0 = 1 + alpha / a; a1 = -2 * cos; a2 = 1 - alpha / a;
                break;
        }
        double w = 2 * Math.PI * hz / SampleRate;
        var z1 = Complex.FromPolarCoordinates(1, -w);
        var z2 = z1 * z1;
        var h = (b0 + b1 * z1 + b2 * z2) / (a0 + a1 * z1 + a2 * z2);
        return 20 * Math.Log10(Math.Max(h.Magnitude, 1e-9));
    }

    private static double Interpolate(List<(double Hz, double Db)> pts, double hz)
    {
        if (hz <= pts[0].Hz) return pts[0].Db;
        if (hz >= pts[^1].Hz) return pts[^1].Db;
        int i = pts.FindIndex(p => p.Hz >= hz);
        var (x0, y0) = pts[i - 1];
        var (x1, y1) = pts[i];
        double t = (Math.Log(hz) - Math.Log(x0)) / (Math.Log(x1) - Math.Log(x0));
        return y0 + (y1 - y0) * t;
    }

    public static int[]? ToBands(string text, IReadOnlyList<double> bandHz, int min, int max)
    {
        var filters = ParseParametric(text);
        var graphic = filters.Count == 0 ? ParseGraphic(text) : [];
        if (filters.Count == 0 && graphic.Count < 2) return null;

        var gains = new double[bandHz.Count];
        for (int b = 0; b < bandHz.Count; b++)
        {
            double sum = 0;
            for (int k = -2; k <= 2; k++)
            {
                double hz = bandHz[b] * Math.Pow(2, k / 4.0);
                sum += filters.Count > 0 ? ResponseDb(filters, hz) : Interpolate(graphic, hz);
            }
            gains[b] = sum / 5;
        }
        if (gains.Length == 0) return [];
        double over = gains.Max() - max;
        if (over > 0) for (int b = 0; b < gains.Length; b++) gains[b] -= over;
        return gains.Select(g => Math.Clamp((int)Math.Round(g, MidpointRounding.AwayFromZero), min, max)).ToArray();
    }

    private static double Num(string s) => double.Parse(s, NumberStyles.Float, CultureInfo.InvariantCulture);

    [GeneratedRegex(@"^(\d+(?:\.\d+)?)\s*(k)?\s*(?:hz)?$", RegexOptions.IgnoreCase)]
    private static partial Regex BandLabel();

    [GeneratedRegex(@"Filter\s*\d*\s*:\s*(ON|OFF)\s+([A-Z]+)\s+Fc\s+([\d.]+)\s*Hz\s+Gain\s+(-?[\d.]+)\s*dB(?:\s+Q\s+([\d.]+))?", RegexOptions.IgnoreCase)]
    private static partial Regex FilterLine();
}
