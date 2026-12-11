using System.Buffers.Binary;
using System.IO.Pipelines;
using System.Security.Cryptography;
using System.Text;
using SCFlow.Protocol.Update.Airoha;

namespace SCFlow.Protocol.Tests;

internal sealed class FakeAirohaDevice
{
    public const uint Base = 0x0800_0000;
    public const byte Storage = 0x00;
    public readonly byte[] Flash;
    public readonly byte[] Expected;
    public ushort State = 0xFFFF;
    public string ChipName = "MT2811";
    public readonly List<RacePacket> Received = new();
    public int ProgramCount, EraseCount, DropEveryNthProgram, FailStartStatus, Pings;
    public bool Committed, Cancelled, RefuseActive, SendCancelOnFirstProgram;
    public bool NewGeneration;
    public bool SessionOpen;
    public byte? StartMode;
    public readonly List<string> Violations = new();
    public byte? CancelReason;
    private int _programSeen;
    public byte LeRole;
    public FakeAirohaDevice? LePartner;
    public int MaxPagesSeen, PairCommits;
    public bool HangUpOnProgram;
    private PipeWriter? _toHost;
    private async Task DropAsync() { Committed = true; if (_toHost != null) await _toHost.CompleteAsync(); }

    public FakeAirohaDevice(byte[] expected, int partitionBlocks)
    {
        Expected = expected;
        Flash = new byte[partitionBlocks * 4096];
        Array.Fill(Flash, (byte)0xFF);
    }

    public (Stream Host, Task Run, CancellationTokenSource Cts) Start()
    {
        var a = new Pipe(); var b = new Pipe();
        var cts = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var device = new Duplex(b.Reader.AsStream(), a.Writer.AsStream());
        var host = new Duplex(a.Reader.AsStream(), b.Writer.AsStream());
        _toHost = a.Writer;
        return (host, RunAsync(device, a.Writer, cts.Token), cts);
    }

    private async Task RunAsync(Stream s, PipeWriter toHost, CancellationToken ct)
    {
        var head = new byte[4];
        try
        {
            while (!ct.IsCancellationRequested)
            {
                await s.ReadExactlyAsync(head, ct);
                int len = BinaryPrimitives.ReadUInt16LittleEndian(head.AsSpan(2));
                var body = new byte[len];
                await s.ReadExactlyAsync(body, ct);
                var p = new RacePacket(head[0], head[1], BinaryPrimitives.ReadUInt16LittleEndian(body), body[2..]);
                lock (Received) Received.Add(p);
                foreach (var reply in React(p)) await s.WriteAsync(reply.ToBytes(), ct);
                if (Committed) { await toHost.CompleteAsync(); return; }
            }
        }
        catch (Exception) { }
    }

    private static RacePacket R(byte type, ushort id, params byte[] payload) => new(RacePacket.HeadFota, type, id, payload);
    private static byte[] Le(uint v) => BitConverter.GetBytes(v);

