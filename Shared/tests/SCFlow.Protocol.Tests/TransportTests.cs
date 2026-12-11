using System.IO.Pipelines;
using SCFlow.Protocol.Transport;

namespace SCFlow.Protocol.Tests;

public class FrameCodecTests
{
    [Fact]
    public void Ack_frames_match_the_app_constants()
    {
        Assert.Equal(new byte[] { 0x3E, 0x01, 0x00, 0, 0, 0, 0, 0x01, 0x3C }, MdrFrameCodec.Encode(DataType.Ack, 0, []));
        Assert.Equal(new byte[] { 0x3E, 0x01, 0x01, 0, 0, 0, 0, 0x02, 0x3C }, MdrFrameCodec.Encode(DataType.Ack, 1, []));
    }

    [Fact]
    public void Special_bytes_are_escaped_and_round_trip()
    {
        byte[] payload = [0x3C, 0x3D, 0x3E, 0x00, 0xFF];
        var encoded = MdrFrameCodec.Encode(DataType.DataMdr, 1, payload);
        Assert.Equal(0x3E, encoded[0]);
        Assert.Equal(0x3C, encoded[^1]);
        Assert.DoesNotContain((byte)0x3C, encoded[1..^1]);
        Assert.DoesNotContain((byte)0x3E, encoded[1..^1]);

        var frames = new MdrFrameReader().Feed(encoded).ToList();
        var f = Assert.Single(frames);
        Assert.Equal(DataType.DataMdr, f.Type);
        Assert.Equal(1, f.Sequence);
        Assert.Equal(payload, f.Payload);
    }

    [Fact]
    public void Reader_handles_split_chunks_garbage_and_bad_checksums()
    {
        var good = MdrFrameCodec.Encode(DataType.DataMdrNo2, 0, [0x01, 0x02, 0x03]);
        var bad = (byte[])good.Clone();
        bad[^2] ^= 0x01;
        byte[] stream = [0x00, 0x11, .. bad, .. good];

        var reader = new MdrFrameReader();
        var frames = new List<MdrFrame>();
        foreach (var b in stream) frames.AddRange(reader.Feed(new[] { b }));

        Assert.Single(frames);
        Assert.Equal(1, reader.BadFrames);
    }
}

public class SessionTests
{
    private sealed class DuplexStream(Stream read, Stream write) : Stream
    {
        public override bool CanRead => true; public override bool CanWrite => true; public override bool CanSeek => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() => write.Flush();
        public override Task FlushAsync(CancellationToken ct) => write.FlushAsync(ct);
        public override int Read(byte[] b, int o, int c) => read.Read(b, o, c);
        public override ValueTask<int> ReadAsync(Memory<byte> m, CancellationToken ct = default) => read.ReadAsync(m, ct);
        public override void Write(byte[] b, int o, int c) => write.Write(b, o, c);
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> m, CancellationToken ct = default) => write.WriteAsync(m, ct);
        public override long Seek(long o, SeekOrigin s) => throw new NotSupportedException();
        public override void SetLength(long v) => throw new NotSupportedException();
    }

    private static (Stream host, Stream device) CreatePair()
    {
        var a = new Pipe(); var b = new Pipe();
        return (new DuplexStream(a.Reader.AsStream(), b.Writer.AsStream()),
                new DuplexStream(b.Reader.AsStream(), a.Writer.AsStream()));
    }

    private static async Task RunFakeDevice(Stream device, int dropFirstAcks, CancellationToken ct)
    {
        var reader = new MdrFrameReader();
        var buf = new byte[1024];
        byte seq = 0;
        int dropped = 0;
        while (!ct.IsCancellationRequested)
        {
            int n = await device.ReadAsync(buf, ct);
            if (n == 0) return;
            foreach (var f in reader.Feed(buf.AsMemory(0, n)))
            {
                if (f.Type == DataType.Ack) { seq = f.Sequence; continue; }
                if (dropped++ < dropFirstAcks) continue;
                await device.WriteAsync(MdrFrameCodec.Encode(DataType.Ack, (byte)(1 - f.Sequence), []), ct);
                byte[] reply = [(byte)(f.Payload[0] + 1), .. f.Payload[1..]];
                await device.WriteAsync(MdrFrameCodec.Encode(f.Type, seq, reply), ct);
            }
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    public async Task Request_gets_reply_and_survives_lost_acks(int lostAcks)
    {
        var (host, device) = CreatePair();
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var fake = RunFakeDevice(device, lostAcks, cts.Token);

        await using var session = new MdrSession(host);
        session.Start();

        var reply = await session.RequestAsync(DataType.DataMdr, [0x00, 0x00], m => m.Command == 0x01);
        Assert.Equal(new byte[] { 0x01, 0x00 }, reply.Payload);

        var reply2 = await session.RequestAsync(DataType.DataMdr, [0x10, 0x07], m => m.Command == 0x11);
        Assert.Equal(new byte[] { 0x11, 0x07 }, reply2.Payload);
        cts.Cancel();
    }
}
