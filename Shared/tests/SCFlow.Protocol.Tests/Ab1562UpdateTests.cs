using System.Buffers.Binary;
using System.IO.Pipelines;
using System.Security.Cryptography;
using SCFlow.Protocol.Update.Airoha;

namespace SCFlow.Protocol.Tests;

internal sealed class FakeAb1562
{
    public const uint Base = 0x0820_0000;
    public const byte Storage = 0x00;

    public sealed class Bud(int blocks)
    {
        public readonly byte[] Flash = Enumerable.Repeat((byte)0xFF, blocks * 4096).ToArray();
        public ushort State = 0x0101;
        public int Battery = 80, ProgramCount, EraseCount;
        public bool SessionOpen, Transaction, Unlocked, Suspended, Committed, Stopped;
        public byte? StopReason;
        public readonly List<uint> ProgramAddresses = new();
        public readonly List<RacePacket> Received = new();
    }

    public readonly Bud[] Buds;
    public readonly byte[] Expected;
    public bool PartnerPresent = true, DropOnAgentCommit = true;
    public int DropEveryNthProgram;
    public readonly List<string> Violations = new();
    private int _programSeen;
    private bool _drop;

    public FakeAb1562(byte[] expected, int partitionBlocks, bool pair = false)
    {
        Expected = expected;
        Buds = pair ? [new Bud(partitionBlocks), new Bud(partitionBlocks)] : [new Bud(partitionBlocks)];
    }

    public Stream Connect()
    {
        var a = new Pipe(); var b = new Pipe();
        _ = RunAsync(new Duplex(b.Reader.AsStream(), a.Writer.AsStream()), a.Writer);
        return new Duplex(a.Reader.AsStream(), b.Writer.AsStream());
    }

    private async Task RunAsync(Stream s, PipeWriter toHost)
    {
        var head = new byte[4];
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        try
        {
            while (true)
            {
                await s.ReadExactlyAsync(head, cts.Token);
                var body = new byte[BinaryPrimitives.ReadUInt16LittleEndian(head.AsSpan(2))];
                await s.ReadExactlyAsync(body, cts.Token);
                var p = new RacePacket(head[0], head[1], BinaryPrimitives.ReadUInt16LittleEndian(body), body[2..]);
                if (p.Head != RacePacket.HeadPlain) Violations.Add($"0x{p.Id:X4} sent with head 0x{p.Head:X2}");
                foreach (var reply in Route(p)) await s.WriteAsync(reply.ToBytes(), cts.Token);
                if (_drop) { await toHost.CompleteAsync(); return; }
            }
        }
        catch (Exception) { }
    }

    private static readonly byte[] PartnerId = [0x05, 0x02];

    private IEnumerable<RacePacket> Route(RacePacket p)
    {
        if (p.Type != RacePacket.Command) yield break;
        if (p.Id == RaceId.GetAvailableDestinations)
        {
            yield return new RacePacket(RacePacket.HeadPlain, RacePacket.Response, p.Id, Buds.Length > 1 && PartnerPresent ? [0x03, 0x01, .. PartnerId] : [0x03, 0x01]);
            yield break;
        }
        if (p.Id == RaceId.Relay)
        {
            if (Buds.Length < 2 || !p.Payload.AsSpan(0, 2).SequenceEqual(PartnerId)) { Violations.Add("relay to an unknown destination"); yield break; }
            var raw = p.Payload.AsSpan(2);
            var inner = new RacePacket(raw[0], raw[1], BinaryPrimitives.ReadUInt16LittleEndian(raw[4..]), raw[6..].ToArray());
            if (inner.Head != RacePacket.HeadPlain) Violations.Add("relayed packet with the wrong head");
            foreach (var reply in React(Buds[1], inner).ToList())
                yield return new RacePacket(RacePacket.HeadPlain, RacePacket.Indication, RaceId.Relay, [.. PartnerId, .. reply.ToBytes()]);
            yield break;
        }
        foreach (var reply in React(Buds[0], p).ToList()) yield return reply;
    }

    private static RacePacket R(byte type, ushort id, params byte[] payload) => new(RacePacket.HeadPlain, type, id, payload);
    private static byte[] Le(uint v) => BitConverter.GetBytes(v);