    private IEnumerable<RacePacket> React(RacePacket p)
    {
        if (p.Type != RacePacket.Command)
        {
            if (p.Id == RaceId.FotaCancel) Cancelled = true;
            yield break;
        }
        var d = p.Payload;
        if (LeRole == 0x20 && p.Id is (RaceId.FotaStart or RaceId.FotaCancel or RaceId.TwsCommit or RaceId.FotaCommit))
            Violations.Add($"0x{p.Id:X4} sent to the partner");
        if (p.Id is not (RaceId.ReadNvKey or RaceId.GetDeviceRole))
        {
            bool beforeStart = !SessionOpen && p.Id != RaceId.FotaStart;
            byte expectedHead = NewGeneration && beforeStart ? RacePacket.HeadPlain : RacePacket.HeadFota;
            if (p.Head != expectedHead) Violations.Add($"0x{p.Id:X4} sent with head 0x{p.Head:X2}");
            if (!NewGeneration && beforeStart)
            {
                yield return R(RacePacket.Command, RaceId.FotaCancel, 0x00, 0x80, 0x04);
                yield break;
            }
            if (NewGeneration && beforeStart && p.Id is not (RaceId.GetBattery or RaceId.FotaGetVersion or RaceId.FotaQueryState or RaceId.FotaInquiry
                    or RaceId.TwsPing or RaceId.FotaCommit))
                Violations.Add($"0x{p.Id:X4} sent before the session was started");
        }
        switch (p.Id)
        {
            case RaceId.GetBattery:
                yield return R(RacePacket.Indication, p.Id, 0, d[0], 80);
                break;
            case RaceId.TwsPing:
                if (d is not [1, 0]) Violations.Add("single-headset ping payload " + Convert.ToHexString(d));
                Pings++;
                yield return R(RacePacket.Indication, p.Id, 0);
                break;
            case RaceId.FotaGetVersion:
                yield return R(RacePacket.Indication, p.Id, [0, d[0], 5, .. "1.0.0"u8]);
                break;
            case RaceId.ReadNvKey:
                var name = Encoding.ASCII.GetBytes(ChipName);
                yield return new RacePacket(RacePacket.HeadPlain, RacePacket.Response, p.Id, [(byte)name.Length, 0, .. name]);
                break;
            case RaceId.FotaStart:
                if (LeRole != 0)
                {
                    if (d.Length != 2 || d[0] != (LePartner != null ? 3 : 1) || (d[1] & 0x10) == 0) Violations.Add("LE start payload " + Convert.ToHexString(d));
                    if (LePartner != null) LePartner.SessionOpen = true;
                }
                else if (d.Length != (NewGeneration ? 2 : 1) || d[0] != 1) Violations.Add("start payload " + Convert.ToHexString(d));
                if (FailStartStatus == 0) { SessionOpen = true; StartMode = NewGeneration ? d[1] : null; }
                yield return R(RacePacket.Indication, p.Id, (byte)FailStartStatus);
                break;
            case RaceId.GetDeviceRole:
                yield return new RacePacket(RacePacket.HeadPlain, RacePacket.Response, p.Id, [0, LeRole]);
                break;
            case RaceId.TwsQueryState:
                var other = LePartner!.State;
                yield return R(RacePacket.Indication, p.Id, 0, (byte)State, (byte)(State >> 8), (byte)other, (byte)(other >> 8));
                break;
            case RaceId.TwsCommit:
                if (State != 0x0311 || LePartner!.State != 0x0311) Violations.Add("committed before both were finished");
                PairCommits++;
                Committed = true;
                _ = LePartner!.DropAsync();
                break;
            case RaceId.FotaTransmitInterval:
                yield return R(RacePacket.Indication, p.Id, 0, 0, 0, 50, 0);
                break;
            case RaceId.FotaInquiry:
                yield return R(RacePacket.Response, p.Id, [0, 1, Storage, .. Le(Base), .. Le((uint)Flash.Length)]);
                break;
            case RaceId.FotaQueryState:
                yield return R(RacePacket.Response, p.Id, 0, (byte)State, (byte)(State >> 8));
                break;
            case RaceId.FotaActive:
                yield return R(RacePacket.Indication, p.Id, RefuseActive ? (byte)1 : (byte)0, d[0]);
                break;
            case RaceId.GetEraseStatus:
            {
                uint addr = BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(2)), len = BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(6));
                int blocks = (int)(len / 4096);
                var bits = new byte[(blocks + 7) / 8];
                for (int i = 0; i < blocks; i++)
                    if (Flash.AsSpan((int)(addr - Base) + i * 4096, 4096).IndexOfAnyExcept((byte)0xFF) < 0) bits[i / 8] |= (byte)(0x80 >> (i % 8));
                yield return R(RacePacket.Indication, p.Id, [0, d[0], d[1], .. Le(addr), .. Le(len), (byte)bits.Length, (byte)(bits.Length >> 8), .. bits]);
                break;
            }
            case RaceId.GetSha256:
            {
                uint addr = BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(2)), len = BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(6));
                yield return R(RacePacket.Indication, p.Id, [0, d[0], d[1], .. Le(addr), .. Le(len), .. SHA256.HashData(Flash.AsSpan((int)(addr - Base), (int)len))]);
                break;
            }
            case RaceId.FotaStartTransaction:
                yield return R(RacePacket.Response, p.Id, 0);
                break;
            case RaceId.FotaWriteState:
                State = BinaryPrimitives.ReadUInt16LittleEndian(d);
                if (LeRole != 0 && State is not (0x0211 or 0x0311)) Violations.Add($"state 0x{State:X4} written over LE");
                yield return R(RacePacket.Response, p.Id, 0);
                break;
            case RaceId.Erase:
            {
                uint len = BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(1)), addr = BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(5));
                Assert.Equal(4096u, len);
                Assert.Equal(0u, (addr - Base) % 4096);
                Flash.AsSpan((int)(addr - Base), 4096).Fill(0xFF);
                EraseCount++;
                yield return R(RacePacket.Indication, p.Id, [0, d[0], .. Le(len), .. Le(addr)]);
                break;
            }
            case RaceId.Program:
            {
                Assert.Equal(2 + 261 * d[1], d.Length);
                MaxPagesSeen = Math.Max(MaxPagesSeen, d[1]);
                _programSeen++;
                if (HangUpOnProgram && _programSeen == 3) { _ = DropAsync(); break; }
                if (SendCancelOnFirstProgram && _programSeen == 1)
                {
                    yield return R(RacePacket.Command, RaceId.FotaCancel, 7, 1, CancelReason ?? 4);
                    break;
                }
                if (DropEveryNthProgram > 0 && _programSeen % DropEveryNthProgram == 0) break;
                var written = new List<byte>();
                bool bad = false;
                for (int n = 0; n < d[1]; n++)
                {
                    uint addr = BinaryPrimitives.ReadUInt32LittleEndian(d.AsSpan(3 + 261 * n));
                    var page = d.AsSpan(7 + 261 * n, 256);
                    written.AddRange(Le(addr));
                    if (RaceCrc8.Compute(page) != d[2 + 261 * n]) { bad = true; break; }
                    var target = Flash.AsSpan((int)(addr - Base), 256);
                    for (int i = 0; i < 256; i++) target[i] &= page[i];
                    ProgramCount++;
                }
                yield return R(RacePacket.Response, p.Id, [bad ? (byte)1 : (byte)0, d[0], (byte)(written.Count / 4), .. written]);
                break;
            }
            case RaceId.FotaCheckIntegrity:
                bool ok = Flash.AsSpan(0, Expected.Length).SequenceEqual(Expected);
                yield return R(RacePacket.Indication, p.Id, ok ? (byte)0 : (byte)1, 1, 0);
                break;
            case RaceId.FotaCancel:
                Cancelled = true;
                SessionOpen = false;
                CancelReason = d[2];
                yield return R(RacePacket.Response, p.Id, 0);
                break;
            case RaceId.FotaCommit:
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
public class AirohaUpdateTests
{
    public AirohaUpdateTests()
    {
        AirohaUpdater.ReplyTimeout = TimeSpan.FromMilliseconds(400);
        AirohaUpdater.CommitTimeout = TimeSpan.FromSeconds(3);
        AirohaUpdater.BackgroundPause = TimeSpan.Zero;
    }

