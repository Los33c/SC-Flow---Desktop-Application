using System.Buffers.Binary;
using System.IO.Pipelines;
using SCFlow.Protocol.Update.Gaia;

namespace SCFlow.Protocol.Tests;

internal sealed class FakeGaiaDevice(byte[] expected)
{
    public readonly MemoryStream Stored = new();
    public byte[]? StoredId;
    public byte ResumePoint;
    public int Connections, Restarts, ChunkSize = 240, SyncErrorsLeft, ValidationDelaysLeft;
    public ushort SyncErrorCode = 0x81;
    public byte StartStatus;
    public bool Committed, Aborted, UpgradeConnected, NeverComeBack;
    public readonly List<byte> Opcodes = new();
    public readonly List<string> Violations = new();
    private bool _registered, _drop;
    public bool Dropped => _drop;
    public void NewConnection() => _registered = UpgradeConnected = _drop = false;

    public Task<Stream> Connect()
    {
        if (NeverComeBack && Restarts > 0) return Task.FromException<Stream>(new IOException("not reachable"));
        var a = new Pipe(); var b = new Pipe();
        Connections++;
        _registered = false;
        UpgradeConnected = false;
        _drop = false;
        _ = RunAsync(new Duplex(b.Reader.AsStream(), a.Writer.AsStream()), a.Writer);
        return Task.FromResult<Stream>(new Duplex(a.Reader.AsStream(), b.Writer.AsStream()));
    }

    private async Task RunAsync(Stream s, PipeWriter toHost)
    {
        var head = new byte[8];
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        try
        {
            while (true)
            {
                await s.ReadExactlyAsync(head, cts.Token);
                if (head[0] != 0xFF || head[1] != 1) { Violations.Add("bad frame start"); return; }
                var payload = new byte[head[3]];
                await s.ReadExactlyAsync(payload, cts.Token);
                var p = new GaiaPacket(BinaryPrimitives.ReadUInt16BigEndian(head.AsSpan(4)), BinaryPrimitives.ReadUInt16BigEndian(head.AsSpan(6)), payload);
                foreach (var reply in React(p)) await s.WriteAsync(reply.ToBytes(), cts.Token);
                if (_drop) { await toHost.CompleteAsync(); return; }
            }
        }
        catch (Exception) { }
    }

    private static GaiaPacket Ack(GaiaPacket p, byte status = 0) => new(p.Vendor, (ushort)(p.Command | GaiaPacket.AckBit), [status]);
    private static GaiaPacket Vmu(byte opcode, params byte[] data) =>
        new(GaiaPacket.VendorCsr, GaiaId.EventNotification, [GaiaId.EventVmuPacket, .. new VmuPacket(opcode, data).ToBytes()]);
    private static byte[] Be(int v) => [(byte)(v >> 24), (byte)(v >> 16), (byte)(v >> 8), (byte)v];

    private GaiaPacket DataRequest(int skip = 0) => Vmu(GaiaId.DataBytesReq, [.. Be(ChunkSize), .. Be(skip)]);

