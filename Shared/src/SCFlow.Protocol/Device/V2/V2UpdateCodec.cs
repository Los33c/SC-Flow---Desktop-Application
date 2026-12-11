using System.Buffers.Binary;
using System.Text;

namespace SCFlow.Protocol.Device.V2;

public static class V2UpdateCodec
{
    public const byte GetCap = 0x30, RetCap = 0x31, GetStatus = 0x32, RetStatus = 0x33, SetStatus = 0x34, NtfyStatus = 0x35,
        GetParam = 0x36, RetParam = 0x37, SetParam = 0x38, NtfyParam = 0x39, TransferData = 0x3E, NtfyMessage = 0x3F;

    public const byte TypeMtk = 0x02, TypeMtkAuto = 0x04, TypeMtkRepair = 0x05, TypeMtkAcCheck = 0x06, TypeMcApp = 0x07,
        TypeTandem = 0x10, TypeTandemMode = 0x11, TypeTandemTransfer = 0x12, TypeTandemExecute = 0x13;

    public const byte CmdEnter = 0x01, CmdExit = 0x02, CmdStartTransfer = 0x03, CmdFinishTransfer = 0x04,
        CmdCancelTransfer = 0x05, CmdExecute = 0x06;

    public const byte ResultOk = 0x00, ResultOther = 0x01, ResultIllegalState = 0x02, ResultIllegalArgs = 0x03,
        ResultNoNeedOfTransfer = 0x04, ResultTransferIncomplete = 0x05, ResultNeedPower = 0x06, ResultTooHot = 0x07;

    public const byte StatusInvalid = 0x00, StatusIdle = 0x01, StatusNotReady = 0x02, StatusReceiving = 0x03, StatusUpdating = 0x04;

    public const byte MacNone = 0x00, MacMd5 = 0x01, MacSha1 = 0x02;

    public const byte MessageUpdateCompleted = 0x01;

    public sealed record UpdateParams(byte Type, string CategoryId, string ServiceId, string Nation, string Language,
        string SerialNumber, int BatteryThreshold, int InterruptBatteryThreshold, string UniqueId);

    public static UpdateParams? ParseParams(ReadOnlySpan<byte> p)
    {
        if (p.Length < 2 || p[0] != RetParam) return null;
        int i = 2;
        if (Str(p, ref i) is not { } cat || Str(p, ref i) is not { } svc || Str(p, ref i) is not { } nation ||
            Str(p, ref i) is not { } lang || Str(p, ref i) is not { } serial || i + 2 > p.Length) return null;
        int batt = p[i++], intr = p[i++];
        if (Str(p, ref i) is not { } uid) return null;
        return new UpdateParams(p[1], cat, svc, nation, lang, serial, batt, intr, uid);
    }

    public sealed record MtkCapability(bool Resumable, bool TrueWireless, bool BackgroundTransfer, bool AcConnectionCheck = false);

    public static MtkCapability? ParseMtkCapability(ReadOnlySpan<byte> p)
    {
        if (p.Length < 6 || p[0] != RetCap || p.Length != p[2] + 3) return null;
        if (p[3] > 1 || p[4] > 1 || p[5] > 1) return null;
        return new MtkCapability(p[3] == 0, p[4] == 0, p[5] == 0, p[1] == TypeMtkAcCheck && p.Length >= 7 && p[6] == 0);
    }

    public static byte[] SetUpdateMode(byte type, bool on) => [SetStatus, type, on ? (byte)0 : (byte)1];

    public static bool? ParseUpdateMode(ReadOnlySpan<byte> p, byte type) =>
        p.Length >= 3 && p[0] is NtfyStatus or RetStatus && p[1] == type && p[2] <= 1 ? p[2] == 0 : null;

    public static byte[] GetTandemStatus() => [GetStatus, TypeTandem];
    public static byte[] Mode(byte command) => [SetParam, TypeTandemMode, command];

