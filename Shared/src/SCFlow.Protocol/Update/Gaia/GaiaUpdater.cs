using System.Buffers.Binary;
using System.Security.Cryptography;

namespace SCFlow.Protocol.Update.Gaia;

public sealed record GaiaPacket(ushort Vendor, ushort Command, byte[] Payload)
{
    public const ushort VendorCsr = 0x000A, VendorSony = 0x012D;
    public const ushort AckBit = 0x8000;
    public bool IsAck => (Command & AckBit) != 0;
    public ushort Id => (ushort)(Command & 0x7FFF);
    public byte Status => IsAck && Payload.Length > 0 ? Payload[0] : (byte)0xFF;

    public byte[] ToBytes()
    {
        if (Payload.Length > 254) throw new ArgumentException("A GAIA payload is at most 254 bytes.");
        var b = new byte[8 + Payload.Length];
        b[0] = 0xFF; b[1] = 0x01; b[2] = 0x00; b[3] = (byte)Payload.Length;
        BinaryPrimitives.WriteUInt16BigEndian(b.AsSpan(4), Vendor);
        BinaryPrimitives.WriteUInt16BigEndian(b.AsSpan(6), Command);
        Payload.CopyTo(b, 8);
        return b;
    }

    public override string ToString() => $"{Vendor:X4} {Command:X4} {Convert.ToHexString(Payload.AsSpan(0, Math.Min(Payload.Length, 20)))}{(Payload.Length > 20 ? "…" : "")}";
}

public static class GaiaId
{
    public const ushort RegisterNotification = 0x4001, CancelNotification = 0x4002, EventNotification = 0x4003,
        GetVersion = 0x0304, SonyPassthrough = 0x0200, UpgradeConnect = 0x0640, UpgradeDisconnect = 0x0641, UpgradeControl = 0x0642;
    public const byte EventVmuPacket = 0x12;

    public const byte StartReq = 0x01, StartCfm = 0x02, DataBytesReq = 0x03, Data = 0x04, AbortReq = 0x07, AbortCfm = 0x08,
        TransferCompleteInd = 0x0B, TransferCompleteRes = 0x0C, InProgressRes = 0x0E, CommitReq = 0x0F, CommitCfm = 0x10,
        ErrorWarnInd = 0x11, CompleteInd = 0x12, SyncReq = 0x13, SyncCfm = 0x14, StartDataReq = 0x15,
        IsValidationDoneReq = 0x16, IsValidationDoneCfm = 0x17;
}

public sealed record VmuPacket(byte Opcode, byte[] Data)
{
    public byte[] ToBytes() => [Opcode, (byte)(Data.Length >> 8), (byte)Data.Length, .. Data];

    public static VmuPacket? Parse(ReadOnlySpan<byte> b)
    {
        if (b.Length < 3) return null;
        int length = b[1] << 8 | b[2];
        return b.Length >= 3 + length ? new VmuPacket(b[0], b.Slice(3, length).ToArray()) : null;
    }
}

public sealed class GaiaLink : IAsyncDisposable
{
    private readonly Stream _stream;
    private readonly CancellationTokenSource _cts = new();
    private readonly SemaphoreSlim _write = new(1, 1);
    private readonly object _lock = new();
    private readonly List<(Func<GaiaPacket, bool> Match, TaskCompletionSource<GaiaPacket> Tcs)> _waiters = new();
    private readonly TaskCompletionSource _closed = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private Task? _reader;

    public GaiaLink(Stream stream) => _stream = stream;

    public event Action<bool, GaiaPacket>? Traced;
    public Task Closed => _closed.Task;
    public void Start() => _reader = Task.Run(ReadLoopAsync);

