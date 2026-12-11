using System.Buffers.Binary;
using System.IO.Pipelines;
using System.Security.Cryptography;
using SCFlow.Protocol.Update.Airoha;

namespace SCFlow.Protocol.Tests;

internal sealed class FakeAirohaPair
{
    public const uint Base = 0x0051_0000;
    public const byte Storage = 1;
    public readonly byte[][] Flash = new byte[2][];
    public readonly ushort[] State = [0xFFFF, 0xFFFF];
    public readonly byte[] Expected;
    public int Agent;
    public readonly List<RacePacket> Received = new();
    public int Connections, RoleSwitches, Pings, ProgramCount, PairErases;
    public bool Committed, Cancelled, RefuseRoleSwitch;
    public bool NewGeneration;
    public byte? StartMode;
    public string ChipName = "";
    public byte? CancelScope, CancelReason;
    public readonly List<string> Violations = new();
    private bool _sessionOpen, _drop;

    public FakeAirohaPair(byte[] expected, int partitionBlocks)
    {
        Expected = expected;
        for (int i = 0; i < 2; i++)
        {
            Flash[i] = new byte[partitionBlocks * 4096];
            Array.Fill(Flash[i], (byte)0xFF);
        }
    }

    private int Partner => 1 - Agent;
    private int Bud(byte role) => role == 0 ? Agent : Partner;