    private static byte[] Image(int length = 9 * 4096 + 700, int seed = 7)
    {
        var image = new byte[length];
        new Random(seed).NextBytes(image);
        if (length > 3 * 4096) image.AsSpan(4096 + 512, 4096).Fill(0xFF);
        return image;
    }

    private static async Task<(AirohaUpdater Updater, RaceLink Link)> Open(FakeAirohaDevice device, bool background = false,
        AirohaChip chip = AirohaChip.Mt2811)
    {
        var (host, _, _) = device.Start();
        var link = new RaceLink(host);
        link.Start();
        await Task.Yield();
        return (new AirohaUpdater(link, background, chip), link);
    }

    [Theory]
    [InlineData(AirohaChip.Mt2822, true, 0)]
    [InlineData(AirohaChip.Mt2833, true, 0)]
    [InlineData(AirohaChip.Mt2833, false, 1)]
    [InlineData(AirohaChip.Mt2855, true, 2)]
    [InlineData(AirohaChip.Mt2855, false, 1)]
    public async Task Newer_chips_query_first_start_with_a_mode_and_ping_until_commit(AirohaChip chip, bool background, int mode)
    {
        var image = Image();
        var device = new FakeAirohaDevice(image, 16) { NewGeneration = true };
        new Random(4).NextBytes(device.Flash.AsSpan(0, 3 * 4096));
        AirohaUpdater.PingInterval = TimeSpan.FromMilliseconds(60);
        var (updater, link) = await Open(device, background, chip);

        await updater.TransferAsync(image, default);

        Assert.Empty(device.Violations);
        Assert.Equal((byte)mode, device.StartMode);
        Assert.Equal(chip == AirohaChip.Mt2855 ? 2 : 1, device.MaxPagesSeen);
        Assert.True(device.Flash.AsSpan(0, image.Length).SequenceEqual(image));
        var ids = device.Received.Where(p => p.Type == RacePacket.Command).Select(p => p.Id).ToList();
        Assert.True(ids.IndexOf(RaceId.FotaInquiry) < ids.IndexOf(RaceId.FotaStart));
        Assert.DoesNotContain(RaceId.FotaActive, ids);
        var states = device.Received.Where(p => p.Id == RaceId.FotaWriteState).Select(p => Convert.ToHexString(p.Payload)).ToList();
        Assert.Equal(["0002", "0102", "1002", "1102"], states);
        Assert.Equal(AirohaUpdater.StateTransferred, device.State);
        var hashSpans = device.Received.Where(p => p.Id == RaceId.GetEraseStatus).Select(p => BinaryPrimitives.ReadUInt32LittleEndian(p.Payload.AsSpan(6)));
        Assert.All(hashSpans, span => Assert.True(span <= 512 * 1024));

        await Task.Delay(250);
        Assert.True(device.Pings >= 2, $"pings: {device.Pings}");
        Assert.Empty(device.Violations);

        await updater.CommitAsync(default);
        Assert.True(device.Committed);
        await link.DisposeAsync();
    }

