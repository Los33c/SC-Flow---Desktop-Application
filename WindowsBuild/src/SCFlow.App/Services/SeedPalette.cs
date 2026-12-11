using System.Windows;
using System.Windows.Media;

namespace SCFlow.App.Services;

public static class SeedPalette
{
    private const double PrimaryChroma = 36;

    public static ResourceDictionary BuildOverrides(ResourceDictionary theme, Color seed)
    {
        double hue = Hct.From(seed).Hue;
        var result = new ResourceDictionary();
        foreach (var key in theme.Keys.OfType<string>())
        {
            if (!IsAccentKey(key, out bool tintOnly)) continue;
            Color Map(Color c) => Retint(c, hue, tintOnly);
            switch (theme[key])
            {
                case Color c: result[key] = Map(c); break;
                case SolidColorBrush b:
                    var sb = new SolidColorBrush(Map(b.Color)) { Opacity = b.Opacity };
                    sb.Freeze();
                    result[key] = sb;
                    break;
                case LinearGradientBrush g:
                    var lg = g.Clone();
                    foreach (var stop in lg.GradientStops) stop.Color = Map(stop.Color);
                    lg.Freeze();
                    result[key] = lg;
                    break;
            }
        }
        return result;
    }

    private static bool IsAccentKey(string key, out bool tintOnly)
    {
        tintOnly = key is "Sc.HeaderTopColor" or "Sc.HeaderBrush";
        return tintOnly || key.Contains("Accent", StringComparison.Ordinal)
            || key.StartsWith("Slider", StringComparison.Ordinal) || key.StartsWith("ProgressBar", StringComparison.Ordinal);
    }

    internal static Color Retint(Color c, double hue, bool keepChroma)
    {
        var hct = Hct.From(c);
        if (hct.Chroma < 4 && !keepChroma) return c;
        var mapped = Hct.ToColor(hue, keepChroma ? hct.Chroma : PrimaryChroma, hct.Tone);
        return Color.FromArgb(c.A, mapped.R, mapped.G, mapped.B);
    }
}

