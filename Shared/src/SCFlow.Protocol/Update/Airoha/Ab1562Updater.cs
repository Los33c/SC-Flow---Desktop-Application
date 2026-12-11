using System.Buffers.Binary;
using System.Security.Cryptography;

namespace SCFlow.Protocol.Update.Airoha;

public sealed class Ab1562Updater(RaceLink link, bool background = false, bool pair = false)
{
    public const ushort StateIdle = 0x0101, StateDeviceCancelled = 0x0102, StateSingleDone = 0x0211, StatePairDone = 0x0311;
    private const int BlockSize = 4096, PageSize = 256;
    private const byte Self = 0xFF, FotaPartition = 0x00;

    internal static TimeSpan ReplyTimeout = TimeSpan.FromSeconds(6), CommitTimeout = TimeSpan.FromSeconds(15), ActionPause = TimeSpan.FromSeconds(1);

    public event Action<string, int>? Progress;

    private sealed class Target(bool relay, string name)
    {
        public bool Relay { get; } = relay;
        public string Name { get; } = name;
        public byte[] Destination { get; set; } = [];
        public byte Storage { get; set; }
        public uint Address { get; set; }
        public uint Length { get; set; }
        public ushort State { get; set; } = 0xFFFF;
    }

    private sealed class Block(uint address, byte[] data)
    {
        public uint Address { get; } = address;
        public byte[] Data { get; } = data;
        public bool Erased { get; set; }
        public bool NeedsProgram { get; set; } = true;
    }

    private readonly Target _agent = new(false, "headset"), _partner = new(true, "second earbud");
    private bool _sessionOpen, _suspended;
    private int _reported;

    private ushort DoneState => pair ? StatePairDone : StateSingleDone;
    private IEnumerable<Target> Targets => pair ? [_agent, _partner] : [_agent];

    public async Task TransferAsync(byte[] image, int minimumBattery, CancellationToken ct)
    {
        if (image.Length == 0) throw new ArgumentException("The firmware image is empty.", nameof(image));
        _reported = 0;
        try
        {
            Report("Starting the update session…", 0);
            await QueryAsync(ct).ConfigureAwait(false);
            foreach (var t in Targets)
                if (t.State == StateDeviceCancelled) throw new InvalidOperationException($"The {t.Name} reports that a previous update failed on the device.");

            for (int pass = 1; ; pass++)
            {
                await Task.Delay(ActionPause, ct).ConfigureAwait(false);
                await WritePassAsync(image, minimumBattery, ct).ConfigureAwait(false);
                await ReadStatesAsync(ct).ConfigureAwait(false);
                if (Targets.All(t => t.State == DoneState)) break;
                if (pass >= 2) throw new InvalidOperationException("The headset did not reach the transferred state.");
            }
            Report(pair ? "Transfer complete on both earbuds." : "Transfer complete.", 100);
        }
        catch (Exception ex) when (ex is not RaceCancelledException)
        {
            await StopAsync(ex is OperationCanceledException ? (byte)0 : ex is TimeoutException ? (byte)2 : (byte)1).ConfigureAwait(false);
            throw;
        }
    }

    public async Task CommitAsync(int minimumBattery, CancellationToken ct)
    {
        Report(pair ? "Installing: both earbuds will restart…" : "Installing: the headset will restart…", 100);
        if (pair) await CheckBatteryAsync(_partner, minimumBattery, ct).ConfigureAwait(false);
        await CheckBatteryAsync(_agent, minimumBattery, ct).ConfigureAwait(false);
        if (pair) await IntegrityAsync(_partner, ct).ConfigureAwait(false);
        await IntegrityAsync(_agent, ct).ConfigureAwait(false);
        foreach (var t in pair ? new[] { _partner, _agent } : [_agent])
        {
            try
            {
                var reply = await AskAsync(t, RaceId.FotaCommit, [1, Self], RacePacket.Response, ct, timeout: CommitTimeout, tries: 1).ConfigureAwait(false);
                if (reply.Status == 21) throw new InvalidOperationException($"The {t.Name}'s battery is too low to install the update.");
                if (!Ok(reply.Status)) throw new InvalidOperationException($"The {t.Name} refused to install the update (status 0x{reply.Status:X2}).");
            }
            catch (IOException) when (link.Closed.IsCompleted) { return; }
            catch (TimeoutException) when (ReferenceEquals(t, _agent)) { }
        }
        await Task.WhenAny(link.Closed, Task.Delay(CommitTimeout, ct)).ConfigureAwait(false);
        if (!link.Closed.IsCompleted) throw new TimeoutException("The headset did not restart to install the update.");
    }