    private IEnumerable<RacePacket> React(Bud bud, RacePacket p)
    {
        lock (bud.Received) bud.Received.Add(p);
        var d = p.Payload;
        bool needsSession = p.Id is RaceId.FotaStartTransaction or RaceId.GetEraseStatus or RaceId.GetSha256 or RaceId.LockUnlock or RaceId.Erase or RaceId.Program;
        if (needsSession && !bud.SessionOpen) { Violations.Add($"0x{p.Id:X4} outside a session"); yield return R(RacePacket.Indication, p.Id, 0x01); yield break; }
        switch (p.Id)
        {
            case RaceId.ReclaimNvKey:
                yield return R(RacePacket.Response, p.Id, 0x10);
                break;
            case RaceId.WriteNvKey:
                if (d is not [0x00, 0x3A, 0x00]) Violations.Add("settings key write " + Convert.ToHexString(d));
                yield return R(RacePacket.Response, p.Id, 0);
                break;
            case RaceId.ReadNvKey:
                yield return R(RacePacket.Response, p.Id, 0, 0, 0);
                break;
            case RaceId.FotaInquiry:
            {
                var entries = new List<byte>();
                for (int i = 0; i < d[0]; i++)
                    if (d[2 + i * 2] == 0) entries.AddRange([0xFF, 0x00, Storage, .. Le(Base), .. Le((uint)bud.Flash.Length)]);
                    else entries.AddRange([0xFF, 0x01, Storage, .. Le(Base + 0x100000), .. Le(0x10000)]);
                yield return R(RacePacket.Indication, p.Id, [0, d[0], .. entries]);
                break;
            }
            case RaceId.FotaGetVersion:
                yield return R(RacePacket.Indication, p.Id, [0, 1, 0xFF, 5, .. "1.0.0"u8]);
                break;
            case RaceId.FotaGetFwInfo:
                yield return R(RacePacket.Indication, p.Id, [0, 1, 0xFF, 5, .. "1.0.0"u8]);
                break;
            case RaceId.GetBattery:
                yield return R(RacePacket.Indication, p.Id, 0, 0, (byte)bud.Battery);
                break;
            case RaceId.FotaQueryState:
                if (d is not [1, 0xFF]) Violations.Add("state query " + Convert.ToHexString(d));
                yield return R(RacePacket.Indication, p.Id, 0, 1, 0xFF, (byte)bud.State, (byte)(bud.State >> 8));
                break;
            case RaceId.SuspendDsp:
                bud.Suspended = true;
                yield return R(RacePacket.Response, p.Id, 0);
                break;
            case RaceId.ResumeDsp:
                bud.Suspended = false;
                yield return R(RacePacket.Response, p.Id, 0);
                break;
            case RaceId.FotaStart:
                if (d is not [1, 0xFF]) Violations.Add("start " + Convert.ToHexString(d));
                bud.SessionOpen = true;
                yield return R(RacePacket.Indication, p.Id, 0);
                break;
            case RaceId.FotaStartTransaction:
                bud.Transaction = true;
                yield return R(RacePacket.Indication, p.Id, 0);
                break;
            case RaceId.LockUnlock:
                if (d is not [1, 0xFF, Storage, 0]) Violations.Add("unlock " + Convert.ToHexString(d));
                bud.Unlocked = true;
                yield return R(RacePacket.Indication, p.Id, 0);
                break;
            case RaceId.GetEraseStatus:
            {
                uint addr = BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(3)), len = BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(7));
                int blocks = (int)(len / 4096);
                var bits = new byte[(blocks + 7) / 8];
                for (int i = 0; i < blocks; i++)
                    if (bud.Flash.AsSpan((int)(addr - Base) + i * 4096, 4096).IndexOfAnyExcept((byte)0xFF) < 0) bits[i / 8] |= (byte)(0x80 >> (i % 8));
                yield return R(RacePacket.Indication, p.Id, [0, 1, 0xFF, Storage, .. Le(addr), .. Le(len), (byte)bits.Length, (byte)(bits.Length >> 8), .. bits]);
                break;
            }
            case RaceId.GetSha256:
            {
                uint addr = BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(3)), len = BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(7));
                yield return R(RacePacket.Indication, p.Id, [0, 1, 0xFF, Storage, .. Le(addr), .. Le(len), .. SHA256.HashData(bud.Flash.AsSpan((int)(addr - Base), (int)len))]);
                break;
            }
            case RaceId.Erase:
            {
                if (!bud.Unlocked || !bud.Transaction) Violations.Add("erase before unlock / transaction");
                uint addr = BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(3)), len = BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(7));
                if ((addr - Base) % 4096 != 0 || len > 4096) Violations.Add($"erase {addr:X8}+{len}");
                bud.Flash.AsSpan((int)(addr - Base), 4096).Fill(0xFF);
                bud.EraseCount++;
                yield return R(RacePacket.Indication, p.Id, [0, 1, 0xFF, Storage, .. Le(addr), .. Le(len)]);
                break;
            }
            case RaceId.Program:
            {
                if (!bud.Unlocked) Violations.Add("write before unlock");
                uint addr = BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(3));
                var page = d.AsSpan(7, 256);
                if (DropEveryNthProgram > 0 && ++_programSeen % DropEveryNthProgram == 0) break;
                if (d[0] != Storage || d[1] != 1 || RaceCrc8.Compute(page) != d[2]) { yield return R(RacePacket.Response, p.Id, [1, d[0], 1, .. Le(addr)]); break; }
                var target = bud.Flash.AsSpan((int)(addr - Base), 256);
                for (int i = 0; i < 256; i++) target[i] &= page[i];
                bud.ProgramCount++;
                bud.ProgramAddresses.Add(addr);
                yield return R(RacePacket.Response, p.Id, [0, d[0], 1, .. Le(addr)]);
                break;
            }
            case RaceId.FotaCheckIntegrity:
                if (d is not [1, 0xFF, Storage]) Violations.Add("integrity " + Convert.ToHexString(d));
                yield return R(RacePacket.Indication, p.Id, bud.Flash.AsSpan(0, Expected.Length).SequenceEqual(Expected) ? (byte)0 : (byte)1);
                break;
            case RaceId.FotaWriteState:
                bud.State = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(2));
                yield return R(RacePacket.Indication, p.Id, 0);
                break;
            case RaceId.FotaCancel:
                if (d.Length != 4 || d[0] != 7 || d[1] != 1 || d[2] != 0xFF) Violations.Add("stop " + Convert.ToHexString(d));
                bud.Stopped = true;
                bud.StopReason = d[^1];
                bud.SessionOpen = false;
                break;
            case RaceId.FotaCommit:
                if (!bud.Flash.AsSpan(0, Expected.Length).SequenceEqual(Expected)) Violations.Add("commit without a valid image");
                bud.Committed = true;
                yield return R(RacePacket.Response, p.Id, 0);
                if (ReferenceEquals(bud, Buds[0]) && DropOnAgentCommit) _drop = true;
                break;
            default:
                Violations.Add($"unexpected command 0x{p.Id:X4}");
                break;
        }
    }

    private sealed class Duplex(Stream read, Stream write) : Stream
    {
        public override bool CanRead => true; public override bool CanSeek => false; public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() => write.Flush();
        public override int Read(byte[] b, int o, int c) => read.Read(b, o, c);
        public override ValueTask<int> ReadAsync(Memory<byte> b, CancellationToken ct = default) => read.ReadAsync(b, ct);
        public override void Write(byte[] b, int o, int c) => write.Write(b, o, c);
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> b, CancellationToken ct = default) => write.WriteAsync(b, ct);
        public override Task FlushAsync(CancellationToken ct) => write.FlushAsync(ct);
        public override long Seek(long o, SeekOrigin s) => throw new NotSupportedException();
        public override void SetLength(long v) => throw new NotSupportedException();
    }
}

