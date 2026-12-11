using System.Buffers.Binary;

namespace SCFlow.Protocol.Update.Airoha;

public sealed record RacePacket(byte Head, byte Type, ushort Id, byte[] Payload)
{
    public const byte HeadPlain = 0x05, HeadFota = 0x15;
    public const byte Command = 0x5A, Response = 0x5B, Indication = 0x5D;

    public byte Status => Payload.Length > 0 ? Payload[0] : (byte)0xFF;

    public byte[] ToBytes()
    {
        var b = new byte[6 + Payload.Length];
        b[0] = Head; b[1] = Type;
        BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(2), (ushort)(2 + Payload.Length));
        BinaryPrimitives.WriteUInt16LittleEndian(b.AsSpan(4), Id);
        Payload.CopyTo(b, 6);
        return b;
    }

    public static RacePacket Cmd(ushort id, params byte[] payload) => new(HeadFota, Command, id, payload);

    public override string ToString() => $"{Type:X2} {Id:X4} {Convert.ToHexString(Payload.AsSpan(0, Math.Min(Payload.Length, 24)))}{(Payload.Length > 24 ? "…" : "")}";
}

public static class RaceId
{
    public const ushort GetDeviceRole = 0x0CC4;
    public const ushort GetBattery = 0x0CD6, FotaGetVersion = 0x1C07;
    public const ushort WriteNvKey = 0x0A01, ReclaimNvKey = 0x0A03, GetAvailableDestinations = 0x0D00, Relay = 0x0D01,
        SuspendDsp = 0x0E01, ResumeDsp = 0x0E02, LockUnlock = 0x0430, FotaGetFwInfo = 0x1C09;
    public const ushort CheckAgentChannel = 0x0CD4, RoleSwitch = 0x0CD7, TwsErase = 0x0432, TwsStartTransaction = 0x1C10,
        TwsCommit = 0x1C11, TwsQueryState = 0x1C12, TwsWriteState = 0x1C13, TwsQueryPartition = 0x1C14, TwsPing = 0x1C1B;
    public const ushort ReadNvKey = 0x0A00, Program = 0x0402, ReadPage = 0x0403, Erase = 0x0404, GetSha256 = 0x0431, GetEraseStatus = 0x0433,
        FotaInquiry = 0x1C00, FotaCheckIntegrity = 0x1C01, FotaCommit = 0x1C02, FotaCancel = 0x1C03, FotaQueryState = 0x1C04,
        FotaWriteState = 0x1C06, FotaStart = 0x1C08, FotaStartTransaction = 0x1C0A, FotaActive = 0x1C19, FotaTransmitInterval = 0x1C1C;
}

public sealed class RaceCancelledException(byte reason) : IOException(reason switch
{
    0 => "The headset cancelled the update.",
    1 => "The headset reported that the update failed.",
    2 => "The headset timed out waiting for update data.",
    3 => "The update stopped because one earbud lost its connection to the other.",
    4 => "The headset does not allow a firmware update right now.",
    _ => $"The headset cancelled the update (reason {reason}).",
})
{
    public byte Reason { get; } = reason;
}

public sealed class RaceLink : IAsyncDisposable
{
    private readonly Stream _stream;
    private readonly CancellationTokenSource _cts = new();
    private readonly SemaphoreSlim _write = new(1, 1);
    private readonly object _lock = new();
    private readonly List<(Func<RacePacket, bool> Match, TaskCompletionSource<RacePacket> Tcs)> _waiters = new();
    private readonly TaskCompletionSource _closed = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private Task? _reader;
    private volatile RaceCancelledException? _cancelled;

    public RaceLink(Stream stream) => _stream = stream;

    public event Action<bool, RacePacket>? Traced;

    public Task Closed => _closed.Task;

    public void Start() => _reader = Task.Run(ReadLoopAsync);

    private async Task ReadLoopAsync()
    {
        var header = new byte[4];
        try
        {
            while (!_cts.IsCancellationRequested)
            {
                await _stream.ReadExactlyAsync(header.AsMemory(0, 1), _cts.Token).ConfigureAwait(false);
                if (header[0] is not (RacePacket.HeadPlain or RacePacket.HeadFota)) continue;
                await _stream.ReadExactlyAsync(header.AsMemory(1, 1), _cts.Token).ConfigureAwait(false);
                if (header[1] is not (RacePacket.Command or RacePacket.Response or RacePacket.Indication)) continue;
                await _stream.ReadExactlyAsync(header.AsMemory(2, 2), _cts.Token).ConfigureAwait(false);
                int length = BinaryPrimitives.ReadUInt16LittleEndian(header.AsSpan(2));
                if (length < 2) continue;
                var body = new byte[length];
                await _stream.ReadExactlyAsync(body, _cts.Token).ConfigureAwait(false);
                var packet = new RacePacket(header[0], header[1], BinaryPrimitives.ReadUInt16LittleEndian(body), body[2..]);
                Traced?.Invoke(false, packet);
                await DispatchAsync(packet).ConfigureAwait(false);
            }
        }
        catch (Exception) { }
        finally
        {
            _closed.TrySetResult();
            FailWaiters(_cancelled ?? new IOException("The headset closed the update channel."));
        }
    }