    private async Task QueryAsync(CancellationToken ct)
    {
        if (pair) await FindPartnerAsync(ct).ConfigureAwait(false);
        foreach (var t in Targets)
        {
            await AskAsync(t, RaceId.ReclaimNvKey, [0x01, 0x00], RacePacket.Response, ct).ConfigureAwait(false);
            await AskOkAsync(t, RaceId.WriteNvKey, [0x00, 0x3A, 0x00], RacePacket.Response, ct).ConfigureAwait(false);
        }
        foreach (var t in Targets) await ReadPartitionAsync(t, ct).ConfigureAwait(false);
        foreach (var t in Targets) await AskAsync(t, RaceId.FotaGetVersion, [1, Self], RacePacket.Indication, ct).ConfigureAwait(false);
        foreach (var t in Targets) await AskAsync(t, RaceId.FotaGetFwInfo, [1, Self], RacePacket.Indication, ct).ConfigureAwait(false);
        foreach (var t in Targets) await AskAsync(t, RaceId.ReadNvKey, [0xB5, 0xF2, 0xE8, 0x03], RacePacket.Response, ct).ConfigureAwait(false);
        await ReadStatesAsync(ct).ConfigureAwait(false);
    }

    private async Task FindPartnerAsync(CancellationToken ct)
    {
        var reply = await link.RequestAsync(new RacePacket(RacePacket.HeadPlain, RacePacket.Command, RaceId.GetAvailableDestinations, []),
            RacePacket.Response, TimeSpan.FromSeconds(3), ct).ConfigureAwait(false);
        for (int i = 0; i + 1 < reply.Payload.Length; i += 2)
            if (reply.Payload[i] == 5) { _partner.Destination = [reply.Payload[i], reply.Payload[i + 1]]; return; }
        throw new InvalidOperationException("The second earbud is not connected to the first. Take both out of the case and try again.");
    }

    private async Task ReadPartitionAsync(Target t, CancellationToken ct)
    {
        var reply = await AskOkAsync(t, RaceId.FotaInquiry, [1, Self, FotaPartition], RacePacket.Indication, ct, minPayload: 13).ConfigureAwait(false);
        int count = reply.Payload[1];
        for (int i = 0, at = 2; i < count && at + 11 <= reply.Payload.Length; i++, at += 11)
        {
            if (reply.Payload[at + 1] != FotaPartition) continue;
            t.Storage = reply.Payload[at + 2];
            t.Address = BinaryPrimitives.ReadUInt32LittleEndian(reply.Payload.AsSpan(at + 3));
            t.Length = BinaryPrimitives.ReadUInt32LittleEndian(reply.Payload.AsSpan(at + 7));
            return;
        }
        throw new InvalidDataException($"The {t.Name} did not report a firmware update partition.");
    }

    private async Task ReadStatesAsync(CancellationToken ct)
    {
        foreach (var t in Targets)
        {
            var reply = await AskOkAsync(t, RaceId.FotaQueryState, [1, Self], RacePacket.Indication, ct, minPayload: 5).ConfigureAwait(false);
            int count = reply.Payload[1];
            for (int i = 0, at = 2; i < count && at + 3 <= reply.Payload.Length; i++, at += 3)
                if (reply.Payload[at] == Self) t.State = BinaryPrimitives.ReadUInt16LittleEndian(reply.Payload.AsSpan(at + 1));
        }
    }

    private async Task CheckBatteryAsync(Target t, int minimum, CancellationToken ct)
    {
        var reply = await AskOkAsync(t, RaceId.GetBattery, [0], RacePacket.Indication, ct, minPayload: 3).ConfigureAwait(false);
        int level = reply.Payload[2];
        if (minimum > 0 && level < minimum) throw new InvalidOperationException($"The {t.Name}'s battery is too low for the update ({level}%, needs {minimum}%).");
    }