    public static byte[] StartTransfer(string version, string fileName, byte macType, string mac)
    {
        var mb = Encoding.ASCII.GetBytes(mac);
        int expected = macType switch { MacNone => 0, MacMd5 => 32, MacSha1 => 40, _ => -1 };
        if (mb.Length != expected) throw new ArgumentException("The firmware MAC does not match its type.", nameof(mac));
        return [SetParam, TypeTandemTransfer, CmdStartTransfer, .. Bytes(version, 32), 0x00, 0x01, .. Bytes(fileName, 32),
            macType, (byte)mb.Length, .. mb];
    }

    public static byte[] Data(int offset, ReadOnlySpan<byte> chunk)
    {
        if (offset < 0 || chunk.Length == 0) throw new ArgumentOutOfRangeException(nameof(offset));
        var b = new byte[10 + chunk.Length];
        b[0] = TransferData; b[1] = TypeTandemTransfer;
        BinaryPrimitives.WriteInt32BigEndian(b.AsSpan(2), offset);
        BinaryPrimitives.WriteInt32BigEndian(b.AsSpan(6), chunk.Length);
        chunk.CopyTo(b.AsSpan(10));
        return b;
    }

    public static byte[] Execute(string version, IReadOnlyList<string> fileNames)
    {
        if (fileNames.Count is 0 or > 31) throw new ArgumentException("1–31 firmware files.", nameof(fileNames));
        var list = fileNames.SelectMany(n => Bytes(n, 32)).ToArray();
        return [SetParam, TypeTandemExecute, CmdExecute, .. Bytes(version, 32), (byte)fileNames.Count, .. list];
    }

    public static (byte Command, byte Result)? ParseModeResult(ReadOnlySpan<byte> p) =>
        p.Length == 4 && p[0] == NtfyParam && p[1] == TypeTandemMode ? (p[2], p[3]) : null;

    public sealed record StartResult(byte Result, int MaxPacketSize, int ResumeOffset);

    public static StartResult? ParseStartResult(ReadOnlySpan<byte> p) =>
        p.Length == 12 && p[0] == NtfyParam && p[1] == TypeTandemTransfer && p[2] == CmdStartTransfer
            ? new StartResult(p[3], BinaryPrimitives.ReadInt32BigEndian(p[4..]), BinaryPrimitives.ReadInt32BigEndian(p[8..])) : null;

    public static (byte Result, int Seconds)? ParseExecuteResult(ReadOnlySpan<byte> p) =>
        p.Length == 6 && p[0] == NtfyParam && p[1] == TypeTandemExecute && p[2] == CmdExecute
            ? (p[3], BinaryPrimitives.ReadUInt16BigEndian(p[4..])) : null;

    public static byte? ParseTandemStatus(ReadOnlySpan<byte> p) =>
        p.Length == 3 && p[0] is RetStatus or NtfyStatus && p[1] == TypeTandem ? p[2] : null;

    public static byte? ParseMessage(ReadOnlySpan<byte> p) =>
        p.Length >= 4 && p[0] == NtfyMessage && p[1] == TypeTandem && p.Length == p[3] + 4 ? p[2] : null;

    public static string ResultText(byte r) => r switch
    {
        ResultOk => "OK", ResultOther => "The headset reported an error", ResultIllegalState => "The headset was not ready",
        ResultIllegalArgs => "The headset rejected the request", ResultNoNeedOfTransfer => "The headset already has this file",
        ResultTransferIncomplete => "The transfer was incomplete",
        ResultNeedPower => "Connect the headset (or its case) to power and charge it, then try again",
        ResultTooHot => "The headset is too hot; let it cool down and try again",
        _ => $"Result 0x{r:X2}",
    };

    private static byte[] Bytes(string s, int max)
    {
        var b = Encoding.ASCII.GetBytes(s);
        if (b.Length is 0 || b.Length > max) throw new ArgumentException($"\"{s}\" must be 1–{max} characters.");
        return [(byte)b.Length, .. b];
    }

    private static string? Str(ReadOnlySpan<byte> p, ref int i)
    {
        if (i >= p.Length) return null;
        int n = p[i++];
        if (i + n > p.Length) return null;
        var s = Encoding.ASCII.GetString(p.Slice(i, n));
        i += n;
        return s;
    }
}