    private async Task ReadLoopAsync()
    {
        var head = new byte[8];
        try
        {
            while (!_cts.IsCancellationRequested)
            {
                await _stream.ReadExactlyAsync(head.AsMemory(0, 1), _cts.Token).ConfigureAwait(false);
                if (head[0] != 0xFF) continue;
                await _stream.ReadExactlyAsync(head.AsMemory(1, 7), _cts.Token).ConfigureAwait(false);
                bool checksum = (head[2] & 1) != 0;
                var payload = new byte[head[3] + (checksum ? 1 : 0)];
                await _stream.ReadExactlyAsync(payload, _cts.Token).ConfigureAwait(false);
                var packet = new GaiaPacket(BinaryPrimitives.ReadUInt16BigEndian(head.AsSpan(4)), BinaryPrimitives.ReadUInt16BigEndian(head.AsSpan(6)),
                    checksum ? payload[..^1] : payload);
                Traced?.Invoke(false, packet);
                lock (_lock)
                    foreach (var (match, tcs) in _waiters.ToArray())
                        if (match(packet)) tcs.TrySetResult(packet);
            }
        }
        catch (Exception) { }
        finally
        {
            _closed.TrySetResult();
            lock (_lock)
                foreach (var (_, tcs) in _waiters.ToArray()) tcs.TrySetException(new IOException("The headset closed the upgrade channel."));
        }
    }

    public async Task SendAsync(GaiaPacket packet, CancellationToken ct)
    {
        await _write.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            Traced?.Invoke(true, packet);
            await _stream.WriteAsync(packet.ToBytes(), ct).ConfigureAwait(false);
            await _stream.FlushAsync(ct).ConfigureAwait(false);
        }
        finally { _write.Release(); }
    }

    public Task<GaiaPacket> WaitAsync(Func<GaiaPacket, bool> match, TimeSpan timeout, CancellationToken ct)
    {
        var tcs = new TaskCompletionSource<GaiaPacket>(TaskCreationOptions.RunContinuationsAsynchronously);
        var entry = (match, tcs);
        lock (_lock) _waiters.Add(entry);
        if (_closed.Task.IsCompleted) tcs.TrySetException(new IOException("The headset closed the upgrade channel."));
        return Run();

        async Task<GaiaPacket> Run()
        {
            try { return await tcs.Task.WaitAsync(timeout, ct).ConfigureAwait(false); }
            finally { lock (_lock) _waiters.Remove(entry); }
        }
    }

    public async ValueTask DisposeAsync()
    {
        _cts.Cancel();
        try { await _stream.DisposeAsync().ConfigureAwait(false); } catch (Exception) { }
        if (_reader != null) { try { await _reader.ConfigureAwait(false); } catch (Exception) { } }
        _cts.Dispose();
    }
}

public sealed class GaiaUpdater(Func<CancellationToken, Task<Stream>> open, bool pair = false)
{
    public static readonly Guid Service = Guid.Parse("7B265B0E-2232-4D45-BEF4-BB8AE62F813D");

    internal static TimeSpan ReplyTimeout = TimeSpan.FromSeconds(10), HandshakeTimeout = TimeSpan.FromSeconds(60),
        DataRequestTimeout = TimeSpan.FromSeconds(60), InstallTimeout = TimeSpan.FromSeconds(240),
        ReconnectPause = TimeSpan.FromSeconds(3), AfterReconnectPause = TimeSpan.FromMilliseconds(300),
        AfterOneSidePause = TimeSpan.FromSeconds(5);
    private const int MaxDataBytes = 250;

    public event Action<string, int>? Progress;
    public event Action<bool, GaiaPacket>? Traced;

    private GaiaLink? _link;
    private bool _restartedAfterError, _confirmed;

    public static byte[] FileId(byte[] file) => MD5.HashData(file)[^4..];