    internal IEnumerable<GaiaPacket> React(GaiaPacket p)
    {
        if (p.Vendor != GaiaPacket.VendorCsr) { Violations.Add($"vendor {p.Vendor:X4}"); yield break; }
        switch (p.Command)
        {
            case GaiaId.UpgradeConnect:
                yield return Ack(p, UpgradeConnected ? (byte)6 : (byte)0);
                UpgradeConnected = true;
                yield break;
            case GaiaId.RegisterNotification:
                if (p.Payload is not [GaiaId.EventVmuPacket]) Violations.Add("register payload");
                _registered = true;
                yield return Ack(p);
                yield break;
            case GaiaId.UpgradeDisconnect:
                UpgradeConnected = false;
                yield return Ack(p);
                yield break;
            case GaiaId.UpgradeControl:
                break;
            default:
                Violations.Add($"unexpected command {p.Command:X4}");
                yield break;
        }
        if (!UpgradeConnected || !_registered) Violations.Add("upgrade packet before connect / register");
        var vmu = VmuPacket.Parse(p.Payload);
        if (vmu == null) { yield return Ack(p, 5); yield break; }
        lock (Opcodes) Opcodes.Add(vmu.Opcode);
        yield return Ack(p);
        switch (vmu.Opcode)
        {
            case GaiaId.SyncReq:
                if (SyncErrorsLeft > 0) { SyncErrorsLeft--; yield return Vmu(GaiaId.ErrorWarnInd, (byte)(SyncErrorCode >> 8), (byte)SyncErrorCode); break; }
                if (StoredId != null && !StoredId.AsSpan().SequenceEqual(vmu.Data)) { Stored.SetLength(0); ResumePoint = 0; }
                StoredId = vmu.Data;
                yield return Vmu(GaiaId.SyncCfm, [ResumePoint, .. vmu.Data, 3]);
                break;
            case GaiaId.StartReq:
                yield return Vmu(GaiaId.StartCfm, StartStatus, 0x0E, 0x10);
                break;
            case GaiaId.StartDataReq:
                yield return DataRequest(skip: (int)Stored.Length);
                break;
            case GaiaId.Data:
                if (vmu.Data.Length - 1 > ChunkSize) Violations.Add("more data than asked for");
                Stored.Write(vmu.Data, 1, vmu.Data.Length - 1);
                if (vmu.Data[0] == 0) yield return DataRequest();
                else if (Stored.Length != expected.Length) Violations.Add($"last flag at {Stored.Length} of {expected.Length}");
                break;
            case GaiaId.IsValidationDoneReq:
                if (ValidationDelaysLeft > 0) { ValidationDelaysLeft--; yield return Vmu(GaiaId.IsValidationDoneCfm, 0x00, 0x64); break; }
                if (Stored.ToArray().AsSpan().SequenceEqual(expected)) { ResumePoint = 2; yield return Vmu(GaiaId.TransferCompleteInd); }
                else yield return Vmu(GaiaId.ErrorWarnInd, 0x00, 0x21);
                break;
            case GaiaId.TransferCompleteRes:
                if (ResumePoint != 2) Violations.Add("transfer confirmed before validation");
                ResumePoint = 3;
                Restarts++;
                _drop = true;
                break;
            case GaiaId.InProgressRes:
                if (ResumePoint != 3) Violations.Add("in-progress confirmed in the wrong state");
                ResumePoint = 4;
                yield return Vmu(GaiaId.CommitReq);
                break;
            case GaiaId.CommitCfm:
                if (ResumePoint != 4) Violations.Add("commit in the wrong state");
                Committed = true;
                yield return Vmu(GaiaId.CompleteInd);
                break;
            case GaiaId.AbortReq:
                Aborted = true;
                Stored.SetLength(0);
                ResumePoint = 0;
                StoredId = null;
                yield return Vmu(GaiaId.AbortCfm);
                break;
        }
    }

    internal sealed class Duplex(Stream read, Stream write) : Stream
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

internal sealed class FakeGaiaPair(byte[] expected)
{
    public readonly FakeGaiaDevice Left = new(expected), Right = new(expected);
    public ushort LeftVersion = 0x200, RightVersion = 0x200, NewVersion = 0x210;
    public bool OneByOne, RightInstallFails;
    public byte SelectStatus;
    public int Connections;
    public readonly List<byte> Selected = new();
    public readonly List<string> Violations = new();
    public IEnumerable<string> AllViolations => [.. Violations, .. Left.Violations.Select(v => "left: " + v), .. Right.Violations.Select(v => "right: " + v)];

    public Task<Stream> Connect()
    {
        var a = new Pipe(); var b = new Pipe();
        Connections++;
        Left.NewConnection(); Right.NewConnection();
        _ = RunAsync(new FakeGaiaDevice.Duplex(b.Reader.AsStream(), a.Writer.AsStream()), a.Writer);
        return Task.FromResult<Stream>(new FakeGaiaDevice.Duplex(a.Reader.AsStream(), b.Writer.AsStream()));
    }

