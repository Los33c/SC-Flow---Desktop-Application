using System.Buffers.Binary;
using System.IO.Pipelines;
using SCFlow.Protocol.Update.Airoha;

namespace SCFlow.Protocol.Tests;

public class FlashReaderTests
{
    private const byte Storage = 1;

    private static byte[] Flash(uint baseAddress = 0)
    {
        var f = new byte[0x8000];
        new Random(5).NextBytes(f);
        Array.Fill(f, (byte)0xFF, 0, 0x1000);
        (uint A, uint L, byte T)[] parts = [(0, 0x1000, 0), (0x1000, 0x3000, 1), (0x5000, 0x3000, 6)];
        for (int i = 0; i < parts.Length; i++)
        {
            var e = f.AsSpan(12 + i * 48, 48);
            e.Clear();
            BinaryPrimitives.WriteUInt32LittleEndian(e, baseAddress + parts[i].A);
            BinaryPrimitives.WriteUInt32LittleEndian(e[8..], parts[i].L);
            e[36] = parts[i].T;
        }
        return f;
    }

    private static async Task<(FlashBackup Backup, List<RacePacket> Sent)> Run(Func<RacePacket, IEnumerable<RacePacket>> react,
        CancellationToken ct = default, Action<int>? progress = null)
    {
        var a = new Pipe(); var b = new Pipe();
        var device = b.Reader.AsStream();
        var sent = new List<RacePacket>();
        _ = Task.Run(async () =>
        {
            var head = new byte[4];
            try
            {
                while (true)
                {
                    await device.ReadExactlyAsync(head);
                    var body = new byte[BinaryPrimitives.ReadUInt16LittleEndian(head.AsSpan(2))];
                    await device.ReadExactlyAsync(body);
                    var p = new RacePacket(head[0], head[1], BinaryPrimitives.ReadUInt16LittleEndian(body), body[2..]);
                    lock (sent) sent.Add(p);
                    foreach (var r in react(p)) await a.Writer.WriteAsync(r.ToBytes());
                }
            }
            catch (Exception) { }
        });
        await using var link = new RaceLink(new FakeGaiaDevice.Duplex(a.Reader.AsStream(), b.Writer.AsStream()));
        link.Start();
        var reader = new FlashReader(link);
        if (progress != null) reader.Progress += (_, pct) => progress(pct);
        return (await reader.ReadAsync(ct), sent);
    }

    private static RacePacket Reply(byte type, params byte[] payload) => new(RacePacket.HeadPlain, type, RaceId.ReadPage, payload);

    private static IEnumerable<RacePacket> Serve(byte[] flash, RacePacket p, uint baseAddress = 0, uint? offset = null)
    {
        uint address = BinaryPrimitives.ReadUInt32LittleEndian(p.Payload.AsSpan(2));
        if (p.Payload[0] != Storage || address < baseAddress) { yield return Reply(RacePacket.Response, 3); yield break; }
        yield return Reply(RacePacket.Response, 0);
        yield return Reply(RacePacket.Indication, [0, Storage, 0, 0, .. BitConverter.GetBytes(address), .. flash.AsSpan((int)(offset ?? address - baseAddress), 256)]);
    }

    [Fact]
    public async Task Copies_every_partition_and_sends_nothing_but_reads()
    {
        var flash = Flash();
        var (backup, sent) = await Run(p => Serve(flash, p));
        var expected = (byte[])flash.Clone();
        Array.Fill(expected, (byte)0xFF, 0x4000, 0x1000);
        Assert.Equal(expected, backup.Data);
        Assert.Equal(Storage, backup.Storage);
        Assert.Equal(3, backup.Partitions.Count);
        Assert.All(sent, p => Assert.Equal(RaceId.ReadPage, p.Id));
        Assert.True(FlashBackup.IsBackup(backup.Data));
        Assert.False(FlashBackup.IsBackup(backup.Data.AsSpan(0, 0x7000)));
    }

    [Fact]
    public async Task A_refusing_headset_is_reported_as_such()
    {
        var ex = await Assert.ThrowsAsync<NotSupportedException>(() => Run(_ => [Reply(RacePacket.Response, 1)]));
        Assert.Contains("does not allow", ex.Message);
    }

    [Fact]
    public async Task A_headset_that_cancels_is_reported_as_refusing()
    {
        var ex = await Assert.ThrowsAsync<NotSupportedException>(() =>
            Run(_ => [new RacePacket(RacePacket.HeadFota, RacePacket.Command, RaceId.FotaCancel, [0, 0x80, 4])]));
        Assert.Contains("does not allow", ex.Message);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Without_a_partition_table_the_whole_memory_is_copied(bool wraps)
    {
        var flash = new byte[2 * 1024 * 1024];
        new Random(6).NextBytes(flash);
        Array.Fill(flash, (byte)0xFF, 0, 0x9000);
        const uint secret = 0x180000;
        var (backup, sent) = await Run(p =>
        {
            uint address = BinaryPrimitives.ReadUInt32LittleEndian(p.Payload.AsSpan(2));
            if ((address >= flash.Length && !wraps) || address / 4096 == secret / 4096) return [Reply(RacePacket.Response, 3)];
            uint at = address % (uint)flash.Length;
            return Serve(flash, p, address - at, at);
        });
        var expected = (byte[])flash.Clone();
        Array.Fill(expected, (byte)0xFF, (int)secret, 4096);
        Assert.Equal(expected, backup.Data);
        Assert.Empty(backup.Partitions);
        Assert.Equal([secret], backup.Unreadable);
        Assert.All(sent, p => Assert.Equal(RaceId.ReadPage, p.Id));
        Assert.True(FlashBackup.IsBackup(backup.Data));
    }

    [Fact]
    public async Task Blank_memory_is_not_saved_as_a_backup()
    {
        var ex = await Assert.ThrowsAsync<NotSupportedException>(() => Run(p => Serve(new byte[1024 * 1024], p)));
        Assert.Contains("blank", ex.Message);
    }

    [Fact]
    public async Task Can_be_cancelled_while_reading()
    {
        var flash = Flash();
        using var cts = new CancellationTokenSource();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Run(p => Serve(flash, p), cts.Token, pct => { if (pct > 20) cts.Cancel(); }));
    }
}