    [Fact]
    public async Task Newer_chips_keep_one_block_of_the_partition_free()
    {
        var image = Image(16 * 4096 - 100);
        var device = new FakeAirohaDevice(image, 16) { NewGeneration = true };
        var (updater, link) = await Open(device, chip: AirohaChip.Mt2833);
        await Assert.ThrowsAsync<InvalidDataException>(() => updater.TransferAsync(image, default));
        Assert.DoesNotContain(device.Received, p => p.Id is RaceId.FotaStart or RaceId.Erase or RaceId.Program);
        await link.DisposeAsync();
    }

    [Fact]
    public async Task Newer_chips_with_an_image_waiting_do_not_open_a_session()
    {
        var image = Image();
        var device = new FakeAirohaDevice(image, 16) { NewGeneration = true, State = AirohaUpdater.StateTransferred };
        var (updater, link) = await Open(device, chip: AirohaChip.Mt2822);
        await updater.TransferAsync(image, default);
        Assert.DoesNotContain(device.Received, p => p.Id is RaceId.FotaStart or RaceId.Erase or RaceId.Program);
        await link.DisposeAsync();
    }

    [Fact]
    public async Task The_older_ab1562_family_is_refused()
    {
        var device = new FakeAirohaDevice(Image(), 16);
        var (updater, link) = await Open(device, chip: AirohaChip.Ab1562);
        await Assert.ThrowsAsync<NotSupportedException>(() => updater.TransferAsync(Image(), default));
        Assert.Empty(device.Received);
        await link.DisposeAsync();
    }

    [Fact]
    public async Task Mt2811_headsets_refuse_queries_outside_a_session_like_the_real_one()
    {
        var device = new FakeAirohaDevice(Image(), 16);
        var (updater, link) = await Open(device);
        var ex = await Assert.ThrowsAsync<RaceCancelledException>(() => updater.QueryAsync(default));
        Assert.Equal((byte)4, ex.Reason);
        await link.DisposeAsync();
    }

    [Fact]
    public void Packets_use_the_race_layout()
    {
        Assert.Equal(new byte[] { 0x15, 0x5A, 0x03, 0x00, 0x08, 0x1C, 0x01 }, RacePacket.Cmd(RaceId.FotaStart, 1).ToBytes());
        Assert.Equal(new byte[] { 0x15, 0x5A, 0x02, 0x00, 0x04, 0x1C }, RacePacket.Cmd(RaceId.FotaQueryState).ToBytes());
    }

    [Fact]
    public void Page_checksum_matches_the_library()
    {
        Assert.Equal(0x00, RaceCrc8.Compute([]));
        Assert.Equal(0x8C, RaceCrc8.Compute([0x01]));
        Assert.Equal(RaceCrc8.Compute([0x12, 0x34]), RaceCrc8.Compute([0x12, 0x34]));
        Assert.NotEqual(RaceCrc8.Compute([0x12, 0x34]), RaceCrc8.Compute([0x12, 0x35]));
    }

    [Theory]
    [InlineData("MT2811", AirohaChip.Mt2811)]
    [InlineData("AB1562A", AirohaChip.Ab1562)]
    [InlineData("MT2822S", AirohaChip.Mt2822)]
    [InlineData("AB1568", AirohaChip.Mt2822)]
    [InlineData("MT2833", AirohaChip.Mt2833)]
    [InlineData("AB1585", AirohaChip.Mt2833)]
    [InlineData("MT2855", AirohaChip.Mt2855)]
    [InlineData("", AirohaChip.Mt2811)]
    public void Chip_family_follows_the_name_as_in_the_app(string name, AirohaChip chip) => Assert.Equal(chip, AirohaUpdater.ChipFromName(name));

