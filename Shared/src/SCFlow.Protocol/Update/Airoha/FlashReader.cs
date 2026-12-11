using System.Buffers.Binary;
using System.Diagnostics;

namespace SCFlow.Protocol.Update.Airoha;

public sealed record FlashPartition(uint Address, uint Length, byte Type)
{
    public long End => (long)Address + Length;
}

public sealed record FlashBackup(byte Storage, uint Start, byte[] Data, IReadOnlyList<FlashPartition> Partitions, IReadOnlyList<uint> Unreadable)
{
    internal const int MinWhole = 1024 * 1024, MaxWhole = 32 * 1024 * 1024;

    private const int EntryOffset = 12, EntrySize = 48, BlockSize = 4096;
    internal const int TableSize = 4096;
    private const long MaxSize = 64 * 1024 * 1024;

    public static IReadOnlyList<FlashPartition>? ParseTable(ReadOnlySpan<byte> table)
    {
        var list = new List<FlashPartition>();
        bool ended = false;
        for (int at = EntryOffset; at + EntrySize <= Math.Min(table.Length, TableSize); at += EntrySize)
        {
            var e = table.Slice(at, EntrySize);
            uint address = BinaryPrimitives.ReadUInt32LittleEndian(e), length = BinaryPrimitives.ReadUInt32LittleEndian(e[8..]);
            if (e[36] == 0xFF || (address == uint.MaxValue && length == uint.MaxValue)) { ended = true; break; }
            if (length == 0 || length % BlockSize != 0 || address % BlockSize != 0) return null;
            list.Add(new FlashPartition(address, length, e[36]));
        }
        if (!ended || list.Count < 2) return null;
        var sorted = list.OrderBy(p => p.Address).ToList();
        for (int i = 1; i < sorted.Count; i++)
            if (sorted[i].Address < sorted[i - 1].End) return null;
        return sorted[^1].End - sorted[0].Address > MaxSize ? null : sorted;
    }

    internal static (uint Start, long End) Range(IReadOnlyList<FlashPartition> sorted, uint tableAddress)
    {
        uint start = sorted[0].Address;
        if (tableAddress < start && start - tableAddress <= 1024 * 1024) start = tableAddress;
        return (start, sorted[^1].End);
    }

    public static bool IsBackup(ReadOnlySpan<byte> file)
    {
        if (file.Length is >= MinWhole and <= MaxWhole && System.Numerics.BitOperations.IsPow2(file.Length)) return true;
        if (ParseTable(file) is not { } parts) return false;
        var (start, end) = Range(parts, parts[0].Address & 0xFF00_0000);
        return file.Length == end - start || file.Length == parts[^1].End - parts[0].Address;
    }
}

public sealed class FlashReader(RaceLink link)
{
    private const int PageSize = 256, BlockSize = 4096;
    internal static TimeSpan ReplyTimeout = TimeSpan.FromSeconds(4);

    private static readonly (byte Storage, uint Address)[] TablePlaces = [(0, 0), (1, 0), (0, 0x0800_0000)];

    public event Action<string, int>? Progress;

    public async Task<FlashBackup> ReadAsync(CancellationToken ct)
    {
        Progress?.Invoke("Looking for the firmware in the headset's memory…", 0);
        var (storage, tableAddress, table, known) = await FindTableAsync(ct).ConfigureAwait(false);
        var parts = known ?? [new FlashPartition(tableAddress, await FindSizeAsync(storage, tableAddress, ct).ConfigureAwait(false), 0)];
        var (start, end) = FlashBackup.Range(parts, tableAddress);
        var data = new byte[end - start];
        Array.Fill(data, (byte)0xFF);
        if (tableAddress >= start && tableAddress + (long)table.Length <= end) table.CopyTo(data, tableAddress - start);

        long total = parts.Sum(p => (long)p.Length), done = 0;
        int shown = -1;
        var unreadable = new List<uint>();
        var clock = Stopwatch.StartNew();
        foreach (var part in parts)
            for (uint offset = 0; offset < part.Length; offset += PageSize, done += PageSize)
            {
                uint address = part.Address + offset;
                try { (await ReadPageAsync(storage, address, 3, ct).ConfigureAwait(false)).CopyTo(data, address - start); }
                catch (FlashReadRefusedException)
                {
                    unreadable.Add(address);
                    uint rest = BlockSize - address % BlockSize - PageSize;
                    offset += rest;
                    done += rest;
                }
                int percent = (int)(done * 100 / total);
                if (percent == shown) continue;
                shown = percent;
                string left = percent < 1 ? "" : $", about {Math.Max(1, Math.Round(clock.Elapsed.TotalMinutes * (total - done) / done)):0} min left";
                Progress?.Invoke($"Reading: {done / 1024:N0} of {total / 1024:N0} KB{left}", percent);
            }
        if (unreadable.Count * (long)BlockSize >= total)
            throw new NotSupportedException("The headset refused to hand over any of its firmware.");
        return new FlashBackup(storage, start, data, known ?? [], unreadable);
    }