    public async Task UpdateAsync(byte[] file, CancellationToken ct, Action? pointOfNoReturn = null)
    {
        if (file.Length == 0) throw new ArgumentException("The firmware file is empty.", nameof(file));
        _confirmed = false;
        try
        {
            await ConnectAsync(ct).ConfigureAwait(false);
            byte state;
            if (pair && LeftFirstVersion != null)
            {
                state = await LeftFirstAsync(file, LeftFirstVersion, ct, pointOfNoReturn).ConfigureAwait(false);
            }
            else
            {
                if (pair)
                {
                    await SelectAsync(SideRight, ct).ConfigureAwait(false);
                    state = await StageAsync(file, "right earbud", 0, 45, ct).ConfigureAwait(false);
                    if (state == TransferComplete)
                    {
                        await SelectAsync(SideLeft, ct).ConfigureAwait(false);
                        state = await StageAsync(file, "left earbud", 45, 45, ct).ConfigureAwait(false);
                    }
                }
                else state = await StageAsync(file, null, 0, 90, ct).ConfigureAwait(false);

                if (state == TransferComplete)
                {
                    await ConfirmAndRestartAsync(pointOfNoReturn, AfterReconnectPause).ConfigureAwait(false);
                    state = await HandshakeAsync(file, CancellationToken.None).ConfigureAwait(false);
                    if (state is not (InProgress or Commit))
                        throw new InvalidOperationException($"The headset restarted without switching to the new firmware (state {state}).");
                }
            }
            if (state != Finished) await FinishAsync(state, pointOfNoReturn).ConfigureAwait(false);
            Report("Update complete.", 100);
            try { await RequestAsync(GaiaId.UpgradeDisconnect, [], CancellationToken.None).ConfigureAwait(false); } catch (Exception) { }
        }
        catch (Exception) when (!_confirmed && _link != null)
        {
            try
            {
                var aborted = WaitVmuAsync([GaiaId.AbortCfm], TimeSpan.FromSeconds(5), CancellationToken.None);
                await _link.SendAsync(Control(new VmuPacket(GaiaId.AbortReq, [])), CancellationToken.None).ConfigureAwait(false);
                await aborted.ConfigureAwait(false);
                await RequestAsync(GaiaId.UpgradeDisconnect, [], CancellationToken.None).ConfigureAwait(false);
            }
            catch (Exception) { }
            throw;
        }
        finally
        {
            if (_link != null) { try { await _link.DisposeAsync().ConfigureAwait(false); } catch (Exception) { } }
            _link = null;
        }
    }

    private const byte DataTransfer = 0, Validation = 1, TransferComplete = 2, InProgress = 3, Commit = 4, Finished = 0xFF;

    private async Task<byte> StageAsync(byte[] file, string? side, int fromPct, int spanPct, CancellationToken ct)
    {
        _restartedAfterError = false;
        byte state = await HandshakeAsync(file, ct).ConfigureAwait(false);
        if (state > Commit) throw new InvalidDataException($"The headset reported an unknown upgrade state ({state}).");
        string to = side == null ? "" : $" to the {side}";
        if (state == DataTransfer)
        {
            Report($"Sending firmware{to}…", fromPct);
            lock (_unclaimed) _unclaimed.Clear();
            await SendControlAsync(new VmuPacket(GaiaId.StartDataReq, []), ct).ConfigureAwait(false);
            await SendFileAsync(file, to, fromPct, spanPct, ct).ConfigureAwait(false);
            state = Validation;
        }
        if (state == Validation)
        {
            Report($"The {side ?? "headset"} is checking the firmware…", fromPct + spanPct);
            await WaitValidatedAsync(ct).ConfigureAwait(false);
            state = TransferComplete;
        }
        return state;
    }

    private async Task ConfirmAndRestartAsync(Action? pointOfNoReturn, TimeSpan pause)
    {
        pointOfNoReturn?.Invoke();
        _confirmed = true;
        Report("Installing: the headset is restarting…", 92);
        await _link!.SendAsync(Control(new VmuPacket(GaiaId.TransferCompleteRes, [0])), CancellationToken.None).ConfigureAwait(false);
        await ReconnectAfterRestartAsync(pause).ConfigureAwait(false);
    }

    private async Task FinishAsync(byte state, Action? pointOfNoReturn)
    {
        pointOfNoReturn?.Invoke();
        _confirmed = true;
        Report("Finishing the installation…", 96);
        if (state == InProgress)
        {
            var afterConfirm = WaitVmuAsync([GaiaId.CompleteInd, GaiaId.CommitReq], InstallTimeout, CancellationToken.None);
            await SendControlAsync(new VmuPacket(GaiaId.InProgressRes, [0]), CancellationToken.None).ConfigureAwait(false);
            if ((await afterConfirm.ConfigureAwait(false)).Opcode == GaiaId.CompleteInd) return;
        }
        var done = WaitVmuAsync([GaiaId.CompleteInd], InstallTimeout, CancellationToken.None);
        await SendControlAsync(new VmuPacket(GaiaId.CommitCfm, [0]), CancellationToken.None).ConfigureAwait(false);
        await done.ConfigureAwait(false);
    }

    private const byte SideRight = 0, SideLeft = 1, SideEnd = 2, RightVersion = 3;

    public string? LeftFirstVersion { get; init; }

    public static bool NeedsLeftFirst(string? model, string? firmware) => model == "WF-1000X" && firmware == "2.0.0";