    public Stream Connect()
    {
        var a = new Pipe(); var b = new Pipe();
        Connections++;
        _sessionOpen = false;
        _drop = false;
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
                lock (Received) Received.Add(p);
                foreach (var reply in React(p)) await s.WriteAsync(reply.ToBytes(), cts.Token);
                if (_drop || Committed) { await toHost.CompleteAsync(); return; }
            }
        }
        catch (Exception) { }
    }

    private static RacePacket R(byte type, ushort id, params byte[] payload) => new(RacePacket.HeadFota, type, id, payload);
    private static byte[] Le(uint v) => BitConverter.GetBytes(v);
    private static byte[] Le16(ushort v) => [(byte)v, (byte)(v >> 8)];

    private IEnumerable<RacePacket> React(RacePacket p)
    {
        if (p.Type != RacePacket.Command) yield break;
        var d = p.Payload;
        if (p.Id == RaceId.ReadNvKey)
        {
            var name = System.Text.Encoding.ASCII.GetBytes(ChipName);
            yield return new RacePacket(RacePacket.HeadPlain, RacePacket.Response, p.Id, [(byte)name.Length, 0, .. name]);
            yield break;
        }
        bool beforeStart = !_sessionOpen && p.Id != RaceId.FotaStart;
        byte expectedHead = NewGeneration && beforeStart ? RacePacket.HeadPlain : RacePacket.HeadFota;
        if (p.Head != expectedHead) Violations.Add($"0x{p.Id:X4} sent with head 0x{p.Head:X2}");
        if (beforeStart && !NewGeneration && p.Id is not (RaceId.TwsPing or RaceId.TwsCommit))
        {
            yield return R(RacePacket.Command, RaceId.FotaCancel, 0x00, 0x80, 0x04);
            yield break;
        }
        if (beforeStart && NewGeneration && p.Id is not (RaceId.CheckAgentChannel or RaceId.GetBattery or RaceId.FotaGetVersion
                or RaceId.TwsQueryState or RaceId.TwsQueryPartition))
            Violations.Add($"0x{p.Id:X4} sent before the session was started");
        switch (p.Id)
        {
            case RaceId.FotaStart:
                if (NewGeneration ? d is not [3, _] : d is not [3]) Violations.Add("pair start payload " + Convert.ToHexString(d));
                if (NewGeneration) StartMode = d[^1];
                _sessionOpen = true;
                yield return R(RacePacket.Indication, p.Id, 0);
                break;
            case RaceId.FotaTransmitInterval:
                yield return R(RacePacket.Indication, p.Id, 0, 1, 0, 200, 0);
                break;
            case RaceId.CheckAgentChannel:
                yield return R(RacePacket.Response, p.Id, 0, (byte)Agent);
                break;
            case RaceId.TwsQueryPartition:
                yield return R(RacePacket.Indication, p.Id, [0, 0, Storage, .. Le(Base), .. Le((uint)Flash[0].Length), Storage, .. Le(Base), .. Le((uint)Flash[0].Length)]);
                break;
            case RaceId.FotaGetVersion:
                yield return R(RacePacket.Indication, p.Id, [0, d[0], 5, .. "1.0.0"u8]);
                break;
            case RaceId.TwsQueryState:
                yield return R(RacePacket.Indication, p.Id, [0, .. Le16(State[Agent]), .. Le16(State[Partner])]);
                break;
            case RaceId.FotaActive:
                if (NewGeneration) Violations.Add("the newer chips have no separate active-mode command");
                yield return R(RacePacket.Indication, p.Id, 0, d[0]);
                break;
            case RaceId.GetBattery:
                yield return R(RacePacket.Indication, p.Id, 0, d[0], 80);
                break;
            case RaceId.GetEraseStatus:
            {
                var flash = Flash[Bud(d[1])];
                uint addr = BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(2)), len = BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(6));
                int blocks = (int)(len / 4096);
                var bits = new byte[64];
                for (int i = 0; i < blocks; i++)
                    if (flash.AsSpan((int)(addr - Base) + i * 4096, 4096).IndexOfAnyExcept((byte)0xFF) < 0) bits[i / 8] |= (byte)(0x80 >> (i % 8));
                yield return R(RacePacket.Indication, p.Id, [0, d[0], d[1], .. Le(addr), .. Le(len), 64, 0, .. bits]);
                break;
            }
            case RaceId.GetSha256:
            {
                uint addr = BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(2)), len = BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(6));
                yield return R(RacePacket.Indication, p.Id, [0, d[0], d[1], .. Le(addr), .. Le(len), .. SHA256.HashData(Flash[Bud(d[1])].AsSpan((int)(addr - Base), (int)len))]);
                break;
            }
            case RaceId.FotaStartTransaction:
                yield return R(RacePacket.Response, p.Id, 0);
                break;
            case RaceId.TwsStartTransaction:
                yield return R(RacePacket.Indication, p.Id, 0);
                break;
            case RaceId.FotaWriteState:
                State[Agent] = BinaryPrimitives.ReadUInt16LittleEndian(d);
                yield return R(RacePacket.Response, p.Id, 0);
                break;
            case RaceId.TwsWriteState:
                State[Agent] = BinaryPrimitives.ReadUInt16LittleEndian(d);
                State[Partner] = BinaryPrimitives.ReadUInt16LittleEndian(d.AsSpan(2));
                yield return R(RacePacket.Indication, p.Id, 0);
                break;
            case RaceId.TwsErase:
            {
                if (d.Length != 18) Violations.Add("pair erase length " + d.Length);
                uint aLen = BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(1)), aAddr = BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(5));
                uint pLen = BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(10)), pAddr = BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(14));
                if (aLen == 4096) Flash[Agent].AsSpan((int)(aAddr - Base), 4096).Fill(0xFF); else if (aLen != 0 || aAddr != 0) Violations.Add("agent erase " + aLen);
                if (pLen == 4096) Flash[Partner].AsSpan((int)(pAddr - Base), 4096).Fill(0xFF); else if (pLen != 0 || pAddr != 0) Violations.Add("partner erase " + pLen);
                PairErases++;
                yield return R(RacePacket.Indication, p.Id, [0, .. d]);
                break;
            }
            case RaceId.Erase:
                Violations.Add("single-device erase used on a pair");
                break;
            case RaceId.Program:
            {
                Assert.Equal(2 + 261 * d[1], d.Length);
                var written = new List<byte>();
                bool bad = false;
                for (int n = 0; n < d[1]; n++)
                {
                    uint addr = BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(3 + 261 * n));
                    var page = d.AsSpan(7 + 261 * n, 256);
                    written.AddRange(Le(addr));
                    if (RaceCrc8.Compute(page) != d[2 + 261 * n]) { bad = true; break; }
                    var target = Flash[Agent].AsSpan((int)(addr - Base), 256);
                    for (int i = 0; i < 256; i++) target[i] &= page[i];
                    ProgramCount++;
                }
                yield return R(RacePacket.Response, p.Id, [bad ? (byte)1 : (byte)0, d[0], (byte)(written.Count / 4), .. written]);
                break;
            }
            case RaceId.FotaCheckIntegrity:
                bool ok = Flash[Bud(d[1])].AsSpan(0, Expected.Length).SequenceEqual(Expected);
                yield return R(RacePacket.Indication, p.Id, ok ? (byte)0 : (byte)1, 1, d[1]);
                break;
            case RaceId.RoleSwitch:
                if (RefuseRoleSwitch) { yield return R(RacePacket.Indication, p.Id, 1); break; }
                yield return R(RacePacket.Indication, p.Id, 0);
                Agent = Partner;
                RoleSwitches++;
                _drop = true;
                break;
            case RaceId.TwsPing:
                if (d.Length != 2 || d[0] != 1 || d[1] != (NewGeneration ? 1 : 0)) Violations.Add("pair ping payload " + Convert.ToHexString(d));
                Pings++;
                yield return R(RacePacket.Indication, p.Id, 0);
                break;
            case RaceId.FotaCancel:
                Cancelled = true;
                _sessionOpen = false;
                CancelScope = d[1];
                CancelReason = d[2];
                yield return R(RacePacket.Response, p.Id, 0);
                break;
            case RaceId.FotaCommit:
                Violations.Add("single-device commit used on a pair");
                break;
            case RaceId.TwsCommit:
                if (State[0] != 0x0311 || State[1] != 0x0311) Violations.Add("commit before both earbuds were finished");
                Committed = true;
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
public class AirohaPairTests
{
    public AirohaPairTests()
    {
        AirohaUpdater.ReplyTimeout = TimeSpan.FromMilliseconds(500);
        AirohaUpdater.BackgroundPause = TimeSpan.Zero;
        AirohaUpdater.PairPause = TimeSpan.Zero;
        AirohaUpdater.RoleSwitchPause = TimeSpan.FromMilliseconds(20);
        AirohaUpdater.ReconnectTimeout = TimeSpan.FromSeconds(2);
        AirohaUpdater.PingInterval = TimeSpan.FromMilliseconds(60);
        AirohaUpdater.PairCommitTimeout = TimeSpan.FromSeconds(3);
    }