[Collection("airoha-timing")]
public class Ab1562UpdateTests
{
    public Ab1562UpdateTests()
    {
        Ab1562Updater.ReplyTimeout = TimeSpan.FromMilliseconds(500);
        Ab1562Updater.CommitTimeout = TimeSpan.FromSeconds(2);
        Ab1562Updater.ActionPause = TimeSpan.Zero;
    }

    private static byte[] Image(int length = 7 * 4096 + 600, int seed = 41)
    {
        var image = new byte[length];
        new Random(seed).NextBytes(image);
        image.AsSpan(3 * 4096 + 512, 1024).Fill(0xFF);
        return image;
    }

    private static (Ab1562Updater Updater, RaceLink Link) Open(FakeAb1562 device, bool background = false, bool pair = false)
    {
        var link = new RaceLink(device.Connect());
        link.Start();
        return (new Ab1562Updater(link, background, pair), link);
    }

    private static int DataPages(byte[] image)
    {
        int pages = 0;
        for (int offset = 0; offset < image.Length; offset += 256)
            if (image.AsSpan(offset, Math.Min(256, image.Length - offset)).IndexOfAnyExcept((byte)0xFF) >= 0) pages++;
        return pages;
    }

    [Fact]
    public async Task Single_headset_is_written_from_the_end_backwards_then_committed()
    {
        var image = Image();
        var device = new FakeAb1562(image, 16);
        var (updater, link) = Open(device);
        var progress = new List<int>();
        updater.Progress += (_, pct) => progress.Add(pct);

        await updater.TransferAsync(image, 30, default);

        var bud = device.Buds[0];
        Assert.Empty(device.Violations);
        Assert.True(bud.Flash.AsSpan(0, image.Length).SequenceEqual(image));
        Assert.Equal(Ab1562Updater.StateSingleDone, bud.State);
        Assert.Equal(DataPages(image), bud.ProgramCount);
        Assert.Equal(bud.ProgramAddresses.OrderByDescending(a => a), bud.ProgramAddresses);
        Assert.Equal(FakeAb1562.Base, bud.ProgramAddresses[^1]);
        Assert.True(bud.Suspended);
        Assert.Equal(0, bud.EraseCount);
        Assert.Equal(100, progress[^1]);
        Assert.Equal(progress.OrderBy(p => p), progress);
        Assert.False(bud.Committed);

        await updater.CommitAsync(30, default);
        Assert.True(bud.Committed);
        Assert.Empty(device.Violations);
        await link.DisposeAsync();
    }