    private async Task RunAsync(Stream s, PipeWriter toHost)
    {
        var current = Left;
        var head = new byte[8];
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        try
        {
            while (true)
            {
                await s.ReadExactlyAsync(head, cts.Token);
                var payload = new byte[head[3]];
                await s.ReadExactlyAsync(payload, cts.Token);
                var p = new GaiaPacket(BinaryPrimitives.ReadUInt16BigEndian(head.AsSpan(4)), BinaryPrimitives.ReadUInt16BigEndian(head.AsSpan(6)), payload);
                List<GaiaPacket> replies;
                if (p is { Vendor: 0x012D, Command: 0x0200, Payload: [3] }) replies = [Version(p, RightVersion)];
                else if (p is { Vendor: 0x012D, Command: 0x0200, Payload: [var side and <= 2] })
                {
                    lock (Selected) Selected.Add(side);
                    if (side < 2) current = side == 0 ? Right : Left;
                    replies = [new GaiaPacket(p.Vendor, p.Command, [(byte)(0x80 | side), SelectStatus])];
                }
                else if (p is { Vendor: GaiaPacket.VendorCsr, Command: 0x0304 }) replies = [Version(p, LeftVersion)];
                else
                {
                    if (!OneByOne && p.Command == GaiaId.UpgradeControl && p.Payload[0] == GaiaId.TransferCompleteRes && (current != Left || Right.ResumePoint != 2))
                        Violations.Add("confirmed before both earbuds had the file");
                    replies = current.React(p).ToList();
                }
                foreach (var reply in replies) await s.WriteAsync(reply.ToBytes(), cts.Token);
                if (!current.Dropped) continue;
                if (OneByOne) { if (current == Left) LeftVersion = NewVersion; else if (!RightInstallFails) RightVersion = NewVersion; }
                else Right.ResumePoint = 3;
                await toHost.CompleteAsync();
                return;
            }
        }
        catch (Exception) { }
    }

    private static GaiaPacket Version(GaiaPacket p, ushort version) =>
        new(p.Vendor, (ushort)(p.Command | GaiaPacket.AckBit), [0, 0, 0, 0, 0, 0, 0, (byte)(version >> 8), (byte)version]);
}

[Collection("gaia-timing")]
public class GaiaUpdateTests
{
    public GaiaUpdateTests()
    {
        GaiaUpdater.ReplyTimeout = TimeSpan.FromSeconds(2);
        GaiaUpdater.HandshakeTimeout = TimeSpan.FromSeconds(2);
        GaiaUpdater.DataRequestTimeout = TimeSpan.FromSeconds(2);
        GaiaUpdater.InstallTimeout = TimeSpan.FromSeconds(3);
        GaiaUpdater.ReconnectPause = TimeSpan.FromMilliseconds(20);
        GaiaUpdater.AfterReconnectPause = GaiaUpdater.AfterOneSidePause = TimeSpan.Zero;
    }

    private static byte[] File(int length = 5000, int seed = 21)
    {
        var file = new byte[length];
        new Random(seed).NextBytes(file);
        return file;
    }

    [Fact]
    public void Frames_and_upgrade_packets_use_the_gaia_layout()
    {
        var control = new GaiaPacket(GaiaPacket.VendorCsr, GaiaId.UpgradeControl, new VmuPacket(GaiaId.SyncReq, [1, 2, 3, 4]).ToBytes());
        Assert.Equal(new byte[] { 0xFF, 0x01, 0x00, 0x07, 0x00, 0x0A, 0x06, 0x42, 0x13, 0x00, 0x04, 1, 2, 3, 4 }, control.ToBytes());
        Assert.Equal(new VmuPacket(0x14, [3]).Data, VmuPacket.Parse([0x14, 0x00, 0x01, 0x03])!.Data);
        Assert.Null(VmuPacket.Parse([0x14, 0x00, 0x05, 0x03]));
        var ack = new GaiaPacket(GaiaPacket.VendorCsr, 0x8642, [6]);
        Assert.True(ack.IsAck);
        Assert.Equal((GaiaId.UpgradeControl, (byte)6), (ack.Id, ack.Status));
        Assert.Equal(4, GaiaUpdater.FileId(File()).Length);
    }

