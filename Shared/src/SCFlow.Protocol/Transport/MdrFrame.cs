namespace SCFlow.Protocol.Transport;

public enum DataType : byte
{
    Data = 0x00,
    Ack = 0x01,
    DataMcNo1 = 0x02,
    DataSsh = 0x07,
    DataIcd = 0x09,
    DataEv = 0x0A,
    DataMdr = 0x0C,
    DataCommon = 0x0D,
    DataMdrNo2 = 0x0E,
    Shot = 0x10,
    ShotMcNo1 = 0x12,
    ShotIcd = 0x19,
    ShotEv = 0x1A,
    ShotMdr = 0x1C,
    ShotCommon = 0x1D,
    ShotMdrNo2 = 0x1E,
    LargeDataSsh = 0x27,
    LargeDataMdr = 0x2C,
    LargeDataCommon = 0x2D,
}

public static class DataTypeExtensions
{
    public static bool AckRequired(this DataType t) => t switch
    {
        DataType.Ack or DataType.Shot or DataType.ShotMcNo1 or DataType.ShotIcd or DataType.ShotEv
            or DataType.ShotMdr or DataType.ShotCommon or DataType.ShotMdrNo2 => false,
        _ => true,
    };
}

public readonly record struct MdrFrame(DataType Type, byte Sequence, byte[] Payload);

public static class MdrFrameCodec
{
    public const byte Start = 0x3E;
    public const byte End = 0x3C;
    public const byte Escape = 0x3D;

    public static byte[] Encode(DataType type, byte sequence, ReadOnlySpan<byte> payload)
    {
        var raw = new byte[6 + payload.Length + 1];
        raw[0] = (byte)type;
        raw[1] = sequence;
        raw[2] = (byte)(payload.Length >> 24);
        raw[3] = (byte)(payload.Length >> 16);
        raw[4] = (byte)(payload.Length >> 8);
        raw[5] = (byte)payload.Length;
        payload.CopyTo(raw.AsSpan(6));
        byte sum = 0;
        for (int i = 0; i < raw.Length - 1; i++) sum += raw[i];
        raw[^1] = sum;

        var output = new List<byte>(raw.Length + 8) { Start };
        foreach (var b in raw)
        {
            if (b is Start or End or Escape)
            {
                output.Add(Escape);
                output.Add((byte)(b & 0xEF));
            }
            else
            {
                output.Add(b);
            }
        }
        output.Add(End);
        return output.ToArray();
    }

    public static MdrFrame? DecodeBody(ReadOnlySpan<byte> escapedBody)
    {
        var body = new List<byte>(escapedBody.Length);
        for (int i = 0; i < escapedBody.Length; i++)
        {
            var b = escapedBody[i];
            if (b == Escape)
            {
                if (++i >= escapedBody.Length) return null;
                body.Add((byte)(escapedBody[i] | 0x10));
            }
            else
            {
                body.Add(b);
            }
        }
        if (body.Count < 7) return null;

        byte sum = 0;
        for (int i = 0; i < body.Count - 1; i++) sum += body[i];
        if (sum != body[^1]) return null;

        int len = (body[2] << 24) | (body[3] << 16) | (body[4] << 8) | body[5];
        if (len < 0 || len > body.Count - 7) return null;
        var payload = body.GetRange(6, len).ToArray();
        return new MdrFrame((DataType)body[0], body[1], payload);
    }
}

public sealed class MdrFrameReader
{
    private readonly List<byte> _buffer = new();
    private bool _inFrame;

    public int BadFrames { get; private set; }

    public IEnumerable<MdrFrame> Feed(ReadOnlyMemory<byte> chunk)
    {
        var results = new List<MdrFrame>();
        foreach (var b in chunk.Span)
        {
            if (!_inFrame)
            {
                if (b == MdrFrameCodec.Start) { _inFrame = true; _buffer.Clear(); }
                continue;
            }
            if (b == MdrFrameCodec.End)
            {
                _inFrame = false;
                var frame = MdrFrameCodec.DecodeBody(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_buffer));
                if (frame is { } f) results.Add(f); else BadFrames++;
                continue;
            }
            _buffer.Add(b);
        }
        return results;
    }
}