    [Fact]
    public async Task Background_transfer_leaves_the_audio_processor_running()
    {
        var image = Image();
        var device = new FakeAb1562(image, 16);
        var (updater, link) = Open(device, background: true);
        await updater.TransferAsync(image, 0, default);
        Assert.False(device.Buds[0].Suspended);
        Assert.DoesNotContain(device.Buds[0].Received, p => p.Id is RaceId.SuspendDsp or RaceId.ResumeDsp);
        Assert.Empty(device.Violations);
        await link.DisposeAsync();
    }

    [Fact]
    public async Task Pair_updates_the_second_earbud_through_the_relay_without_a_role_swap()
    {
        var image = Image();
        var device = new FakeAb1562(image, 16, pair: true);
        new Random(2).NextBytes(device.Buds[1].Flash.AsSpan(0, 5 * 4096));
        var (updater, link) = Open(device, background: true, pair: true);

        await updater.TransferAsync(image, 30, default);

        Assert.Empty(device.Violations);
        foreach (var bud in device.Buds)
        {
            Assert.True(bud.Flash.AsSpan(0, image.Length).SequenceEqual(image));
            Assert.Equal(Ab1562Updater.StatePairDone, bud.State);
            Assert.Equal(DataPages(image), bud.ProgramCount);
        }
        Assert.Equal(0, device.Buds[0].EraseCount);
        Assert.Equal(5, device.Buds[1].EraseCount);

        await updater.CommitAsync(30, default);
        Assert.True(device.Buds[1].Committed);
        Assert.True(device.Buds[0].Committed);
        Assert.Empty(device.Violations);
        await link.DisposeAsync();
    }