    [Fact]
    public async Task Reads_chip_name_and_partition_without_changing_anything()
    {
        var device = new FakeAirohaDevice(Image(), 16) { State = 0x0201, NewGeneration = true, ChipName = "MT2833" };
        var (updater, link) = await Open(device, chip: AirohaChip.Mt2833);
        Assert.Equal("MT2833", await updater.ReadChipNameAsync(default));
        var info = await updater.QueryAsync(default);
        Assert.Equal(new AirohaFotaInfo(FakeAirohaDevice.Storage, FakeAirohaDevice.Base, 16 * 4096, 0x0201), info);
        Assert.False(info.ImageReady);
        Assert.All(device.Flash, b => Assert.Equal(0xFF, b));
        Assert.Equal(0x0201, device.State);
        Assert.DoesNotContain(device.Received, p => p.Id is RaceId.FotaStart or RaceId.Erase or RaceId.Program or RaceId.FotaWriteState);
        await link.DisposeAsync();
    }

    [Fact]
    public async Task Dry_run_reads_then_cancels_and_writes_nothing()
    {
        var image = Image();
        var device = new FakeAirohaDevice(image, 16) { State = 0x0201 };
        image.AsSpan(0, 3 * 4096).CopyTo(device.Flash);
        var before = device.Flash.ToArray();
        var (updater, link) = await Open(device, background: true);

        var r = await updater.DryRunAsync(default);

        Assert.Equal((16, 13, true), (r.Blocks, r.ErasedBlocks, r.FirstBlockMatchesHash));
        Assert.Equal(0x0201, r.Info.State);
        Assert.Equal(before, device.Flash);
        Assert.Equal(0x0201, device.State);
        Assert.True(device.Cancelled);
        Assert.Equal((byte)0, device.CancelReason);
        Assert.DoesNotContain(device.Received, p => p.Id is RaceId.Erase or RaceId.Program or RaceId.FotaWriteState or RaceId.FotaCommit or RaceId.FotaStartTransaction);
        await link.DisposeAsync();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Transfers_to_a_blank_partition_then_commits(bool background)
    {
        var image = Image();
        var device = new FakeAirohaDevice(image, 16);
        var (updater, link) = await Open(device, background);
        var progress = new List<int>();
        updater.Progress += (_, pct) => progress.Add(pct);

        await updater.TransferAsync(image, default);

        Assert.True(device.Flash.AsSpan(0, image.Length).SequenceEqual(image));
        Assert.Equal(AirohaUpdater.StateTransferred, device.State);
        Assert.Equal(0, device.EraseCount);
        Assert.Equal(background, device.Received.All(p => p.Id != RaceId.FotaActive));
        Assert.Equal(10 * 16 - 16 - 13, device.ProgramCount);
        Assert.Equal(progress.OrderBy(p => p), progress);
        Assert.Equal(100, progress[^1]);
        Assert.False(device.Committed);

        await updater.CommitAsync(default);
        Assert.True(device.Committed);
        await link.DisposeAsync();
    }

    [Fact]
    public async Task Erases_whatever_another_image_left_behind()
    {
        var image = Image();
        var device = new FakeAirohaDevice(image, 16);
        new Random(99).NextBytes(device.Flash.AsSpan(0, 12 * 4096));
        var (updater, link) = await Open(device);

        await updater.TransferAsync(image, default);

        Assert.True(device.Flash.AsSpan(0, image.Length).SequenceEqual(image));
        Assert.Equal(10, device.EraseCount);
        Assert.Equal(AirohaUpdater.StateTransferred, device.State);
        await link.DisposeAsync();
    }

    [Fact]
    public async Task Resumes_an_interrupted_transfer_without_resending_what_is_there()
    {
        var image = Image();
        var device = new FakeAirohaDevice(image, 16);
        image.AsSpan(0, 4 * 4096).CopyTo(device.Flash);
        var (updater, link) = await Open(device);

        await updater.TransferAsync(image, default);

        Assert.True(device.Flash.AsSpan(0, image.Length).SequenceEqual(image));
        Assert.Equal(0, device.EraseCount);
        Assert.DoesNotContain(device.Received, p => p.Id == RaceId.Program &&
            BinaryPrimitives.ReadUInt32LittleEndian(p.Payload.AsSpan(3)) < FakeAirohaDevice.Base + 4 * 4096);
        await link.DisposeAsync();
    }

    [Fact]
    public async Task Resumed_part_followed_by_leftovers_is_erased_not_programmed_over()
    {
        var image = Image();
        var device = new FakeAirohaDevice(image, 16);
        image.AsSpan(0, 2 * 4096).CopyTo(device.Flash);
        new Random(5).NextBytes(device.Flash.AsSpan(6 * 4096, 4096));
        var (updater, link) = await Open(device);

        await updater.TransferAsync(image, default);

        Assert.True(device.Flash.AsSpan(0, image.Length).SequenceEqual(image));
        Assert.Equal(1, device.EraseCount);
        await link.DisposeAsync();
    }

    [Fact]
    public async Task A_complete_image_already_on_the_headset_is_only_verified()
    {
        var image = Image(8 * 4096);
        var device = new FakeAirohaDevice(image, 16);
        image.CopyTo(device.Flash, 0);
        var (updater, link) = await Open(device);

        await updater.TransferAsync(image, default);

        Assert.Equal(0, device.ProgramCount);
        Assert.Equal(0, device.EraseCount);
        Assert.Equal(AirohaUpdater.StateTransferred, device.State);
        await link.DisposeAsync();
    }

    [Fact]
    public async Task Lost_answers_are_retried()
    {
        var image = Image();
        var device = new FakeAirohaDevice(image, 16) { DropEveryNthProgram = 5 };
        var (updater, link) = await Open(device);
        await updater.TransferAsync(image, default);
        Assert.True(device.Flash.AsSpan(0, image.Length).SequenceEqual(image));
        await link.DisposeAsync();
    }

    [Fact]
    public async Task An_image_the_headset_cannot_verify_is_never_marked_transferred()
    {
        var image = Image();
        var device = new FakeAirohaDevice(Image(seed: 8), 16);
        var (updater, link) = await Open(device);

        await Assert.ThrowsAsync<InvalidDataException>(() => updater.TransferAsync(image, default));

        Assert.NotEqual(AirohaUpdater.StateTransferred, device.State);
        await Task.Delay(100);
        Assert.True(device.Cancelled);
        Assert.Equal((byte)1, device.CancelReason);
        Assert.False(device.Committed);
        await link.DisposeAsync();
    }

    [Fact]
    public async Task An_image_larger_than_the_partition_is_refused_before_any_write()
    {
        var image = Image(20 * 4096);
        var device = new FakeAirohaDevice(image, 16);
        var (updater, link) = await Open(device);
        await Assert.ThrowsAsync<InvalidDataException>(() => updater.TransferAsync(image, default));
        Assert.DoesNotContain(device.Received, p => p.Id is RaceId.Erase or RaceId.Program or RaceId.FotaWriteState);
        await link.DisposeAsync();
    }

    [Fact]
    public async Task A_refused_start_touches_nothing()
    {
        var image = Image();
        var device = new FakeAirohaDevice(image, 16) { FailStartStatus = 1 };
        var (updater, link) = await Open(device);
        await Assert.ThrowsAsync<InvalidOperationException>(() => updater.TransferAsync(image, default));
        Assert.DoesNotContain(device.Received, p => p.Id is RaceId.Erase or RaceId.Program or RaceId.FotaWriteState or RaceId.FotaCancel);
        await link.DisposeAsync();
    }

    [Fact]
    public async Task The_headset_cancelling_stops_the_transfer_with_its_reason()
    {
        var image = Image();
        var device = new FakeAirohaDevice(image, 16) { SendCancelOnFirstProgram = true, CancelReason = 4 };
        var (updater, link) = await Open(device);
        var ex = await Assert.ThrowsAsync<RaceCancelledException>(() => updater.TransferAsync(image, default));
        Assert.Equal((byte)4, ex.Reason);
        Assert.Contains("does not allow", ex.Message);
        Assert.NotEqual(AirohaUpdater.StateTransferred, device.State);
        await link.DisposeAsync();
    }

    [Fact]
    public async Task Cancelling_from_the_pc_tells_the_headset()
    {
        var image = Image(200 * 4096);
        var device = new FakeAirohaDevice(image, 256);
        var (updater, link) = await Open(device);
        using var cts = new CancellationTokenSource();
        updater.Progress += (text, _) => { if (text.StartsWith("Sending")) cts.Cancel(); };
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => updater.TransferAsync(image, cts.Token));
        await Task.Delay(150);
        Assert.True(device.Cancelled);
        Assert.Equal((byte)0, device.CancelReason);
        Assert.False(device.Committed);
        await link.DisposeAsync();
    }
}