    [Fact]
    public async Task Sends_the_file_then_follows_the_headset_through_its_restart_to_the_commit()
    {
        var file = File();
        var device = new FakeGaiaDevice(file);
        var updater = new GaiaUpdater(_ => device.Connect());
        var progress = new List<int>();
        int noReturn = 0;
        updater.Progress += (_, pct) => progress.Add(pct);

        await updater.UpdateAsync(file, default, () => noReturn++);

        Assert.Empty(device.Violations);
        Assert.Equal(file, device.Stored.ToArray());
        Assert.True(device.Committed);
        Assert.Equal(1, device.Restarts);
        Assert.Equal(2, device.Connections);
        Assert.False(device.Aborted);
        Assert.True(noReturn >= 1);
        Assert.Equal(100, progress[^1]);
        Assert.Equal(progress.OrderBy(p => p), progress);
        var ops = device.Opcodes.Where(o => o != GaiaId.Data).ToList();
        Assert.Equal(new byte[] { 0x13, 0x01, 0x15, 0x16, 0x0C, 0x13, 0x01, 0x0E, 0x10 }, ops);
        Assert.Equal((file.Length + 239) / 240, device.Opcodes.Count(o => o == GaiaId.Data));
    }

    [Fact]
    public async Task An_interrupted_transfer_continues_from_what_the_headset_already_has()
    {
        var file = File();
        var device = new FakeGaiaDevice(file) { StoredId = GaiaUpdater.FileId(file) };
        device.Stored.Write(file, 0, 2000);
        var updater = new GaiaUpdater(_ => device.Connect());

        await updater.UpdateAsync(file, default);

        Assert.Empty(device.Violations);
        Assert.Equal(file, device.Stored.ToArray());
        Assert.Equal((file.Length - 2000 + 239) / 240, device.Opcodes.Count(o => o == GaiaId.Data));
        Assert.True(device.Committed);
    }

    [Fact]
    public async Task A_headset_that_restarted_but_was_never_confirmed_is_picked_up_at_in_progress()
    {
        var file = File();
        var device = new FakeGaiaDevice(file) { StoredId = GaiaUpdater.FileId(file), ResumePoint = 3 };
        device.Stored.Write(file);
        var updater = new GaiaUpdater(_ => device.Connect());

        await updater.UpdateAsync(file, default);

        Assert.Empty(device.Violations);
        Assert.True(device.Committed);
        Assert.Equal(0, device.Opcodes.Count(o => o == GaiaId.Data));
        Assert.Equal(0, device.Restarts);
    }

    [Fact]
    public async Task A_half_done_upgrade_of_another_file_is_aborted_once_and_then_replaced()
    {
        var file = File();
        var device = new FakeGaiaDevice(file) { SyncErrorsLeft = 1 };
        var updater = new GaiaUpdater(_ => device.Connect());

        await updater.UpdateAsync(file, default);

        Assert.Empty(device.Violations);
        Assert.Equal(new byte[] { 0x13, 0x07, 0x13 }, device.Opcodes.Take(3));
        Assert.True(device.Committed);
    }

