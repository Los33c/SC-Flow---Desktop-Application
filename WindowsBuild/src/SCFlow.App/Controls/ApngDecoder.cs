using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SCFlow.App.Controls;

public sealed record ApngFrame(BitmapSource Image, TimeSpan Delay);

public sealed record ApngAnimation(int Width, int Height, int PlayCount, IReadOnlyList<ApngFrame> Frames);

public static class ApngDecoder
{
    private static readonly byte[] Signature = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };

    public static bool IsPng(byte[] data) => data.Length >= 8 && data.AsSpan(0, 8).SequenceEqual(Signature);

    public static ApngAnimation Decode(byte[] data, int maxDimension = 0)
    {
        if (!IsPng(data)) throw new InvalidDataException("Not a PNG.");

        byte[]? ihdr = null;
        var shared = new List<(string Type, byte[] Bytes)>();
        int width = 0, height = 0, playCount = 1;

        var rawFrames = new List<RawFrame>();
        RawFrame? current = null;
        var dataChunks = new List<byte[]>();
        bool sawFctl = false;

        int pos = 8;
        while (pos + 8 <= data.Length)
        {
            int len = ReadBe(data, pos);
            string type = System.Text.Encoding.ASCII.GetString(data, pos + 4, 4);
            int dataStart = pos + 8;
            if (dataStart + len + 4 > data.Length) break;

            switch (type)
            {
                case "IHDR":
                    ihdr = data[dataStart..(dataStart + len)];
                    width = ReadBe(data, dataStart);
                    height = ReadBe(data, dataStart + 4);
                    break;
                case "acTL":
                    playCount = ReadBe(data, dataStart + 4);
                    break;
                case "PLTE" or "tRNS" or "gAMA" or "cHRM" or "sRGB" or "iCCP" or "sBIT" or "bKGD" or "pHYs":
                    shared.Add((type, data[dataStart..(dataStart + len)]));
                    break;
                case "fcTL":
                    if (current != null) { current.DataChunks = dataChunks; rawFrames.Add(current); dataChunks = new List<byte[]>(); }
                    sawFctl = true;
                    current = new RawFrame
                    {
                        W = ReadBe(data, dataStart + 4),
                        H = ReadBe(data, dataStart + 8),
                        X = ReadBe(data, dataStart + 12),
                        Y = ReadBe(data, dataStart + 16),
                        DelayNum = (data[dataStart + 20] << 8) | data[dataStart + 21],
                        DelayDen = (data[dataStart + 22] << 8) | data[dataStart + 23],
                        Dispose = data[dataStart + 24],
                        Blend = data[dataStart + 25],
                    };
                    break;
                case "IDAT":
                    if (sawFctl) dataChunks.Add(data[dataStart..(dataStart + len)]);
                    break;
                case "fdAT":
                    dataChunks.Add(data[(dataStart + 4)..(dataStart + len)]);
                    break;
                case "IEND":
                    if (current != null) { current.DataChunks = dataChunks; rawFrames.Add(current); current = null; }
                    break;
            }
            pos = dataStart + len + 4;
            if (type == "IEND") break;
        }

        if (ihdr == null) throw new InvalidDataException("PNG has no IHDR.");

        double scale = maxDimension > 0 && Math.Max(width, height) > maxDimension
            ? (double)maxDimension / Math.Max(width, height) : 1.0;

        if (rawFrames.Count == 0)
        {
            var still = Scale(Load(data), scale);
            return new ApngAnimation(width, height, 1, new[] { new ApngFrame(still, TimeSpan.Zero) });
        }

        var frames = new List<ApngFrame>(rawFrames.Count);
        var canvas = new byte[width * height * 4];
        byte[]? prevSnapshot = null;

        foreach (var f in rawFrames)
        {
            if (f.DataChunks.Count == 0) continue;
            var framePng = BuildStandalonePng(ihdr, shared, f.W, f.H, f.DataChunks);
            var bmp = ToBgra(Load(framePng));
            var fpx = new byte[f.W * f.H * 4];
            bmp.CopyPixels(fpx, f.W * 4, 0);

            if (f.Dispose == 2) prevSnapshot = (byte[])canvas.Clone();

            Composite(canvas, width, height, fpx, f.X, f.Y, f.W, f.H, f.Blend == 0);

            BitmapSource frame = BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, (byte[])canvas.Clone(), width * 4);
            frame = Scale(frame, scale);
            frame.Freeze();
            int ms = (int)Math.Round(1000.0 * f.DelayNum / (f.DelayDen == 0 ? 100 : f.DelayDen));
            frames.Add(new ApngFrame(frame, TimeSpan.FromMilliseconds(Math.Max(10, ms))));

            switch (f.Dispose)
            {
                case 1: ClearRegion(canvas, width, f.X, f.Y, f.W, f.H); break;
                case 2: if (prevSnapshot != null) canvas = prevSnapshot; break;
            }
        }

        return new ApngAnimation(width, height, playCount, frames);
    }

    private static void Composite(byte[] canvas, int cw, int ch, byte[] src, int x, int y, int w, int h, bool source)
    {
        for (int row = 0; row < h; row++)
        {
            int cy = y + row;
            if (cy < 0 || cy >= ch) continue;
            for (int col = 0; col < w; col++)
            {
                int cx = x + col;
                if (cx < 0 || cx >= cw) continue;
                int s = (row * w + col) * 4;
                int d = (cy * cw + cx) * 4;
                byte sa = src[s + 3];
                if (source || sa == 255)
                {
                    canvas[d] = src[s]; canvas[d + 1] = src[s + 1]; canvas[d + 2] = src[s + 2]; canvas[d + 3] = sa;
                }
                else if (sa > 0)
                {
                    int ia = 255 - sa;
                    byte da = canvas[d + 3];
                    int outA = sa + da * ia / 255;
                    if (outA == 0) { canvas[d] = canvas[d + 1] = canvas[d + 2] = canvas[d + 3] = 0; continue; }
                    canvas[d] = (byte)((src[s] * sa + canvas[d] * da * ia / 255) / outA);
                    canvas[d + 1] = (byte)((src[s + 1] * sa + canvas[d + 1] * da * ia / 255) / outA);
                    canvas[d + 2] = (byte)((src[s + 2] * sa + canvas[d + 2] * da * ia / 255) / outA);
                    canvas[d + 3] = (byte)outA;
                }
            }
        }
    }

    private static void ClearRegion(byte[] canvas, int cw, int x, int y, int w, int h)
    {
        for (int row = 0; row < h; row++)
        {
            int d = ((y + row) * cw + x) * 4;
            if (d < 0 || d + w * 4 > canvas.Length) continue;
            Array.Clear(canvas, d, w * 4);
        }
    }

    private static byte[] BuildStandalonePng(byte[] ihdrOriginal, List<(string Type, byte[] Bytes)> shared, int w, int h, List<byte[]> idat)
    {
        var ihdr = (byte[])ihdrOriginal.Clone();
        WriteBe(ihdr, 0, w);
        WriteBe(ihdr, 4, h);

        using var ms = new MemoryStream();
        ms.Write(Signature);
        WriteChunk(ms, "IHDR", ihdr);
        foreach (var (type, bytes) in shared) WriteChunk(ms, type, bytes);
        foreach (var chunk in idat) WriteChunk(ms, "IDAT", chunk);
        WriteChunk(ms, "IEND", Array.Empty<byte>());
        return ms.ToArray();
    }

    private static void WriteChunk(Stream s, string type, byte[] data)
    {
        Span<byte> lenBuf = stackalloc byte[4];
        WriteBe(lenBuf, 0, data.Length);
        s.Write(lenBuf);
        var typeBytes = System.Text.Encoding.ASCII.GetBytes(type);
        s.Write(typeBytes);
        s.Write(data);
        uint crc = Crc32(typeBytes, data);
        WriteBe(lenBuf, 0, (int)crc);
        s.Write(lenBuf);
    }

    private static BitmapSource Load(byte[] png)
    {
        using var ms = new MemoryStream(png);
        var dec = new PngBitmapDecoder(ms, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        return dec.Frames[0];
    }

    private static BitmapSource Scale(BitmapSource src, double scale)
    {
        if (scale >= 0.999) { if (src.CanFreeze && !src.IsFrozen) src.Freeze(); return src; }
        var t = new TransformedBitmap(src, new ScaleTransform(scale, scale));
        t.Freeze();
        return t;
    }

    private static BitmapSource ToBgra(BitmapSource src) =>
        src.Format == PixelFormats.Bgra32 ? src : new FormatConvertedBitmap(src, PixelFormats.Bgra32, null, 0);

    private static int ReadBe(byte[] b, int o) => (b[o] << 24) | (b[o + 1] << 16) | (b[o + 2] << 8) | b[o + 3];
    private static void WriteBe(Span<byte> b, int o, int v) { b[o] = (byte)(v >> 24); b[o + 1] = (byte)(v >> 16); b[o + 2] = (byte)(v >> 8); b[o + 3] = (byte)v; }

    private static readonly uint[] CrcTable = BuildCrcTable();
    private static uint[] BuildCrcTable()
    {
        var t = new uint[256];
        for (uint n = 0; n < 256; n++)
        {
            uint c = n;
            for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320 ^ (c >> 1) : c >> 1;
            t[n] = c;
        }
        return t;
    }

    private static uint Crc32(byte[] type, byte[] data)
    {
        uint c = 0xFFFFFFFF;
        foreach (var b in type) c = CrcTable[(c ^ b) & 0xFF] ^ (c >> 8);
        foreach (var b in data) c = CrcTable[(c ^ b) & 0xFF] ^ (c >> 8);
        return c ^ 0xFFFFFFFF;
    }

    private sealed class RawFrame
    {
        public int W, H, X, Y, DelayNum, DelayDen;
        public byte Dispose, Blend;
        public List<byte[]> DataChunks = new();
    }
}