    private async Task WritePassAsync(byte[] image, int minimumBattery, CancellationToken ct)
    {
        foreach (var t in pair ? new[] { _partner, _agent } : [_agent])
        {
            if (t.Relay) await FindPartnerAsync(ct).ConfigureAwait(false);
            await CheckBatteryAsync(t, minimumBattery, ct).ConfigureAwait(false);
            if (!background)
            {
                await AskOkAsync(t, RaceId.SuspendDsp, [], RacePacket.Response, ct).ConfigureAwait(false);
                _suspended = true;
            }
        }

        int index = 0, count = pair ? 2 : 1;
        foreach (var t in Targets)
        {
            int basePct = 100 * index++ / count, span = 100 / count;
            if (t.Relay) await FindPartnerAsync(ct).ConfigureAwait(false);
            await ReadPartitionAsync(t, ct).ConfigureAwait(false);
            if (t.Length > 0 && image.Length > t.Length)
                throw new InvalidDataException($"The firmware ({image.Length:N0} bytes) does not fit the {t.Name}'s update partition ({t.Length:N0} bytes).");
            await AskOkAsync(t, RaceId.FotaStart, [1, Self], RacePacket.Indication, ct).ConfigureAwait(false);
            _sessionOpen = true;
            await AskOkAsync(t, RaceId.FotaStartTransaction, [1, Self], RacePacket.Indication, ct).ConfigureAwait(false);

            var blocks = Split(image, t.Address);
            Report($"Checking what is already on the {t.Name}…", basePct + 1);
            await ReadEraseStatusAsync(t, blocks, ct).ConfigureAwait(false);
            bool skipErase = blocks.All(b => b.Erased);
            if (!skipErase)
            {
                var resume = await CompareAsync(t, blocks, ct).ConfigureAwait(false);
                skipErase = resume != Resume.None && blocks.All(b => !b.NeedsProgram || b.Erased);
            }
            await AskOkAsync(t, RaceId.LockUnlock, [1, Self, t.Storage, 0], RacePacket.Indication, ct).ConfigureAwait(false);
            if (!skipErase) await EraseAsync(t, blocks, basePct, span, ct).ConfigureAwait(false);
            await ProgramAsync(t, blocks, basePct, span, ct).ConfigureAwait(false);
        }

        foreach (var t in Targets)
        {
            Report($"The {t.Name} is verifying the image…", 99);
            await IntegrityAsync(t, ct).ConfigureAwait(false);
            await AskOkAsync(t, RaceId.FotaWriteState, [1, Self, (byte)DoneState, (byte)(DoneState >> 8)], RacePacket.Indication, ct).ConfigureAwait(false);
        }
    }

    private async Task IntegrityAsync(Target t, CancellationToken ct)
    {
        var check = await AskAsync(t, RaceId.FotaCheckIntegrity, [1, Self, t.Storage], RacePacket.Indication, ct, timeout: TimeSpan.FromSeconds(30)).ConfigureAwait(false);
        if (!Ok(check.Status)) throw new InvalidDataException($"The {t.Name} rejected the firmware image after its integrity check. Nothing was installed.");
    }

    private static List<Block> Split(byte[] image, uint address)
    {
        var blocks = new List<Block>((image.Length + BlockSize - 1) / BlockSize);
        for (int offset = 0; offset < image.Length; offset += BlockSize)
            blocks.Add(new Block(address + (uint)offset, image[offset..Math.Min(offset + BlockSize, image.Length)]));
        return blocks;
    }

    private async Task ReadEraseStatusAsync(Target t, List<Block> blocks, CancellationToken ct)
    {
        var request = new byte[11];
        request[0] = 1; request[1] = Self; request[2] = t.Storage;
        BinaryPrimitives.WriteUInt32LittleEndian(request.AsSpan(3), t.Address);
        BinaryPrimitives.WriteUInt32LittleEndian(request.AsSpan(7), (uint)(blocks.Count * BlockSize));
        var reply = await AskOkAsync(t, RaceId.GetEraseStatus, request, RacePacket.Indication, ct, minPayload: 14, timeout: TimeSpan.FromSeconds(30)).ConfigureAwait(false);
        int bitBytes = BinaryPrimitives.ReadUInt16LittleEndian(reply.Payload.AsSpan(12));
        if (reply.Payload.Length < 14 + bitBytes || bitBytes * 8 < blocks.Count) throw new InvalidDataException("The headset sent an incomplete erase-status map.");
        for (int i = 0; i < blocks.Count; i++) blocks[i].Erased = (reply.Payload[14 + i / 8] & (0x80 >> (i % 8))) != 0;
    }

    private enum Resume { None, SkipErase, Complete }