    [Fact]
    public async Task A_pair_whose_second_earbud_is_missing_is_refused_before_anything_changes()
    {
        var image = Image();
        var device = new FakeAb1562(image, 16, pair: true) { PartnerPresent = false };
        var (updater, link) = Open(device, pair: true);
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => updater.TransferAsync(image, 0, default));
        Assert.Contains("second earbud", ex.Message);
        Assert.Empty(device.Buds[0].Received);
        await link.DisposeAsync();
    }

    [Fact]
    public async Task An_interrupted_transfer_resumes_from_the_tail_it_already_wrote()
    {
        var image = Image(8 * 4096);
        var device = new FakeAb1562(image, 16);
        var bud = device.Buds[0];
        image.AsSpan(5 * 4096, 3 * 4096).CopyTo(bud.Flash.AsSpan(5 * 4096));
        var (updater, link) = Open(device);

        await updater.TransferAsync(image, 0, default);

        Assert.Empty(device.Violations);
        Assert.True(bud.Flash.AsSpan(0, image.Length).SequenceEqual(image));
        Assert.Equal(0, bud.EraseCount);
        Assert.All(bud.ProgramAddresses, a => Assert.True(a < FakeAb1562.Base + 5 * 4096));
        await link.DisposeAsync();
    }

    [Fact]
    public async Task A_half_written_block_is_erased_and_rewritten_while_the_good_ones_above_it_are_kept()
    {
        var image = Image(8 * 4096);
        var device = new FakeAb1562(image, 16);
        var bud = device.Buds[0];
        image.AsSpan(6 * 4096, 2 * 4096).CopyTo(bud.Flash.AsSpan(6 * 4096));
        image.AsSpan(5 * 4096 + 2048, 2048).CopyTo(bud.Flash.AsSpan(5 * 4096 + 2048));
        var (updater, link) = Open(device);

        await updater.TransferAsync(image, 0, default);

        Assert.Empty(device.Violations);
        Assert.True(bud.Flash.AsSpan(0, image.Length).SequenceEqual(image));
        Assert.Equal(1, bud.EraseCount);
        Assert.All(bud.ProgramAddresses, a => Assert.True(a < FakeAb1562.Base + 6 * 4096));
        await link.DisposeAsync();
    }

    [Fact]
    public async Task Leftovers_below_the_resume_point_mean_everything_is_erased_and_rewritten()
    {
        var image = Image(8 * 4096);
        var device = new FakeAb1562(image, 16);
        var bud = device.Buds[0];
        image.AsSpan(6 * 4096, 2 * 4096).CopyTo(bud.Flash.AsSpan(6 * 4096));
        new Random(9).NextBytes(bud.Flash.AsSpan(1 * 4096, 4096));
        var (updater, link) = Open(device);

        await updater.TransferAsync(image, 0, default);

        Assert.Empty(device.Violations);
        Assert.True(bud.Flash.AsSpan(0, image.Length).SequenceEqual(image));
        Assert.Equal(3, bud.EraseCount);
        await link.DisposeAsync();
    }

    [Fact]
    public async Task A_complete_image_already_on_the_headset_is_only_verified()
    {
        var image = Image(8 * 4096);
        var device = new FakeAb1562(image, 16);
        image.CopyTo(device.Buds[0].Flash, 0);
        device.Buds[0].State = Ab1562Updater.StateSingleDone;
        var (updater, link) = Open(device);
        await updater.TransferAsync(image, 0, default);
        Assert.Equal(0, device.Buds[0].ProgramCount);
        Assert.Equal(0, device.Buds[0].EraseCount);
        Assert.Empty(device.Violations);
        await link.DisposeAsync();
    }

    [Fact]
    public async Task Lost_answers_are_retried()
    {
        var image = Image();
        var device = new FakeAb1562(image, 16) { DropEveryNthProgram = 7 };
        var (updater, link) = Open(device, background: true);
        await updater.TransferAsync(image, 0, default);
        Assert.True(device.Buds[0].Flash.AsSpan(0, image.Length).SequenceEqual(image));
        await link.DisposeAsync();
    }

    [Fact]
    public async Task Low_battery_stops_before_the_session_and_before_the_commit()
    {
        var image = Image();
        var device = new FakeAb1562(image, 16);
        device.Buds[0].Battery = 20;
        var (updater, link) = Open(device);
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => updater.TransferAsync(image, 30, default));
        Assert.Contains("battery", ex.Message);
        Assert.DoesNotContain(device.Buds[0].Received, p => p.Id is RaceId.FotaStart or RaceId.Erase or RaceId.Program or RaceId.SuspendDsp);
        await link.DisposeAsync();
    }

    [Fact]
    public async Task An_image_the_headset_cannot_verify_is_stopped_and_the_audio_processor_resumed()
    {
        var image = Image();
        var device = new FakeAb1562(Image(seed: 42), 16);
        var (updater, link) = Open(device);

        await Assert.ThrowsAsync<InvalidDataException>(() => updater.TransferAsync(image, 0, default));

        await Task.Delay(150);
        var bud = device.Buds[0];
        Assert.True(bud.Stopped);
        Assert.Equal((byte)1, bud.StopReason);
        Assert.False(bud.Suspended);
        Assert.NotEqual(Ab1562Updater.StateSingleDone, bud.State);
        Assert.False(bud.Committed);
        await link.DisposeAsync();
    }

    [Fact]
    public async Task An_image_larger_than_the_partition_is_refused_before_the_session_starts()
    {
        var image = Image(20 * 4096);
        var device = new FakeAb1562(image, 16);
        var (updater, link) = Open(device, background: true);
        await Assert.ThrowsAsync<InvalidDataException>(() => updater.TransferAsync(image, 0, default));
        Assert.DoesNotContain(device.Buds[0].Received, p => p.Id is RaceId.FotaStart or RaceId.Erase or RaceId.Program);
        await link.DisposeAsync();
    }

    [Fact]
    public async Task Cancelling_from_the_pc_stops_the_session_on_the_headset()
    {
        var image = Image(120 * 4096);
        var device = new FakeAb1562(image, 128);
        var (updater, link) = Open(device);
        using var cts = new CancellationTokenSource();
        updater.Progress += (text, _) => { if (text.StartsWith("Sending")) cts.Cancel(); };
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => updater.TransferAsync(image, 0, cts.Token));
        await Task.Delay(150);
        Assert.True(device.Buds[0].Stopped);
        Assert.Equal((byte)0, device.Buds[0].StopReason);
        Assert.False(device.Buds[0].Suspended);
        await link.DisposeAsync();
    }
}