    private static byte[] Image(int length = 7 * 4096 + 900, int seed = 11)
    {
        var image = new byte[length];
        new Random(seed).NextBytes(image);
        image.AsSpan(2 * 4096 + 256, 2048).Fill(0xFF);
        return image;
    }

    private static (AirohaUpdater Updater, Func<CancellationToken, Task<RaceLink>> Reopen) Open(FakeAirohaPair pair, bool background = true,
        AirohaChip chip = AirohaChip.Mt2811)
    {
        RaceLink Link()
        {
            var link = new RaceLink(pair.Connect());
            link.Start();
            return link;
        }
        return (new AirohaUpdater(Link(), background, chip), _ => Task.FromResult(Link()));
    }

    private static int DataPages(byte[] image)
    {
        int pages = 0;
        for (int offset = 0; offset < image.Length; offset += 256)
            if (image.AsSpan(offset, Math.Min(256, image.Length - offset)).IndexOfAnyExcept((byte)0xFF) >= 0) pages++;
        return pages;
    }

    [Fact]
    public async Task Blank_pair_gets_the_image_on_both_earbuds_with_one_role_switch()
    {
        var image = Image();
        var pair = new FakeAirohaPair(image, 16);
        var (updater, reopen) = Open(pair);
        var progress = new List<int>();
        updater.Progress += (_, pct) => progress.Add(pct);

        await updater.TransferPairAsync(image, reopen, default);

        Assert.Empty(pair.Violations);
        Assert.True(pair.Flash[0].AsSpan(0, image.Length).SequenceEqual(image));
        Assert.True(pair.Flash[1].AsSpan(0, image.Length).SequenceEqual(image));
        Assert.Equal(new ushort[] { 0x0311, 0x0311 }, pair.State);
        Assert.Equal(1, pair.RoleSwitches);
        Assert.Equal(2, pair.Connections);
        Assert.Equal(2 * DataPages(image), pair.ProgramCount);
        Assert.Equal(0, pair.PairErases);
        Assert.Equal(100, progress[^1]);
        Assert.Equal(progress.OrderBy(p => p), progress);
        Assert.False(pair.Committed);

        await Task.Delay(250);
        Assert.True(pair.Pings >= 2, $"pings: {pair.Pings}");
        await updater.CommitAsync(default);
        Assert.True(pair.Committed);
        Assert.Empty(pair.Violations);
    }