    private async Task SelectAsync(byte side, CancellationToken ct)
    {
        var answer = _link!.WaitAsync(p => p.Vendor == GaiaPacket.VendorSony && p.Id == GaiaId.SonyPassthrough &&
            p.Payload.Length >= 2 && p.Payload[0] == (0x80 | side), HandshakeTimeout, ct);
        await _link.SendAsync(new GaiaPacket(GaiaPacket.VendorSony, GaiaId.SonyPassthrough, [side]), ct).ConfigureAwait(false);
        byte status = (await answer.ConfigureAwait(false)).Payload[1];
        if (status != 0)
            throw new InvalidOperationException($"The headset could not switch to the {(side == SideRight ? "right" : "left")} earbud (status 0x{status:X2}). Check that both earbuds are on and connected.");
    }

    private async Task<string> VersionAsync(bool right, CancellationToken ct)
    {
        var (vendor, command, payload) = right
            ? (GaiaPacket.VendorSony, GaiaId.SonyPassthrough, new[] { RightVersion })
            : (GaiaPacket.VendorCsr, GaiaId.GetVersion, Array.Empty<byte>());
        var answer = _link!.WaitAsync(p => p.Vendor == vendor && p.Id == command && p.Payload.Length >= 9, HandshakeTimeout, ct);
        await _link.SendAsync(new GaiaPacket(vendor, command, payload), ct).ConfigureAwait(false);
        return BinaryPrimitives.ReadUInt16BigEndian((await answer.ConfigureAwait(false)).Payload.AsSpan(7)).ToString("x");
    }

    private async Task<byte> LeftFirstAsync(byte[] file, string version, CancellationToken ct, Action? pointOfNoReturn)
    {
        string wanted = version.Replace(".", "").ToLowerInvariant();
        await SelectAsync(SideLeft, ct).ConfigureAwait(false);
        if (wanted.Length == 0 || await VersionAsync(right: false, ct).ConfigureAwait(false) != wanted)
        {
            byte left = await StageAsync(file, "left earbud", 0, 45, ct).ConfigureAwait(false);
            if (left != TransferComplete) return left;
            await ConfirmAndRestartAsync(pointOfNoReturn, AfterOneSidePause).ConfigureAwait(false);
            ct = CancellationToken.None;
            await SelectAsync(SideEnd, ct).ConfigureAwait(false);
        }
        await SelectAsync(SideRight, ct).ConfigureAwait(false);
        byte right = await StageAsync(file, "right earbud", 45, 45, ct).ConfigureAwait(false);
        if (right != TransferComplete) return right;
        await ConfirmAndRestartAsync(pointOfNoReturn, AfterOneSidePause).ConfigureAwait(false);
        if (wanted.Length == 0) return Finished;

        Report("Checking both earbuds…", 97);
        string leftNow = await VersionAsync(right: false, ct).ConfigureAwait(false), rightNow = await VersionAsync(right: true, ct).ConfigureAwait(false);
        if (rightNow == "ffff") throw new InvalidOperationException("The right earbud is not connected, so its version could not be checked.");
        if (leftNow != wanted || rightNow != wanted)
            throw new InvalidOperationException($"The earbuds report versions {leftNow} (left) and {rightNow} (right) instead of {wanted}. Run the update again.");
        return Finished;
    }

    private async Task ConnectAsync(CancellationToken ct)
    {
        var link = new GaiaLink(await open(ct).ConfigureAwait(false));
        link.Traced += (sent, p) => Traced?.Invoke(sent, p);
        EnsureCollector(link);
        link.Start();
        _link = link;
    }

