using System.Text;

namespace SCFlow.Protocol.Device.V2;

public static class V2AuracastCodec
{
    public const byte GetStatus = 0x72, RetStatus = 0x73, NtfyStatus = 0x75, GetParam = 0x76, RetParam = 0x77,
        SetParam = 0x78, NtfyParam = 0x79, NtfyExtParam = 0x7D;

    public const byte Receiver = 0x06, Scanning = 0x07, Reception = 0x08, ClassicOnlyStatus = 0x09;

    public const int IdLength = 15;

    public const byte ScanStart = 0x00, ScanStop = 0x01;
    public const byte ReceiveStart = 0x00, ReceiveStop = 0x01;

    public const byte PasswordUnknown = 0x00, PasswordNone = 0x01, PasswordProtected = 0x02;

    public const byte ScanStarted = 0x00, ScanStopped = 0x01, ScanTimedOut = 0x02, ScanStoppedForReception = 0x03,
        ScanStoppedExclusive = 0x04, ScanStoppedTemporary = 0x05;

    public const byte ResultStarted = 0x00, ResultPasswordRequired = 0x01, ResultWrongPassword = 0x02,
        ResultNotFound = 0x03, ResultStopped = 0x04;

    public sealed record Source(byte[] Id, byte PasswordState, string Name, string Program)
    {
        public string Key => Convert.ToHexString(Id);
        public bool NeedsPassword => PasswordState == PasswordProtected;
        public string Label => string.IsNullOrWhiteSpace(Name) ? "Unnamed broadcast" : Name;
    }

    public sealed record ReceiverStatus(bool Enabled, byte DisableReason);
    public sealed record ReceiverParam(bool Receiving, Source Source);
    public sealed record ReceptionResult(byte Result, byte[] Id);

    public static byte[] GetReceiverStatus(byte type = Receiver) => [GetStatus, type];
    public static byte[] GetReceiverParam() => [GetParam, Receiver];
    public static byte[] Scan(bool start) => [SetParam, Scanning, start ? ScanStart : ScanStop];

    public static byte[] Receive(bool start, byte[] id, string? password = null)
    {
        if (id.Length != IdLength) throw new ArgumentException($"An Auracast source id is {IdLength} bytes.", nameof(id));
        var pw = start && !string.IsNullOrEmpty(password) ? Encoding.UTF8.GetBytes(password) : [];
        if (pw.Length > 255) throw new ArgumentException("The broadcast password is too long.", nameof(password));
        return [SetParam, Reception, start ? ReceiveStart : ReceiveStop, .. id, (byte)pw.Length, .. pw];
    }

    public static ReceiverStatus? ParseStatus(ReadOnlySpan<byte> p)
    {
        if (p.Length != 4 || p[0] is not (RetStatus or NtfyStatus) || p[1] is not (Receiver or ClassicOnlyStatus)) return null;
        return new ReceiverStatus(p[2] == 0x00, p[3]);
    }

    public static ReceiverParam? ParseReceiverParam(ReadOnlySpan<byte> p)
    {
        if (p.Length < 3 || p[0] is not (RetParam or NtfyParam) || p[1] != Receiver) return null;
        return ParseSource(p, 3) is { } s ? new ReceiverParam(p[2] == 0x01, s) : null;
    }

    public static Source? ParseFoundSource(ReadOnlySpan<byte> p)
    {
        if (p.Length < 2 || p[0] != NtfyExtParam || p[1] != Scanning) return null;
        return ParseSource(p, 2);
    }

    public static byte? ParseScanStatus(ReadOnlySpan<byte> p) =>
        p.Length == 3 && p[0] == NtfyParam && p[1] == Scanning ? p[2] : null;

    public static ReceptionResult? ParseReceptionResult(ReadOnlySpan<byte> p) =>
        p.Length == 3 + IdLength && p[0] == NtfyParam && p[1] == Reception
            ? new ReceptionResult(p[2], p.Slice(3, IdLength).ToArray()) : null;

    private static Source? ParseSource(ReadOnlySpan<byte> p, int at)
    {
        if (p.Length < at + IdLength + 2) return null;
        var id = p.Slice(at, IdLength).ToArray();
        int i = at + IdLength;
        byte pw = p[i++];
        if (ReadString(p, ref i) is not { } name || ReadString(p, ref i) is not { } prog || i != p.Length) return null;
        return new Source(id, pw, name, prog);
    }

    private static string? ReadString(ReadOnlySpan<byte> p, ref int i)
    {
        if (i >= p.Length) return null;
        int n = p[i++];
        if (i + n > p.Length) return null;
        var s = Encoding.UTF8.GetString(p.Slice(i, n));
        i += n;
        return s;
    }

    public static string DisableReasonText(byte b) => b switch
    {
        0x00 => "", 0x01 => "Not available during a call", 0x02 => "Not available during Party Connect",
        0x03 => "Not available while in a stereo pair", _ => $"Not available (reason 0x{b:X2})",
    };

    public static string ScanStatusText(byte b) => b switch
    {
        ScanStarted => "Searching for broadcasts…", ScanStopped => "Search stopped", ScanTimedOut => "Search finished",
        ScanStoppedForReception => "Search stopped to join a broadcast",
        ScanStoppedExclusive => "Search stopped: another headset function that can't run alongside Auracast is in use",
        ScanStoppedTemporary => "Search stopped for now (temporary condition); try again shortly",
        _ => $"Search status 0x{b:X2}",
    };

    public static string ResultText(byte b) => b switch
    {
        ResultStarted => "Receiving", ResultPasswordRequired => "This broadcast needs a password",
        ResultWrongPassword => "Wrong password", ResultNotFound => "Broadcast not found (it may have ended or be out of range)",
        ResultStopped => "Stopped receiving", _ => $"Result 0x{b:X2}",
    };
}