    [Fact]
    public async Task A_second_refusal_or_an_unknown_error_stops_the_upgrade()
    {
        var file = File();
        var twice = new FakeGaiaDevice(file) { SyncErrorsLeft = 2 };
        await Assert.ThrowsAsync<InvalidOperationException>(() => new GaiaUpdater(_ => twice.Connect()).UpdateAsync(file, default));
        Assert.False(twice.Committed);

        var other = new FakeGaiaDevice(file) { SyncErrorsLeft = 1, SyncErrorCode = 0x30 };
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => new GaiaUpdater(_ => other.Connect()).UpdateAsync(file, default));
        Assert.Contains("0x30", ex.Message);
        Assert.Empty(other.Opcodes.Where(o => o == GaiaId.Data));
    }

    [Fact]
    public async Task A_headset_still_validating_is_asked_again()
    {
        var file = File();
        var device = new FakeGaiaDevice(file) { ValidationDelaysLeft = 2 };
        await new GaiaUpdater(_ => device.Connect()).UpdateAsync(file, default);
        Assert.Equal(3, device.Opcodes.Count(o => o == GaiaId.IsValidationDoneReq));
        Assert.True(device.Committed);
    }

    [Fact]
    public async Task A_file_the_headset_rejects_is_aborted_and_never_confirmed()
    {
        var file = File();
        var device = new FakeGaiaDevice(File(seed: 22));
        int noReturn = 0;
        var updater = new GaiaUpdater(_ => device.Connect());

        await Assert.ThrowsAsync<InvalidDataException>(() => updater.UpdateAsync(file, default, () => noReturn++));

        Assert.Equal(0, noReturn);
        Assert.True(device.Aborted);
        Assert.DoesNotContain(GaiaId.TransferCompleteRes, device.Opcodes);
        Assert.Equal(0, device.Restarts);
        Assert.False(device.Committed);
    }