    private async Task DispatchAsync(RacePacket p)
    {
        if (p.Type == RacePacket.Command && p.Id == RaceId.FotaCancel && p.Payload.Length >= 3)
        {
            _cancelled = new RaceCancelledException(p.Payload[2]);
            try
            {
                await SendAsync(new RacePacket(RacePacket.HeadFota, RacePacket.Response, RaceId.FotaCancel, [0]), CancellationToken.None).ConfigureAwait(false);
                await SendAsync(new RacePacket(RacePacket.HeadFota, RacePacket.Indication, RaceId.FotaCancel, p.Payload[..3]), CancellationToken.None).ConfigureAwait(false);
            }
            catch (Exception) { }
            FailWaiters(_cancelled);
            return;
        }
        lock (_lock)
            foreach (var (match, tcs) in _waiters.ToArray())
                if (match(p)) tcs.TrySetResult(p);
    }

    private void FailWaiters(Exception ex)
    {
        lock (_lock)
            foreach (var (_, tcs) in _waiters.ToArray()) tcs.TrySetException(ex);
    }

    public Task SendAsync(RacePacket packet, CancellationToken ct) => SendAsync([packet], ct);

    public async Task SendAsync(IReadOnlyList<RacePacket> packets, CancellationToken ct)
    {
        if (_cancelled is { } cancelled) throw cancelled;
        var bytes = packets.Count == 1 ? packets[0].ToBytes() : packets.SelectMany(p => p.ToBytes()).ToArray();
        await _write.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            foreach (var p in packets) Traced?.Invoke(true, p);
            await _stream.WriteAsync(bytes, ct).ConfigureAwait(false);
            await _stream.FlushAsync(ct).ConfigureAwait(false);
        }
        finally { _write.Release(); }
    }

    public Task<RacePacket> WaitAsync(Func<RacePacket, bool> match, TimeSpan timeout, CancellationToken ct)
    {
        var tcs = new TaskCompletionSource<RacePacket>(TaskCreationOptions.RunContinuationsAsynchronously);
        var entry = (match, tcs);
        lock (_lock) _waiters.Add(entry);
        if (_cancelled is { } cancelled) tcs.TrySetException(cancelled);
        else if (_closed.Task.IsCompleted) tcs.TrySetException(new IOException("The headset closed the update channel."));
        return Run();

        async Task<RacePacket> Run()
        {
            try { return await tcs.Task.WaitAsync(timeout, ct).ConfigureAwait(false); }
            finally { lock (_lock) _waiters.Remove(entry); }
        }
    }

    public async Task<RacePacket> RequestAsync(RacePacket command, byte replyType, TimeSpan timeout, CancellationToken ct,
        Func<RacePacket, bool>? match = null, int tries = 3)
    {
        for (int attempt = 1; ; attempt++)
        {
            var wait = WaitAsync(p => p.Id == command.Id && p.Type == replyType && (match?.Invoke(p) ?? true), timeout, ct);
            try
            {
                await SendAsync(command, ct).ConfigureAwait(false);
                return await wait.ConfigureAwait(false);
            }
            catch (TimeoutException) when (attempt < tries) { }
            catch (TimeoutException)
            {
                throw new TimeoutException($"The headset did not answer update command 0x{command.Id:X4}.");
            }
            catch
            {
                _ = wait.ContinueWith(t => _ = t.Exception, TaskContinuationOptions.OnlyOnFaulted);
                throw;
            }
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

public static class RaceCrc8
{
    private static readonly byte[] Table =
    [
        0, 49, 98, 83, 196, 245, 166, 151, 185, 136, 219, 234, 125, 76, 31, 46, 67, 114, 33, 16, 135, 182, 229, 212, 250, 203, 152, 169, 62, 15, 92, 109,
        134, 183, 228, 213, 66, 115, 32, 17, 63, 14, 93, 108, 251, 202, 153, 168, 197, 244, 167, 150, 1, 48, 99, 82, 124, 77, 30, 47, 184, 137, 218, 235,
        61, 12, 95, 110, 249, 200, 155, 170, 132, 181, 230, 215, 64, 113, 34, 19, 126, 79, 28, 45, 186, 139, 216, 233, 199, 246, 165, 148, 3, 50, 97, 80,
        187, 138, 217, 232, 127, 78, 29, 44, 2, 51, 96, 81, 198, 247, 164, 149, 248, 201, 154, 171, 60, 13, 94, 111, 65, 112, 35, 18, 133, 180, 231, 214,
        122, 75, 24, 41, 190, 143, 220, 237, 195, 242, 161, 144, 7, 54, 101, 84, 57, 8, 91, 106, 253, 204, 159, 174, 128, 177, 226, 211, 68, 117, 38, 23,
        252, 205, 158, 175, 56, 9, 90, 107, 69, 116, 39, 22, 129, 176, 227, 210, 191, 142, 221, 236, 123, 74, 25, 40, 6, 55, 100, 85, 194, 243, 160, 145,
        71, 118, 37, 20, 131, 178, 225, 208, 254, 207, 156, 173, 58, 11, 88, 105, 4, 53, 102, 87, 192, 241, 162, 147, 189, 140, 223, 238, 121, 72, 27, 42,
        193, 240, 163, 146, 5, 52, 103, 86, 120, 73, 26, 43, 188, 141, 222, 239, 130, 179, 224, 209, 70, 119, 36, 21, 59, 10, 89, 104, 255, 206, 157, 172,
    ];
    private static readonly byte[] Reverse4 = [0, 8, 4, 12, 2, 10, 6, 14, 1, 9, 5, 13, 3, 11, 7, 15];

    public static byte Compute(ReadOnlySpan<byte> data)
    {
        byte crc = 0;
        foreach (byte b in data) crc = Table[crc ^ b];
        return (byte)(Reverse4[crc >> 4] | Reverse4[crc & 15] << 4);
    }
}