    [Fact]
    public async Task Foreground_transfer_asks_both_earbuds_for_active_mode()
    {
        var image = Image();
        var pair = new FakeAirohaPair(image, 16);
        var (updater, reopen) = Open(pair, background: false);
        await updater.TransferPairAsync(image, reopen, default);
        var active = pair.Received.Where(p => p.Id == RaceId.FotaActive).Select(p => p.Payload[0]).ToList();
        Assert.Equal(new byte[] { 0, 1, 0, 1 }, active);
        Assert.Empty(pair.Violations);
    }

    [Fact]
    public async Task Leftovers_on_either_earbud_are_erased_in_paired_commands()
    {
        var image = Image();
        var pair = new FakeAirohaPair(image, 16);
        new Random(1).NextBytes(pair.Flash[0].AsSpan(0, 5 * 4096));
        new Random(2).NextBytes(pair.Flash[1].AsSpan(0, 9 * 4096));
        var (updater, reopen) = Open(pair);

        await updater.TransferPairAsync(image, reopen, default);

        Assert.Empty(pair.Violations);
        Assert.True(pair.Flash[0].AsSpan(0, image.Length).SequenceEqual(image));
        Assert.True(pair.Flash[1].AsSpan(0, image.Length).SequenceEqual(image));
        Assert.Equal(8, pair.PairErases);
        var first = pair.Received.First(p => p.Id == RaceId.TwsErase).Payload;
        Assert.Equal(4096u, BinaryPrimitives.ReadUInt32LittleEndian(first.AsSpan(1)));
        Assert.Equal(4096u, BinaryPrimitives.ReadUInt32LittleEndian(first.AsSpan(10)));
    }

    [Fact]
    public async Task A_transfer_interrupted_after_the_first_earbud_resumes_with_the_second()
    {
        var image = Image(8 * 4096);
        var pair = new FakeAirohaPair(image, 16);
        image.CopyTo(pair.Flash[0], 0);
        pair.State[0] = 0x0311;
        image.AsSpan(0, 3 * 4096).CopyTo(pair.Flash[1]);
        var (updater, reopen) = Open(pair);

        await updater.TransferPairAsync(image, reopen, default);

        Assert.Empty(pair.Violations);
        Assert.Equal(1, pair.RoleSwitches);
        Assert.Equal(1, pair.Agent);
        Assert.True(pair.Flash[1].AsSpan(0, image.Length).SequenceEqual(image));
        Assert.Equal(5 * 16, pair.ProgramCount);
        Assert.Equal(new ushort[] { 0x0311, 0x0311 }, pair.State);
    }

    [Fact]
    public async Task A_pair_that_already_holds_the_image_is_verified_and_made_ready_without_writing()
    {
        var image = Image(8 * 4096);
        var pair = new FakeAirohaPair(image, 16);
        image.CopyTo(pair.Flash[0], 0);
        image.CopyTo(pair.Flash[1], 0);
        pair.State[0] = pair.State[1] = 0x0311;
        var (updater, reopen) = Open(pair);

        await updater.TransferPairAsync(image, reopen, default);

        Assert.Empty(pair.Violations);
        Assert.Equal(0, pair.ProgramCount);
        Assert.Equal(0, pair.PairErases);
        Assert.Equal(0, pair.RoleSwitches);
        Assert.Equal(2, pair.Received.Count(p => p.Id == RaceId.FotaCheckIntegrity));
        await updater.CommitAsync(default);
        Assert.True(pair.Committed);
    }

    [Fact]
    public async Task An_image_an_earbud_cannot_verify_cancels_the_pair_session()
    {
        var image = Image();
        var pair = new FakeAirohaPair(Image(seed: 12), 16);
        var (updater, reopen) = Open(pair);

        await Assert.ThrowsAsync<InvalidDataException>(() => updater.TransferPairAsync(image, reopen, default));

        await Task.Delay(100);
        Assert.True(pair.Cancelled);
        Assert.Equal(((byte?)3, (byte?)1), (pair.CancelScope, pair.CancelReason));
        Assert.NotEqual((ushort)0x0311, pair.State[0]);
        Assert.Equal(0, pair.RoleSwitches);
        Assert.False(pair.Committed);
    }