    [Fact]
    public async Task A_headset_that_is_not_ready_is_left_alone()
    {
        var file = File();
        var device = new FakeGaiaDevice(file) { StartStatus = 0x09 };
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => new GaiaUpdater(_ => device.Connect()).UpdateAsync(file, default));
        Assert.Contains("not ready", ex.Message);
        Assert.DoesNotContain(GaiaId.StartDataReq, device.Opcodes);
    }

    [Fact]
    public async Task A_pair_gets_the_file_right_first_then_left_and_is_confirmed_once()
    {
        var file = File();
        var device = new FakeGaiaPair(file);
        var updater = new GaiaUpdater(_ => device.Connect(), pair: true);
        var progress = new List<int>();
        int noReturn = 0;
        updater.Progress += (_, pct) => progress.Add(pct);

        await updater.UpdateAsync(file, default, () => noReturn++);

        Assert.Empty(device.AllViolations);
        Assert.Equal(new byte[] { 0, 1 }, device.Selected);
        Assert.Equal(file, device.Right.Stored.ToArray());
        Assert.Equal(file, device.Left.Stored.ToArray());
        Assert.DoesNotContain(GaiaId.TransferCompleteRes, device.Right.Opcodes);
        Assert.True(device.Left.Committed);
        Assert.Equal(2, device.Connections);
        Assert.True(noReturn >= 1);
        Assert.Equal(progress.OrderBy(p => p), progress);
        Assert.Equal(100, progress[^1]);
    }

    [Fact]
    public async Task An_interrupted_pair_update_continues_with_what_is_missing()
    {
        var file = File();
        var device = new FakeGaiaPair(file);
        device.Right.StoredId = device.Left.StoredId = GaiaUpdater.FileId(file);
        device.Right.Stored.Write(file);
        device.Right.ResumePoint = 2;
        device.Left.Stored.Write(file, 0, 2000);

        await new GaiaUpdater(_ => device.Connect(), pair: true).UpdateAsync(file, default);

        Assert.Empty(device.AllViolations);
        Assert.DoesNotContain(GaiaId.Data, device.Right.Opcodes);
        Assert.Equal(file, device.Left.Stored.ToArray());
        Assert.True(device.Left.Committed);
    }

    [Fact]
    public async Task A_pair_with_an_unreachable_earbud_or_a_bad_file_installs_nothing()
    {
        var file = File();
        var alone = new FakeGaiaPair(file) { SelectStatus = 1 };
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => new GaiaUpdater(_ => alone.Connect(), pair: true).UpdateAsync(file, default));
        Assert.Contains("right earbud", ex.Message);
        Assert.DoesNotContain(GaiaId.StartDataReq, alone.Right.Opcodes);

        var rejecting = new FakeGaiaPair(File(seed: 22));
        int noReturn = 0;
        await Assert.ThrowsAsync<InvalidDataException>(() => new GaiaUpdater(_ => rejecting.Connect(), pair: true).UpdateAsync(file, default, () => noReturn++));
        Assert.Equal(0, noReturn);
        Assert.True(rejecting.Right.Aborted);
        Assert.Equal(0, rejecting.Left.Restarts + rejecting.Right.Restarts);
    }

    [Fact]
    public async Task Wf1000x_on_2_0_0_is_updated_left_then_right_with_a_restart_each()
    {
        Assert.True(GaiaUpdater.NeedsLeftFirst("WF-1000X", "2.0.0"));
        Assert.False(GaiaUpdater.NeedsLeftFirst("WF-1000X", "2.0.1"));
        Assert.False(GaiaUpdater.NeedsLeftFirst("WF-SP700N", "2.0.0"));
        var file = File();
        var device = new FakeGaiaPair(file) { OneByOne = true };

        await new GaiaUpdater(_ => device.Connect(), pair: true) { LeftFirstVersion = "2.1.0" }.UpdateAsync(file, default);

        Assert.Empty(device.AllViolations);
        Assert.Equal(new byte[] { 1, 2, 0 }, device.Selected);
        Assert.Equal((1, 1), (device.Left.Restarts, device.Right.Restarts));
        Assert.Equal((0x210, 0x210), (device.LeftVersion, device.RightVersion));
    }

    [Fact]
    public async Task Wf1000x_with_only_the_left_earbud_done_continues_with_the_right_one()
    {
        var file = File();
        var device = new FakeGaiaPair(file) { OneByOne = true, LeftVersion = 0x210 };
        await new GaiaUpdater(_ => device.Connect(), pair: true) { LeftFirstVersion = "2.1.0" }.UpdateAsync(file, default);
        Assert.Empty(device.AllViolations);
        Assert.Equal(new byte[] { 1, 0 }, device.Selected);
        Assert.Empty(device.Left.Opcodes);
        Assert.Equal(0x210, device.RightVersion);

        var stuck = new FakeGaiaPair(file) { OneByOne = true, LeftVersion = 0x210, RightInstallFails = true };
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new GaiaUpdater(_ => stuck.Connect(), pair: true) { LeftFirstVersion = "2.1.0" }.UpdateAsync(file, default));
        Assert.Contains("200 (right)", ex.Message);
    }

    [Fact]
    public async Task Cancelling_during_the_transfer_aborts_on_the_headset()
    {
        var file = File(60_000);
        var device = new FakeGaiaDevice(file);
        var updater = new GaiaUpdater(_ => device.Connect());
        using var cts = new CancellationTokenSource();
        updater.Progress += (_, pct) => { if (pct >= 20) cts.Cancel(); };

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => updater.UpdateAsync(file, cts.Token));

        Assert.True(device.Aborted);
        Assert.Equal(0, device.Restarts);
        Assert.False(device.Committed);
    }

    [Fact]
    public async Task A_headset_that_does_not_come_back_after_restarting_is_reported()
    {
        var file = File();
        var device = new FakeGaiaDevice(file) { NeverComeBack = true };
        GaiaUpdater.InstallTimeout = TimeSpan.FromMilliseconds(400);
        var ex = await Assert.ThrowsAsync<TimeoutException>(() => new GaiaUpdater(_ => device.Connect()).UpdateAsync(file, default));
        Assert.Contains("did not come back", ex.Message);
        Assert.False(device.Aborted);
    }
}