    private async Task<Resume> CompareAsync(Target t, List<Block> blocks, CancellationToken ct)
    {
        int lowest = blocks.FindIndex(b => !b.Erased);
        if (lowest < 0) return Resume.SkipErase;
        var first = blocks[lowest];
        bool firstMatches = await HashMatchesAsync(t, first.Address, [first], ct).ConfigureAwait(false);
        if (firstMatches) first.NeedsProgram = false;

        var run = new List<Block>();
        for (int i = lowest + 1; i < blocks.Count && !blocks[i].Erased; i++) run.Add(blocks[i]);
        if (lowest == blocks.Count - 1) return firstMatches ? Resume.SkipErase : Resume.None;
        if (run.Count > 0)
        {
            if (!await HashMatchesAsync(t, run[0].Address, run, ct).ConfigureAwait(false)) return Resume.None;
            foreach (var b in run) b.NeedsProgram = false;
        }
        if (!firstMatches) return Resume.None;
        return lowest == 0 ? Resume.Complete : Resume.SkipErase;
    }

    private async Task<bool> HashMatchesAsync(Target t, uint address, List<Block> group, CancellationToken ct)
    {
        uint length = (uint)group.Sum(b => b.Data.Length);
        var request = new byte[11];
        request[0] = 1; request[1] = Self; request[2] = t.Storage;
        BinaryPrimitives.WriteUInt32LittleEndian(request.AsSpan(3), address);
        BinaryPrimitives.WriteUInt32LittleEndian(request.AsSpan(7), length);
        var reply = await AskOkAsync(t, RaceId.GetSha256, request, RacePacket.Indication, ct, minPayload: 44, timeout: TimeSpan.FromSeconds(30),
            match: p => p.Payload.Length >= 12 && BinaryPrimitives.ReadUInt32LittleEndian(p.Payload.AsSpan(4)) == address &&
                        BinaryPrimitives.ReadUInt32LittleEndian(p.Payload.AsSpan(8)) == length).ConfigureAwait(false);
        return reply.Payload.AsSpan(12, 32).SequenceEqual(SHA256.HashData(group.SelectMany(b => b.Data).ToArray()));
    }

    private async Task EraseAsync(Target t, List<Block> blocks, int basePct, int span, CancellationToken ct)
    {
        var todo = blocks.Where(b => b.NeedsProgram && !b.Erased).ToList();
        for (int i = 0; i < todo.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            uint address = todo[i].Address;
            var request = new byte[11];
            request[0] = 1; request[1] = Self; request[2] = t.Storage;
            BinaryPrimitives.WriteUInt32LittleEndian(request.AsSpan(3), address);
            BinaryPrimitives.WriteUInt32LittleEndian(request.AsSpan(7), (uint)todo[i].Data.Length);
            await AskOkAsync(t, RaceId.Erase, request, RacePacket.Indication, ct, minPayload: 8,
                match: p => p.Payload.Length >= 8 && BinaryPrimitives.ReadUInt32LittleEndian(p.Payload.AsSpan(4)) == address).ConfigureAwait(false);
            todo[i].Erased = true;
            Report($"Erasing the {t.Name}: {i + 1} / {todo.Count}", basePct + span * (2 + 10 * (i + 1) / todo.Count) / 100);
        }
    }

    private async Task ProgramAsync(Target t, List<Block> blocks, int basePct, int span, CancellationToken ct)
    {
        var pages = new List<(uint Address, byte[] Payload)>();
        for (int b = blocks.Count - 1; b >= 0; b--)
        {
            var block = blocks[b];
            if (!block.NeedsProgram) continue;
            for (int offset = (block.Data.Length - 1) / PageSize * PageSize; offset >= 0; offset -= PageSize)
            {
                var payload = new byte[2 + 5 + PageSize];
                var page = payload.AsSpan(7);
                page.Fill(0xFF);
                block.Data.AsSpan(offset, Math.Min(PageSize, block.Data.Length - offset)).CopyTo(page);
                if (page.IndexOfAnyExcept((byte)0xFF) < 0) continue;
                uint address = block.Address + (uint)offset;
                payload[0] = t.Storage; payload[1] = 1; payload[2] = RaceCrc8.Compute(page);
                BinaryPrimitives.WriteUInt32LittleEndian(payload.AsSpan(3), address);
                pages.Add((address, payload));
            }
        }
        for (int i = 0; i < pages.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            uint address = pages[i].Address;
            await AskOkAsync(t, RaceId.Program, pages[i].Payload, RacePacket.Response, ct, minPayload: 7,
                match: p => p.Payload.Length >= 7 && p.Payload[2] >= 1 && BinaryPrimitives.ReadUInt32LittleEndian(p.Payload.AsSpan(3)) == address).ConfigureAwait(false);
            if (i % 8 == 0 || i == pages.Count - 1)
                Report($"Sending firmware to the {t.Name}: {(i + 1) * 100L / pages.Count}%", basePct + span * (12 + (int)(86L * (i + 1) / pages.Count)) / 100);
        }
    }