    private async Task<byte> HandshakeAsync(byte[] file, CancellationToken ct)
    {
        await RequestAsync(GaiaId.UpgradeConnect, [], ct, allowIncorrectState: true).ConfigureAwait(false);
        while (true)
        {
            await RequestAsync(GaiaId.RegisterNotification, [GaiaId.EventVmuPacket], ct).ConfigureAwait(false);
            var syncReply = WaitVmuAsync([GaiaId.SyncCfm, GaiaId.ErrorWarnInd], HandshakeTimeout, ct);
            await SendControlAsync(new VmuPacket(GaiaId.SyncReq, FileId(file)), ct).ConfigureAwait(false);
            var sync = await syncReply.ConfigureAwait(false);
            if (sync.Opcode == GaiaId.ErrorWarnInd)
            {
                int code = sync.Data.Length >= 2 ? sync.Data[0] << 8 | sync.Data[1] : -1;
                if (code is not (0x81 or 0x23) || _restartedAfterError)
                    throw new InvalidOperationException($"The headset refused the upgrade (error 0x{code:X2}).");
                _restartedAfterError = true;
                var aborted = WaitVmuAsync([GaiaId.AbortCfm], HandshakeTimeout, ct);
                await SendControlAsync(new VmuPacket(GaiaId.AbortReq, []), ct).ConfigureAwait(false);
                await aborted.ConfigureAwait(false);
                continue;
            }
            if (sync.Data.Length < 1) throw new InvalidDataException("The headset's SYNC answer is too short.");

            var startReply = WaitVmuAsync([GaiaId.StartCfm, GaiaId.ErrorWarnInd], HandshakeTimeout, ct);
            await SendControlAsync(new VmuPacket(GaiaId.StartReq, []), ct).ConfigureAwait(false);
            var start = await startReply.ConfigureAwait(false);
            if (start.Opcode == GaiaId.ErrorWarnInd) throw new InvalidOperationException(ErrorText(start));
            if (start.Data.Length > 0 && start.Data[0] != 0)
                throw new InvalidOperationException($"The headset is not ready to be upgraded (status 0x{start.Data[0]:X2}). Charge it and try again.");
            return sync.Data[0];
        }
    }

    private async Task SendFileAsync(byte[] file, string to, int fromPct, int spanPct, CancellationToken ct)
    {
        int position = 0, lastPct = -1;
        while (position < file.Length)
        {
            var request = await WaitVmuAsync([GaiaId.DataBytesReq, GaiaId.ErrorWarnInd], DataRequestTimeout, ct, consume: true).ConfigureAwait(false);
            if (request.Opcode == GaiaId.ErrorWarnInd) throw new InvalidOperationException(ErrorText(request));
            if (request.Data.Length < 8) throw new InvalidDataException("The headset's data request is too short.");
            int wanted = BinaryPrimitives.ReadInt32BigEndian(request.Data), skip = BinaryPrimitives.ReadInt32BigEndian(request.Data.AsSpan(4));
            if (skip > 0) position = (int)Math.Min((long)position + skip, file.Length);
            if (wanted is < 0 or > MaxDataBytes) wanted = MaxDataBytes;
            int count = Math.Min(wanted, file.Length - position);
            bool last = position + count >= file.Length;
            var data = new byte[count + 1];
            data[0] = last ? (byte)1 : (byte)0;
            file.AsSpan(position, count).CopyTo(data.AsSpan(1));
            position += count;
            await SendControlAsync(new VmuPacket(GaiaId.Data, data), ct).ConfigureAwait(false);
            int pct = fromPct + (int)((long)spanPct * position / file.Length);
            if (pct != lastPct) { Report($"Sending firmware{to}: {100L * position / file.Length}%", pct); lastPct = pct; }
        }
    }

    private async Task WaitValidatedAsync(CancellationToken ct)
    {
        var deadline = DateTime.UtcNow + InstallTimeout;
        while (true)
        {
            var reply = WaitVmuAsync([GaiaId.TransferCompleteInd, GaiaId.IsValidationDoneCfm, GaiaId.ErrorWarnInd], HandshakeTimeout, ct);
            await SendControlAsync(new VmuPacket(GaiaId.IsValidationDoneReq, []), ct).ConfigureAwait(false);
            var answer = await reply.ConfigureAwait(false);
            if (answer.Opcode == GaiaId.TransferCompleteInd) return;
            if (answer.Opcode == GaiaId.ErrorWarnInd)
                throw new InvalidDataException("The headset rejected the firmware file after checking it. Nothing was installed. " + ErrorText(answer));
            if (DateTime.UtcNow > deadline) throw new TimeoutException("The headset did not finish checking the firmware.");
            int delayMs = answer.Data.Length >= 2 ? answer.Data[0] << 8 | answer.Data[1] : 1000;
            await Task.Delay(Math.Clamp(delayMs, 100, 10_000), ct).ConfigureAwait(false);
        }
    }