    private async Task<uint> FindSizeAsync(byte storage, uint start, CancellationToken ct)
    {
        var samples = new List<(uint Offset, byte[] Page)>();
        for (uint offset = 0; offset < FlashBackup.MinWhole && samples.Count < 4; offset += 0x8000)
        {
            try
            {
                var page = await ReadPageAsync(storage, start + offset, 3, ct).ConfigureAwait(false);
                if (page.Any(b => b != page[0])) samples.Add((offset, page));
            }
            catch (FlashReadRefusedException) { }
        }
        if (samples.Count == 0) throw new NotSupportedException("The headset's memory reads as blank, so there is nothing to back up.");

        for (uint size = FlashBackup.MinWhole; size < FlashBackup.MaxWhole; size *= 2)
        {
            int refused = 0, repeated = 0;
            foreach (var (offset, page) in samples)
            {
                try { if ((await ReadPageAsync(storage, start + size + offset, 3, ct).ConfigureAwait(false)).AsSpan().SequenceEqual(page)) repeated++; }
                catch (FlashReadRefusedException) { refused++; }
            }
            if (refused == samples.Count || repeated == samples.Count) return size;
        }
        return FlashBackup.MaxWhole;
    }

    private async Task<(byte Storage, uint Address, byte[] Table, IReadOnlyList<FlashPartition>? Parts)> FindTableAsync(CancellationToken ct)
    {
        (byte, uint, byte[], IReadOnlyList<FlashPartition>?)? readable = null;
        var answers = new List<string>();
        foreach (var (storage, address) in TablePlaces)
        {
            try
            {
                var table = new byte[FlashBackup.TableSize];
                for (uint at = 0; at < table.Length; at += PageSize)
                    (await ReadPageAsync(storage, address + at, 2, ct).ConfigureAwait(false)).CopyTo(table, at);
                if (FlashBackup.ParseTable(table) is { } parts) return (storage, address, table, parts);
                readable ??= (storage, address, table, null);
            }
            catch (RaceCancelledException ex)
            {
                throw new NotSupportedException("This headset does not allow its firmware to be read (it answered: " + ex.Message.TrimEnd('.') + ").", ex);
            }
            catch (Exception ex) when (ex is TimeoutException or FlashReadRefusedException)
            {
                answers.Add($"storage {storage} at 0x{address:X8}: {ex.Message.TrimEnd('.')}");
            }
        }
        return readable ?? throw new NotSupportedException($"This headset does not allow its firmware to be read ({string.Join("; ", answers)}).");
    }

    private async Task<byte[]> ReadPageAsync(byte storage, uint address, int tries, CancellationToken ct)
    {
        var payload = new byte[6];
        payload[0] = storage;
        payload[1] = 1;
        BinaryPrimitives.WriteUInt32LittleEndian(payload.AsSpan(2), address);
        var command = new RacePacket(RacePacket.HeadPlain, RacePacket.Command, RaceId.ReadPage, payload);

        bool Match(RacePacket p) => p.Id == RaceId.ReadPage && p.Type != RacePacket.Command && p.Payload.Length > 0 &&
            (p.Status != 0 || (p.Payload.Length is PageSize + 7 or PageSize + 8 &&
                               BinaryPrimitives.ReadUInt32LittleEndian(p.Payload.AsSpan(p.Payload.Length - PageSize - 4)) == address));

        for (int attempt = 1; ; attempt++)
        {
            ct.ThrowIfCancellationRequested();
            var wait = link.WaitAsync(Match, ReplyTimeout, ct);
            try
            {
                await link.SendAsync(command, ct).ConfigureAwait(false);
                var reply = await wait.ConfigureAwait(false);
                if (reply.Status != 0) throw new FlashReadRefusedException($"refused with status 0x{reply.Status:X2} at 0x{address:X8}");
                return reply.Payload[^PageSize..];
            }
            catch (TimeoutException) when (attempt < tries) { }
            catch (TimeoutException) { throw new TimeoutException($"no answer to a read at 0x{address:X8}"); }
            catch
            {
                _ = wait.ContinueWith(t => _ = t.Exception, TaskContinuationOptions.OnlyOnFaulted);
                throw;
            }
        }
    }
}

public sealed class FlashReadRefusedException(string message) : IOException(message);