    private async Task StopAsync(byte reason)
    {
        foreach (var t in pair ? new[] { _partner, _agent } : [_agent])
        {
            if (t.Relay && t.Destination.Length == 0) continue;
            try
            {
                if (_sessionOpen) await SendAsync(t, RaceId.FotaCancel, [7, 1, Self, reason]).ConfigureAwait(false);
                if (_suspended) await SendAsync(t, RaceId.ResumeDsp, []).ConfigureAwait(false);
            }
            catch (Exception) { }
        }
    }

    private static bool Ok(byte status) => status is 0x00 or 0xD0 or 0xD1;

    private RacePacket Wrap(Target t, ushort id, byte[] payload)
    {
        var inner = new RacePacket(RacePacket.HeadPlain, RacePacket.Command, id, payload);
        return t.Relay ? new RacePacket(RacePacket.HeadPlain, RacePacket.Command, RaceId.Relay, [.. t.Destination, .. inner.ToBytes()]) : inner;
    }

    private static RacePacket? Unwrap(Target t, RacePacket p)
    {
        if (!t.Relay) return p;
        if (p.Id != RaceId.Relay || p.Type == RacePacket.Command || p.Payload.Length < 8) return null;
        var inner = p.Payload.AsSpan(2);
        int length = BinaryPrimitives.ReadUInt16LittleEndian(inner[2..]);
        if (length < 2 || inner.Length < 4 + length) return null;
        return new RacePacket(inner[0], inner[1], BinaryPrimitives.ReadUInt16LittleEndian(inner[4..]), inner.Slice(6, length - 2).ToArray());
    }

    private Task SendAsync(Target t, ushort id, byte[] payload) => link.SendAsync(Wrap(t, id, payload), CancellationToken.None);

    private async Task<RacePacket> AskAsync(Target t, ushort id, byte[] payload, byte replyType, CancellationToken ct,
        Func<RacePacket, bool>? match = null, TimeSpan? timeout = null, int tries = 3)
    {
        if (t.Relay && t.Destination.Length == 0) throw new InvalidOperationException("The second earbud has not been found yet.");
        var command = Wrap(t, id, payload);
        for (int attempt = 1; ; attempt++)
        {
            var wait = link.WaitAsync(p => Unwrap(t, p) is { } r && r.Id == id && r.Type == replyType && (match?.Invoke(r) ?? true), timeout ?? ReplyTimeout, ct);
            try
            {
                await link.SendAsync(command, ct).ConfigureAwait(false);
                return Unwrap(t, await wait.ConfigureAwait(false))!;
            }
            catch (TimeoutException) when (attempt < tries) { }
            catch (TimeoutException) { throw new TimeoutException($"The {t.Name} did not answer update command 0x{id:X4}."); }
            catch
            {
                _ = wait.ContinueWith(x => _ = x.Exception, TaskContinuationOptions.OnlyOnFaulted);
                throw;
            }
        }
    }

    private async Task<RacePacket> AskOkAsync(Target t, ushort id, byte[] payload, byte replyType, CancellationToken ct,
        int minPayload = 1, Func<RacePacket, bool>? match = null, TimeSpan? timeout = null)
    {
        var reply = await AskAsync(t, id, payload, replyType, ct, match, timeout).ConfigureAwait(false);
        if (!Ok(reply.Status)) throw new InvalidOperationException($"The {t.Name} refused update command 0x{id:X4} (status 0x{reply.Status:X2}).");
        if (reply.Payload.Length < minPayload) throw new InvalidDataException($"The {t.Name}'s answer to update command 0x{id:X4} is too short.");
        return reply;
    }

    private void Report(string text, int percent) => Progress?.Invoke(text, _reported = Math.Max(_reported, Math.Clamp(percent, 0, 100)));
}