    private async Task ReconnectAfterRestartAsync(TimeSpan pause)
    {
        var old = _link!;
        await Task.WhenAny(old.Closed, Task.Delay(TimeSpan.FromSeconds(20))).ConfigureAwait(false);
        await old.DisposeAsync().ConfigureAwait(false);
        _link = null;
        var deadline = DateTime.UtcNow + InstallTimeout;
        Exception? lastError = null;
        while (DateTime.UtcNow < deadline)
        {
            await Task.Delay(ReconnectPause).ConfigureAwait(false);
            try
            {
                using var attempt = new CancellationTokenSource(TimeSpan.FromSeconds(20));
                await ConnectAsync(attempt.Token).ConfigureAwait(false);
                await Task.Delay(pause).ConfigureAwait(false);
                return;
            }
            catch (Exception ex) { lastError = ex; }
        }
        throw new TimeoutException("The headset did not come back after restarting. Switch it on, reconnect it, and run the update again: " +
            "it continues from where it stopped.", lastError);
    }

    private static GaiaPacket Control(VmuPacket vmu) => new(GaiaPacket.VendorCsr, GaiaId.UpgradeControl, vmu.ToBytes());

    private async Task SendControlAsync(VmuPacket vmu, CancellationToken ct)
    {
        var ack = _link!.WaitAsync(p => p.Vendor == GaiaPacket.VendorCsr && p.IsAck && p.Id == GaiaId.UpgradeControl, ReplyTimeout, ct);
        await _link.SendAsync(Control(vmu), ct).ConfigureAwait(false);
        var reply = await ack.ConfigureAwait(false);
        if (reply.Status != 0) throw new InvalidOperationException($"The headset refused upgrade packet 0x{vmu.Opcode:X2} (status {reply.Status}).");
    }

    private async Task RequestAsync(ushort command, byte[] payload, CancellationToken ct, bool allowIncorrectState = false)
    {
        var ack = _link!.WaitAsync(p => p.Vendor == GaiaPacket.VendorCsr && p.IsAck && p.Id == command, ReplyTimeout, ct);
        await _link.SendAsync(new GaiaPacket(GaiaPacket.VendorCsr, command, payload), ct).ConfigureAwait(false);
        var reply = await ack.ConfigureAwait(false);
        if (reply.Status != 0 && !(allowIncorrectState && reply.Status == 6))
            throw new InvalidOperationException($"The headset refused upgrade command 0x{command:X4} (status {reply.Status}).");
    }

    private readonly Queue<VmuPacket> _unclaimed = new();

    private async Task<VmuPacket> WaitVmuAsync(byte[] opcodes, TimeSpan timeout, CancellationToken ct, bool consume = false)
    {
        var link = _link ?? throw new IOException("The upgrade channel is closed.");
        if (consume)
        {
            var deadline = DateTime.UtcNow + timeout;
            while (true)
            {
                lock (_unclaimed)
                    if (_unclaimed.Count > 0) return _unclaimed.Dequeue();
                if (link.Closed.IsCompleted) throw new IOException("The headset closed the upgrade channel.");
                if (DateTime.UtcNow > deadline) throw new TimeoutException("The headset stopped asking for firmware data.");
                await Task.Delay(5, ct).ConfigureAwait(false);
            }
        }
        var packet = await link.WaitAsync(p => AsVmu(p) is { } v && opcodes.Contains(v.Opcode), timeout, ct).ConfigureAwait(false);
        return AsVmu(packet)!;
    }

    private GaiaLink? _collecting;

    private void EnsureCollector(GaiaLink link)
    {
        if (ReferenceEquals(_collecting, link)) return;
        _collecting = link;
        lock (_unclaimed) _unclaimed.Clear();
        link.Traced += (sent, p) =>
        {
            if (!sent && AsVmu(p) is { Opcode: GaiaId.DataBytesReq or GaiaId.ErrorWarnInd } v)
                lock (_unclaimed) _unclaimed.Enqueue(v);
        };
    }

    private static VmuPacket? AsVmu(GaiaPacket p) =>
        p.Vendor == GaiaPacket.VendorCsr && p.Command == GaiaId.EventNotification && p.Payload.Length >= 4 && p.Payload[0] == GaiaId.EventVmuPacket
            ? VmuPacket.Parse(p.Payload.AsSpan(1)) : null;

    private static string ErrorText(VmuPacket error) =>
        $"The headset reported upgrade error 0x{(error.Data.Length >= 2 ? error.Data[0] << 8 | error.Data[1] : 0):X2}.";

    private void Report(string text, int percent) => Progress?.Invoke(text, Math.Clamp(percent, 0, 100));
}