internal readonly record struct Hct(double Hue, double Chroma, double Tone)
{
    public static Hct From(Color c)
    {
        var (x, y, z) = Xyz(Linear(c.R), Linear(c.G), Linear(c.B));
        var (h, ch) = Cam16(x, y, z);
        return new Hct(h, ch, LstarFromY(y));
    }

    public static Color ToColor(double hue, double chroma, double tone)
    {
        if (tone <= 0.5) return Colors.Black;
        if (tone >= 99.5) return Colors.White;

        double theta = FindAngle(hue, tone, 20, 0, 360, 3);
        double c = MaxChroma(theta, tone, chroma);
        if (c > 0) theta = FindAngle(hue, tone, Math.Max(c, 1), theta - 6, theta + 6, 0.5);
        c = MaxChroma(theta, tone, chroma);
        var (r, g, b) = LabToLinearRgb(tone, c * Math.Cos(theta * Math.PI / 180), c * Math.Sin(theta * Math.PI / 180));
        return Color.FromRgb(Gamma(r), Gamma(g), Gamma(b));
    }

    private static double FindAngle(double hue, double tone, double labChroma, double from, double to, double step)
    {
        double best = from, bestDiff = double.MaxValue;
        for (double t = from; t <= to; t += step)
        {
            double d = HueDiff(HueAt(t, tone, labChroma), hue);
            if (d < bestDiff) { bestDiff = d; best = t; }
        }
        double lo = best - step, hi = best + step;
        for (int i = 0; i < 40; i++)
        {
            double m1 = lo + (hi - lo) / 3, m2 = hi - (hi - lo) / 3;
            if (HueDiff(HueAt(m1, tone, labChroma), hue) < HueDiff(HueAt(m2, tone, labChroma), hue)) hi = m2; else lo = m1;
        }
        return (lo + hi) / 2;
    }

    private static double MaxChroma(double theta, double tone, double targetChroma)
    {
        double rad = theta * Math.PI / 180, lo = 0, hi = 160;
        for (int i = 0; i < 40; i++)
        {
            double mid = (lo + hi) / 2, a = mid * Math.Cos(rad), b = mid * Math.Sin(rad);
            var (r, g, bl) = LabToLinearRgb(tone, a, b);
            bool ok = InGamut(r) && InGamut(g) && InGamut(bl) && Cam16(LabToXyz(tone, a, b)).Chroma <= targetChroma;
            if (ok) lo = mid; else hi = mid;
        }
        return lo;
    }

    private static double HueAt(double theta, double tone, double labChroma)
    {
        double rad = theta * Math.PI / 180;
        return Cam16(LabToXyz(tone, labChroma * Math.Cos(rad), labChroma * Math.Sin(rad))).Hue;
    }

    private static double HueDiff(double a, double b) { double d = Math.Abs(a - b) % 360; return d > 180 ? 360 - d : d; }
    private static bool InGamut(double v) => v >= -1e-4 && v <= 1 + 1e-4;

    private static readonly double[] White = [95.047, 100.0, 108.883];

    private static double Linear(byte v)
    {
        double c = v / 255.0;
        return (c <= 0.040449936 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4)) * 100;
    }

    private static byte Gamma(double linear)
    {
        double c = Math.Clamp(linear, 0, 1);
        c = c <= 0.0031308 ? c * 12.92 : 1.055 * Math.Pow(c, 1 / 2.4) - 0.055;
        return (byte)Math.Round(Math.Clamp(c, 0, 1) * 255);
    }

    private static (double, double, double) Xyz(double r, double g, double b) =>
        (0.41233895 * r + 0.35762064 * g + 0.18051042 * b,
         0.2126 * r + 0.7152 * g + 0.0722 * b,
         0.01932141 * r + 0.11916382 * g + 0.95034478 * b);

    private static double LstarFromY(double y)
    {
        double t = y / 100;
        return t > 216.0 / 24389 ? 116 * Math.Cbrt(t) - 16 : 24389.0 / 27 * t;
    }

    private static (double X, double Y, double Z) LabToXyz(double l, double a, double b)
    {
        double fy = (l + 16) / 116, fx = fy + a / 500, fz = fy - b / 200;
        static double Inv(double t) { double t3 = t * t * t; return t3 > 216.0 / 24389 ? t3 : (116 * t - 16) / (24389.0 / 27); }
        return (Inv(fx) * White[0], Inv(fy) * White[1], Inv(fz) * White[2]);
    }

    private static (double, double, double) LabToLinearRgb(double l, double a, double b)
    {
        var (x, y, z) = LabToXyz(l, a, b);
        x /= 100; y /= 100; z /= 100;
        return (3.2413774792388685 * x - 1.5376652402851851 * y - 0.49885366846268053 * z,
                -0.9691452513005321 * x + 1.8758853451067872 * y + 0.04156585616912061 * z,
                0.05562093689691305 * x - 0.20395524564742123 * y + 1.0571799111220335 * z);
    }

    private static readonly double Fl, Nbb, Z, C, Nc, Aw, N;
    private static readonly double[] RgbD;

    static Hct()
    {
        double la = 200 / Math.PI * YFromLstar(50) / 100;
        double rW = 0.401288 * White[0] + 0.650173 * White[1] - 0.051461 * White[2];
        double gW = -0.250268 * White[0] + 1.204414 * White[1] + 0.045854 * White[2];
        double bW = -0.002079 * White[0] + 0.048952 * White[1] + 0.953127 * White[2];
        const double f = 1.0;
        C = 0.69;
        Nc = f;
        double d = Math.Clamp(f * (1 - 1 / 3.6 * Math.Exp((-la - 42) / 92)), 0, 1);
        RgbD = [d * (100 / rW) + 1 - d, d * (100 / gW) + 1 - d, d * (100 / bW) + 1 - d];
        double k = 1 / (5 * la + 1), k4 = k * k * k * k, k4F = 1 - k4;
        Fl = k4 * la + 0.1 * k4F * k4F * Math.Cbrt(5 * la);
        N = YFromLstar(50) / White[1];
        Z = 1.48 + Math.Sqrt(N);
        Nbb = 0.725 / Math.Pow(N, 0.2);
        double[] af = [Math.Pow(Fl * RgbD[0] * rW / 100, 0.42), Math.Pow(Fl * RgbD[1] * gW / 100, 0.42), Math.Pow(Fl * RgbD[2] * bW / 100, 0.42)];
        double[] a = af.Select(v => 400 * v / (v + 27.13)).ToArray();
        Aw = (2 * a[0] + a[1] + 0.05 * a[2]) * Nbb;
    }

    private static double YFromLstar(double l)
    {
        double ft = (l + 16) / 116, ft3 = ft * ft * ft;
        return 100 * (ft3 > 216.0 / 24389 ? ft3 : l / (24389.0 / 27));
    }

    private static (double Hue, double Chroma) Cam16((double X, double Y, double Z) xyz) => Cam16(xyz.X, xyz.Y, xyz.Z);

    private static (double Hue, double Chroma) Cam16(double x, double y, double z)
    {
        double rC = 0.401288 * x + 0.650173 * y - 0.051461 * z;
        double gC = -0.250268 * x + 1.204414 * y + 0.045854 * z;
        double bC = -0.002079 * x + 0.048952 * y + 0.953127 * z;
        static double Adapt(double v)
        {
            double af = Math.Pow(Fl * Math.Abs(v) / 100, 0.42);
            return Math.Sign(v) * 400 * af / (af + 27.13);
        }
        double rA = Adapt(RgbD[0] * rC), gA = Adapt(RgbD[1] * gC), bA = Adapt(RgbD[2] * bC);
        double a = (11 * rA - 12 * gA + bA) / 11, b = (rA + gA - 2 * bA) / 9;
        double u = (20 * rA + 20 * gA + 21 * bA) / 20, p2 = (40 * rA + 20 * gA + bA) / 20;
        double hue = Math.Atan2(b, a) * 180 / Math.PI;
        if (hue < 0) hue += 360; else if (hue >= 360) hue -= 360;
        double j = 100 * Math.Pow(Math.Max(p2 * Nbb, 0) / Aw, C * Z);
        double huePrime = hue < 20.14 ? hue + 360 : hue;
        double eHue = 0.25 * (Math.Cos(huePrime * Math.PI / 180 + 2) + 3.8);
        double p1 = 50000.0 / 13 * eHue * Nc * Nbb;
        double t = p1 * Math.Sqrt(a * a + b * b) / (u + 0.305);
        double alpha = Math.Pow(t, 0.9) * Math.Pow(1.64 - Math.Pow(0.29, N), 0.73);
        return (hue, alpha * Math.Sqrt(j / 100));
    }
}
