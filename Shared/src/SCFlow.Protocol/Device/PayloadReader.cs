using System.Text;

namespace SCFlow.Protocol.Device;

public ref struct PayloadReader(ReadOnlySpan<byte> data, int start = 0)
{
    private readonly ReadOnlySpan<byte> _data = data;
    public int Position { get; private set; } = start;
    public readonly int Remaining => _data.Length - Position;
    public readonly bool AtEnd => Position >= _data.Length;

    public byte U8()
    {
        if (Position >= _data.Length) throw new FormatException("Payload too short");
        return _data[Position++];
    }

    public sbyte S8() => unchecked((sbyte)U8());
    public ushort U16() => (ushort)((U8() << 8) | U8());
    public uint U32() => ((uint)U8() << 24) | ((uint)U8() << 16) | ((uint)U8() << 8) | U8();

    public ReadOnlySpan<byte> Bytes(int n)
    {
        if (n < 0 || Position + n > _data.Length) throw new FormatException("Payload too short");
        var s = _data.Slice(Position, n);
        Position += n;
        return s;
    }

    public string Str() => Encoding.UTF8.GetString(Bytes(U8()));

    public byte[] Rest() => Bytes(Remaining).ToArray();
}

public static class Bytes
{
    public static byte[] Of(params byte[] b) => b;
    public static string Hex(byte[] b) => Convert.ToHexString(b);
}