    [Fact]
    public async Task A_refused_role_switch_stops_the_transfer()
    {
        var image = Image();
        var pair = new FakeAirohaPair(image, 16) { RefuseRoleSwitch = true };
        var (updater, reopen) = Open(pair);
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => updater.TransferPairAsync(image, reopen, default));
        Assert.Contains("swap roles", ex.Message);
        Assert.True(pair.Flash[1].All(b => b == 0xFF));
        Assert.False(pair.Committed);
    }

    [Theory]
    [InlineData(AirohaChip.Mt2822, true, 0)]
    [InlineData(AirohaChip.Mt2833, false, 1)]
    [InlineData(AirohaChip.Mt2855, true, 2)]
    public async Task Newer_chip_pairs_ask_first_then_start_with_a_mode_and_update_both_earbuds(AirohaChip chip, bool background, int mode)
    {
        var image = Image();
        var pair = new FakeAirohaPair(image, 16) { NewGeneration = true };
        new Random(3).NextBytes(pair.Flash[1].AsSpan(0, 4 * 4096));
        var (updater, reopen) = Open(pair, background, chip);

        await updater.TransferPairAsync(image, reopen, default);

        Assert.Empty(pair.Violations);
        Assert.Equal((byte)mode, pair.StartMode);
        Assert.True(pair.Flash[0].AsSpan(0, image.Length).SequenceEqual(image));
        Assert.True(pair.Flash[1].AsSpan(0, image.Length).SequenceEqual(image));
        Assert.Equal(new ushort[] { 0x0311, 0x0311 }, pair.State);
        Assert.Equal(1, pair.RoleSwitches);
        Assert.Equal(2, pair.Received.Count(p => p.Id == RaceId.FotaStart));
        var ids = pair.Received.Where(p => p.Type == RacePacket.Command).Select(p => p.Id).ToList();
        Assert.True(ids.IndexOf(RaceId.TwsQueryState) < ids.IndexOf(RaceId.FotaStart));
        Assert.True(ids.IndexOf(RaceId.TwsQueryPartition) < ids.IndexOf(RaceId.FotaStart));

        await Task.Delay(250);
        Assert.True(pair.Pings >= 2, $"pings: {pair.Pings}");
        await updater.CommitAsync(default);
        Assert.True(pair.Committed);
        Assert.Empty(pair.Violations);
    }

    [Fact]
    public async Task Newer_chip_pairs_reverify_a_finished_agent_before_swapping()
    {
        var image = Image(8 * 4096);
        var pair = new FakeAirohaPair(image, 16) { NewGeneration = true };
        image.CopyTo(pair.Flash[0], 0);
        pair.State[0] = 0x0311;
        var (updater, reopen) = Open(pair, chip: AirohaChip.Mt2833);

        await updater.TransferPairAsync(image, reopen, default);

        Assert.Empty(pair.Violations);
        Assert.Equal(1, pair.RoleSwitches);
        Assert.True(pair.Flash[1].AsSpan(0, image.Length).SequenceEqual(image));
        Assert.Equal(DataPages(image), pair.ProgramCount);
        var ids = pair.Received.Where(p => p.Type == RacePacket.Command).Select(p => p.Id).ToList();
        Assert.True(ids.IndexOf(RaceId.FotaCheckIntegrity) < ids.IndexOf(RaceId.RoleSwitch));
        Assert.Equal(new ushort[] { 0x0311, 0x0311 }, pair.State);
    }

    [Fact]
    public async Task Newer_chip_pairs_keep_one_block_of_the_partition_free()
    {
        var image = Image(16 * 4096 - 100);
        var pair = new FakeAirohaPair(image, 16) { NewGeneration = true };
        var (updater, reopen) = Open(pair, chip: AirohaChip.Mt2822);
        await Assert.ThrowsAsync<InvalidDataException>(() => updater.TransferPairAsync(image, reopen, default));
        Assert.DoesNotContain(pair.Received, p => p.Id is RaceId.FotaStart or RaceId.TwsErase or RaceId.Program);
        Assert.False(pair.Cancelled);
    }

    [Fact]
    public async Task Pairs_on_the_older_ab1562_family_are_refused_before_anything_is_sent()
    {
        var image = Image();
        var pair = new FakeAirohaPair(image, 16);
        var link = new RaceLink(pair.Connect());
        link.Start();
        var updater = new AirohaUpdater(link, true, AirohaChip.Ab1562);
        await Assert.ThrowsAsync<NotSupportedException>(() => updater.TransferPairAsync(image, _ => Task.FromResult(link), default));
        Assert.Empty(pair.Received);
        await link.DisposeAsync();
    }
}
