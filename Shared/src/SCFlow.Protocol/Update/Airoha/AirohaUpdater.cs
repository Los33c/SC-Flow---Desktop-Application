using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace SCFlow.Protocol.Update.Airoha;

public enum AirohaChip { Mt2811, Mt2822, Ab1562, Mt2833, Mt2855 }

public sealed record AirohaFotaInfo(byte StorageType, uint PartitionAddress, uint PartitionLength, ushort State)
{
    public bool ImageReady => State == AirohaUpdater.StateTransferred;
}

public sealed class AirohaUpdater(RaceLink link, bool background = false, AirohaChip chip = AirohaChip.Mt2811)
{
    public static bool Supports(AirohaChip chip) => chip is AirohaChip.Mt2811 or AirohaChip.Mt2822 or AirohaChip.Mt2833 or AirohaChip.Mt2855;

    internal enum LeRole { None, Single, Agent, Partner }
    internal LeRole Le { get; init; }
    internal Func<CancellationToken, Task>? BeforeStart { get; init; }
    internal Action? Started { get; init; }
    private bool LePair => Le is LeRole.Agent or LeRole.Partner;
    private ushort FinalState => LePair ? PairStateDone : StateTransferred;

    private bool NewGeneration => chip != AirohaChip.Mt2811;
    private bool _sessionOpen;
    private byte Head => NewGeneration && !_sessionOpen ? RacePacket.HeadPlain : RacePacket.HeadFota;
    private RacePacket Cmd(ushort id, params byte[] payload) => new(Head, RacePacket.Command, id, payload);
    private byte StartMode => !background ? (byte)1 : chip == AirohaChip.Mt2855 ? (byte)2 : (byte)0;

    public const ushort StateTransferred = 0x0211;
    private const ushort StateErasing = 0x0200, StateErased = 0x0201, StateProgramming = 0x0210;
    private const int BlockSize = 4096, PageSize = 256;
    private int PagesPerCommand => chip == AirohaChip.Mt2855 ? 2 : 1;
    internal const int CompareSpan = 512 * 1024;

    internal static TimeSpan ReplyTimeout = TimeSpan.FromSeconds(9), CommitTimeout = TimeSpan.FromSeconds(30),
        BackgroundPause = TimeSpan.FromMilliseconds(200);

    public event Action<string, int>? Progress;

    private sealed class Block(uint address, byte[] data)
    {
        public uint Address { get; } = address;
        public byte[] Data { get; } = data;
        public bool Erased { get; set; }
        public bool NeedsProgram { get; set; } = true;
    }

    public async Task<string> ReadChipNameAsync(CancellationToken ct)
    {
        var request = new RacePacket(RacePacket.HeadPlain, RacePacket.Command, RaceId.ReadNvKey, [0x02, 0x10, 0xE8, 0x03]);
        for (int attempt = 0; ; attempt++)
        {
            var reply = await link.RequestAsync(request, RacePacket.Response, ReplyTimeout, ct).ConfigureAwait(false);
            int length = reply.Payload.Length >= 2 ? BinaryPrimitives.ReadUInt16LittleEndian(reply.Payload) : 0;
            if (length > 0 && reply.Payload.Length >= 2 + length)
                return Encoding.ASCII.GetString(reply.Payload, 2, length).TrimEnd('\0').Trim();
            if (attempt >= 2) return "";
        }
    }

    public static string FamilyName(AirohaChip chip) => chip.ToString().ToUpperInvariant();

    public static AirohaChip ChipFromName(string name) =>
        name.Contains("1562") ? AirohaChip.Ab1562
        : name.Contains("283") || name.Contains("158") || name.Contains("157") ? AirohaChip.Mt2833
        : name.Contains("285") ? AirohaChip.Mt2855
        : name.Contains("2822") || name.Contains("1568") || name.Contains("1565") ? AirohaChip.Mt2822
        : AirohaChip.Mt2811;

    public async Task<AirohaFotaInfo> QueryAsync(CancellationToken ct)
    {
        var inquiry = await OkAsync(Cmd(RaceId.FotaInquiry, 0), RacePacket.Response, ct, minPayload: 11).ConfigureAwait(false);
        var state = await OkAsync(Cmd(RaceId.FotaQueryState), RacePacket.Response, ct, minPayload: 3).ConfigureAwait(false);
        return new AirohaFotaInfo(inquiry.Payload[2], BinaryPrimitives.ReadUInt32LittleEndian(inquiry.Payload.AsSpan(3)),
            BinaryPrimitives.ReadUInt32LittleEndian(inquiry.Payload.AsSpan(7)), BinaryPrimitives.ReadUInt16LittleEndian(state.Payload.AsSpan(1)));
    }

    public sealed record DryRunResult(AirohaFotaInfo Info, int Blocks, int ErasedBlocks, bool FirstBlockMatchesHash);

    public async Task<DryRunResult> DryRunAsync(CancellationToken ct)
    {
        if (!Supports(chip)) throw new NotSupportedException($"The {FamilyName(chip)} chip family is not supported.");
        _sessionOpen = false;
        try
        {
            var info = await OpenSessionAsync(ct).ConfigureAwait(false);
            if (!_sessionOpen) throw new InvalidOperationException("The headset holds an image waiting to be installed, so no new session was opened.");
            int count = (int)(info.PartitionLength / BlockSize);
            if (count <= 0 || count > 16384) throw new InvalidDataException($"The headset reported an implausible update partition ({info.PartitionLength:N0} bytes).");
            var blocks = Enumerable.Range(0, count).Select(i => new Block(info.PartitionAddress + (uint)(i * BlockSize), new byte[BlockSize])).ToList();
            await ReadEraseStatusAsync(blocks, info.StorageType, ct).ConfigureAwait(false);

            var first = await OkAsync(new RacePacket(Head, RacePacket.Command, RaceId.GetSha256,
                AddressAndLength(info.StorageType, info.PartitionAddress, BlockSize)), RacePacket.Indication, ct, minPayload: 43).ConfigureAwait(false);
            var blank = new byte[BlockSize];
            Array.Fill(blank, (byte)0xFF);
            bool hashAgrees = blocks[0].Erased == first.Payload.AsSpan(11, 32).SequenceEqual(SHA256.HashData(blank));
            return new DryRunResult(info, count, blocks.Count(b => b.Erased), hashAgrees);
        }
        finally
        {
            if (_sessionOpen)
            try { await link.RequestAsync(Cmd(RaceId.FotaCancel, 7, 1, 0), RacePacket.Response, TimeSpan.FromSeconds(5), CancellationToken.None, tries: 1).ConfigureAwait(false); }
            catch (Exception) { }
        }
    }

    public async Task TransferAsync(byte[] image, CancellationToken ct)
    {
        if (image.Length == 0) throw new ArgumentException("The firmware image is empty.", nameof(image));
        if (!Supports(chip)) throw new NotSupportedException($"The {FamilyName(chip)} chip family is not supported.");
        _sessionOpen = false;
        _reported = 0;
        try
        {
            Report("Starting the update session…", 0);
            var info = await OpenSessionAsync(ct, image.Length).ConfigureAwait(false);
            if (info.ImageReady && Le == LeRole.None)
            {
                Report("The headset already holds a verified image.", 100);
                if (NewGeneration) StartKeepAlive();
                return;
            }
            CheckFits(info, image.Length);

            if (!NewGeneration && !background) await OkAsync(Cmd(RaceId.FotaActive, 0), RacePacket.Indication, ct).ConfigureAwait(false);

            var blocks = Split(image, info.PartitionAddress);
            byte storage = info.StorageType;

            Report("Checking what is already on the headset…", 1);
            await ReadEraseStatusAsync(blocks, storage, ct).ConfigureAwait(false);
            bool allErased = blocks.All(b => b.Erased);
            bool skipErase = allErased, skipToVerify = false;
            if (!blocks[0].Erased)
            {
                var resume = await CompareAsync(blocks, storage, ct).ConfigureAwait(false);
                skipToVerify = resume == Resume.Complete;
                skipErase = resume != Resume.None && blocks.All(b => !b.NeedsProgram || b.Erased);
            }

            await OkAsync(Cmd(RaceId.FotaStartTransaction), RacePacket.Response, ct).ConfigureAwait(false);
            if (!skipToVerify)
            {
                if (!skipErase)
                {
                    if (Le == LeRole.None) await WriteStateAsync(StateErasing, ct).ConfigureAwait(false);
                    await EraseAsync(blocks, storage, ct).ConfigureAwait(false);
                }
                if (Le == LeRole.None)
                {
                    await WriteStateAsync(StateErased, ct).ConfigureAwait(false);
                    await WriteStateAsync(StateProgramming, ct).ConfigureAwait(false);
                }
                await ProgramAsync(blocks, storage, ct).ConfigureAwait(false);
            }

            Report("The headset is verifying the image…", 99);
            var check = await link.RequestAsync(Cmd(RaceId.FotaCheckIntegrity, 1, 0, storage), RacePacket.Indication, ReplyTimeout, ct).ConfigureAwait(false);
            if (check.Status != 0)
                throw new InvalidDataException("The headset rejected the firmware image after its integrity check. Nothing was installed.");
            await WriteStateAsync(FinalState, ct).ConfigureAwait(false);
            var after = await OkAsync(Cmd(RaceId.FotaQueryState), RacePacket.Response, ct, minPayload: 3).ConfigureAwait(false);
            if (BinaryPrimitives.ReadUInt16LittleEndian(after.Payload.AsSpan(1)) != FinalState)
                throw new InvalidOperationException("The headset did not accept the transferred image.");
            Report("Transfer complete.", 100);
            if (NewGeneration) StartKeepAlive();
        }
        catch (Exception ex) when (_sessionOpen && ex is not RaceCancelledException)
        {
            byte reason = ex is OperationCanceledException ? (byte)0 : ex is TimeoutException ? (byte)2 : (byte)1;
            await SendCancelAsync(reason).ConfigureAwait(false);
            throw;
        }
    }

    private async Task SendCancelAsync(byte reason)
    {
        if (Le == LeRole.Partner) return;
        try { await link.SendAsync(Cmd(RaceId.FotaCancel, 7, CancelScope, reason), CancellationToken.None).ConfigureAwait(false); }
        catch (Exception) { }
    }

    internal async Task AbandonAsync(byte reason)
    {
        try { await StopKeepAliveAsync().ConfigureAwait(false); } catch (Exception) { }
        if (_sessionOpen) await SendCancelAsync(reason).ConfigureAwait(false);
    }

    internal async Task ConfirmBothAsync(CancellationToken ct)
    {
        await StopKeepAliveAsync().ConfigureAwait(false);
        var states = await OkAsync(Cmd(RaceId.TwsQueryState), RacePacket.Indication, ct, minPayload: 5).ConfigureAwait(false);
        if (BinaryPrimitives.ReadUInt16LittleEndian(states.Payload.AsSpan(1)) != PairStateDone ||
            BinaryPrimitives.ReadUInt16LittleEndian(states.Payload.AsSpan(3)) != PairStateDone)
            throw new InvalidOperationException("The earbuds do not both report a finished transfer. Nothing was installed.");
        StartKeepAlive();
    }

    private async Task<AirohaFotaInfo> OpenSessionAsync(CancellationToken ct, int imageLength = 0)
    {
        if (!NewGeneration)
        {
            await OkAsync(Cmd(RaceId.FotaStart, 1), RacePacket.Indication, ct, FailText("could not start the update")).ConfigureAwait(false);
            _sessionOpen = true;
            await TransmitIntervalAsync(ct).ConfigureAwait(false);
            return await QueryAsync(ct).ConfigureAwait(false);
        }

        foreach (var query in new[] { Cmd(RaceId.GetBattery, 0), Cmd(RaceId.FotaGetVersion, 0) })
        {
            try { await link.RequestAsync(query, RacePacket.Indication, TimeSpan.FromSeconds(6), ct, tries: 1).ConfigureAwait(false); }
            catch (TimeoutException) { }
        }
        var state = await OkAsync(Cmd(RaceId.FotaQueryState), RacePacket.Response, ct, minPayload: 3).ConfigureAwait(false);
        if (BeforeStart != null) await BeforeStart(ct).ConfigureAwait(false);
        if (Le == LeRole.Partner) _sessionOpen = true;
        var inquiry = await OkAsync(Cmd(RaceId.FotaInquiry, 0), RacePacket.Response, ct, minPayload: 11).ConfigureAwait(false);
        var info = new AirohaFotaInfo(inquiry.Payload[2], BinaryPrimitives.ReadUInt32LittleEndian(inquiry.Payload.AsSpan(3)),
            BinaryPrimitives.ReadUInt32LittleEndian(inquiry.Payload.AsSpan(7)), BinaryPrimitives.ReadUInt16LittleEndian(state.Payload.AsSpan(1)));
        if (info.ImageReady && Le == LeRole.None) return info;
        CheckFits(info, imageLength);

        _sessionOpen = true;
        byte[] start = Le == LeRole.None ? [1, StartMode] : [LePair ? (byte)3 : (byte)1, (byte)(StartMode | 0x10)];
        if (Le != LeRole.Partner)
        {
            try { await OkAsync(Cmd(RaceId.FotaStart, start), RacePacket.Indication, ct, FailText("could not start the update")).ConfigureAwait(false); }
            catch (Exception ex) when (ex is not RaceCancelledException) { _sessionOpen = false; throw; }
        }
        Started?.Invoke();
        await TransmitIntervalAsync(ct).ConfigureAwait(false);
        return info;
    }

    private void CheckFits(AirohaFotaInfo info, int imageLength)
    {
        if (info.PartitionLength == 0 || imageLength == 0) return;
        long room = NewGeneration ? (long)info.PartitionLength - BlockSize : info.PartitionLength;
        long needed = NewGeneration ? (imageLength + BlockSize - 1L) / BlockSize * BlockSize : imageLength;
        if (needed > room)
            throw new InvalidDataException($"The firmware ({imageLength:N0} bytes) does not fit the headset's update partition ({info.PartitionLength:N0} bytes).");
    }

    private async Task TransmitIntervalAsync(CancellationToken ct)
    {
        try { await link.RequestAsync(Cmd(RaceId.FotaTransmitInterval, 1, 0), RacePacket.Indication, TimeSpan.FromSeconds(6), ct, tries: 1).ConfigureAwait(false); }
        catch (TimeoutException) { }
    }

    public async Task CommitAsync(CancellationToken ct)
    {
        await StopKeepAliveAsync().ConfigureAwait(false);
        bool both = _pair || LePair;
        Report(both ? "Installing: both earbuds will restart…" : "Installing: the headset will restart…", 100);
        ushort id = both ? RaceId.TwsCommit : RaceId.FotaCommit;
        var timeout = both ? PairCommitTimeout : CommitTimeout;
        var failed = link.WaitAsync(p => p.Id == id && p.Type != RacePacket.Command && p.Status != 0, timeout, ct);
        await link.SendAsync(both ? Cmd(id) : Cmd(id, 0), ct).ConfigureAwait(false);
        var done = await Task.WhenAny(link.Closed, failed).ConfigureAwait(false);
        if (done == link.Closed) { _ = failed.ContinueWith(t => _ = t.Exception, TaskContinuationOptions.OnlyOnFaulted); return; }
        try
        {
            await failed.ConfigureAwait(false);
            throw new InvalidOperationException("The headset refused to install the update.");
        }
        catch (IOException) { }
        catch (TimeoutException) { throw new TimeoutException("The headset did not restart to install the update."); }
    }

    private bool _pair;
    private byte CancelScope => _pair || LePair ? (byte)3 : (byte)1;
    private CancellationTokenSource? _pingCts;
    private Task? _ping;
    private volatile Exception? _pingFailure;
    private const ushort PairStateDone = 0x0311, PairStateErasing = 0x0300, PairStateErased = 0x0301, PairStateProgramming = 0x0310;

    internal static TimeSpan PairPause = TimeSpan.FromSeconds(1), RoleSwitchPause = TimeSpan.FromSeconds(3),
        ReconnectTimeout = TimeSpan.FromSeconds(10), RoleSwitchTimeout = TimeSpan.FromSeconds(15), PingInterval = TimeSpan.FromSeconds(9), PairCommitTimeout = TimeSpan.FromSeconds(15);

    public static bool SupportsPair(AirohaChip chip) => Supports(chip);

    private enum PairAction { None, Write, RoleSwitch }

    public async Task TransferPairAsync(byte[] image, Func<CancellationToken, Task<RaceLink>> reopen, CancellationToken ct)
    {
        if (image.Length == 0) throw new ArgumentException("The firmware image is empty.", nameof(image));
        if (!SupportsPair(chip)) throw new NotSupportedException($"Earbud pairs on the {FamilyName(chip)} chip family are not supported.");
        _pair = true;
        _reported = 0;
        var last = PairAction.None;
        int roleSwitches = 0, passes = 0;
        try
        {
            while (true)
            {
                _sessionOpen = false;
                Report("Starting the update session…", passes == 0 ? 0 : 50);
                byte storage = 0;
                uint address = 0;
                if (!NewGeneration)
                {
                    await OkAsync(Cmd(RaceId.FotaStart, 3), RacePacket.Indication, ct, FailText("could not start the update")).ConfigureAwait(false);
                    _sessionOpen = true;
                    await TransmitIntervalAsync(ct).ConfigureAwait(false);
                    await OkAsync(Cmd(RaceId.CheckAgentChannel), RacePacket.Response, ct, minPayload: 2).ConfigureAwait(false);
                    (storage, address) = await QueryPairPartitionAsync(image.Length, ct).ConfigureAwait(false);
                    await AskBothAsync(RaceId.FotaGetVersion, ct).ConfigureAwait(false);
                }
                else
                {
                    await OkAsync(Cmd(RaceId.CheckAgentChannel), RacePacket.Response, ct, minPayload: 2).ConfigureAwait(false);
                    await AskBothAsync(RaceId.GetBattery, ct).ConfigureAwait(false);
                    await AskBothAsync(RaceId.FotaGetVersion, ct).ConfigureAwait(false);
                }

                while (true)
                {
                    var states = await OkAsync(Cmd(RaceId.TwsQueryState), RacePacket.Indication, ct, minPayload: 5).ConfigureAwait(false);
                    ushort agent = BinaryPrimitives.ReadUInt16LittleEndian(states.Payload.AsSpan(1)), partner = BinaryPrimitives.ReadUInt16LittleEndian(states.Payload.AsSpan(3));
                    await Task.Delay(PairPause, ct).ConfigureAwait(false);

                    if (agent == PairStateDone && partner == PairStateDone && last == PairAction.Write)
                    {
                        Report("Transfer complete on both earbuds.", 100);
                        _sessionOpen = true;
                        StartKeepAlive();
                        return;
                    }
                    if (agent == PairStateDone && partner != PairStateDone && (!NewGeneration || last == PairAction.Write))
                    {
                        if (++roleSwitches > 2) throw new InvalidOperationException("The earbuds keep swapping roles without finishing the transfer.");
                        last = PairAction.RoleSwitch;
                        Report("Switching to the other earbud…", 50);
                        await SwitchRolesAsync(reopen, ct).ConfigureAwait(false);
                        break;
                    }
                    if (++passes > 4) throw new InvalidOperationException("The earbuds did not reach the finished state.");
                    last = PairAction.Write;
                    if (NewGeneration)
                    {
                        (storage, address) = await QueryPairPartitionAsync(image.Length, ct).ConfigureAwait(false);
                        _sessionOpen = true;
                        try { await OkAsync(Cmd(RaceId.FotaStart, 3, StartMode), RacePacket.Indication, ct, FailText("could not start the update")).ConfigureAwait(false); }
                        catch (Exception ex) when (ex is not RaceCancelledException) { _sessionOpen = false; throw; }
                        await TransmitIntervalAsync(ct).ConfigureAwait(false);
                    }
                    await WritePairStagesAsync(image, storage, address, partnerAlreadyDone: partner == PairStateDone, ct).ConfigureAwait(false);
                }
            }
        }
        catch (Exception ex) when (_sessionOpen && ex is not RaceCancelledException)
        {
            byte reason = ex is OperationCanceledException ? (byte)0 : ex is TimeoutException ? (byte)2 : (byte)1;
            try { await link.SendAsync(Cmd(RaceId.FotaCancel, 7, CancelScope, reason), CancellationToken.None).ConfigureAwait(false); }
            catch (Exception) { }
            throw;
        }
    }

    private async Task<(byte Storage, uint Address)> QueryPairPartitionAsync(int imageLength, CancellationToken ct)
    {
        var partition = await OkAsync(Cmd(RaceId.TwsQueryPartition, 0), RacePacket.Indication, ct, minPayload: 11).ConfigureAwait(false);
        byte storage = partition.Payload[2];
        uint address = BinaryPrimitives.ReadUInt32LittleEndian(partition.Payload.AsSpan(3)), length = BinaryPrimitives.ReadUInt32LittleEndian(partition.Payload.AsSpan(7));
        if (storage != 1 && address == 0) throw new InvalidDataException("The earbuds did not report an update partition.");
        CheckFits(new AirohaFotaInfo(storage, address, length, 0), imageLength);
        return (storage, address);
    }

    private async Task AskBothAsync(ushort id, CancellationToken ct)
    {
        foreach (byte role in new byte[] { 0, 1 })
        {
            try { await link.RequestAsync(Cmd(id, role), RacePacket.Indication, TimeSpan.FromSeconds(6), ct, tries: 1).ConfigureAwait(false); }
            catch (TimeoutException) { }
        }
    }

    private async Task WritePairStagesAsync(byte[] image, byte storage, uint address, bool partnerAlreadyDone, CancellationToken ct)
    {
        int basePct = partnerAlreadyDone ? 50 : 0;
        if (!background && !NewGeneration)
            foreach (byte role in new byte[] { 0, 1 })
                await OkAsync(Cmd(RaceId.FotaActive, role), RacePacket.Indication, ct).ConfigureAwait(false);

        var agent = Split(image, address);
        var partner = Split(image, address);
        Report("Checking what is already on the earbuds…", basePct + 1);
        await ReadEraseStatusAsync(agent, storage, ct, role: 0).ConfigureAwait(false);
        await ReadEraseStatusAsync(partner, storage, ct, role: 1).ConfigureAwait(false);

        var skip = new HashSet<string>();
        bool partnerComplete = false;
        if (agent.All(b => b.Erased) && partner.All(b => b.Erased))
            skip.UnionWith(["compare", "twsTransaction", "state300", "twsState300", "erase", "state301", "twsState301"]);
        else if (agent[0].Erased && partner[0].Erased)
            skip.UnionWith(["compare", "transaction", "state300", "state301"]);
        else
        {
            var a = agent[0].Erased ? Resume.SkipErase : await CompareAsync(agent, storage, ct, role: 0).ConfigureAwait(false);
            var p = partner[0].Erased ? Resume.SkipErase : await CompareAsync(partner, storage, ct, role: 1).ConfigureAwait(false);
            partnerComplete = p == Resume.Complete;
            if (a == Resume.Complete)
                skip.UnionWith(["twsTransaction", "state300", "twsState300", "erase", "state301", "twsState301", "state310", "program"]);
            else if (p != Resume.None && a == Resume.SkipErase)
                skip.UnionWith(["twsTransaction", "state300", "twsState300", "erase", "state301", "twsState301"]);
            else if (p != Resume.None)
                skip.UnionWith(["twsTransaction", "twsState300", "twsState301"]);
            else
                skip.UnionWith(["transaction", "state300", "state301"]);
        }
        if (agent.Concat(partner).Any(b => b.NeedsProgram && !b.Erased)) skip.Remove("erase");
        bool Run(string stage) => !skip.Contains(stage);

        if (Run("transaction")) await OkAsync(Cmd(RaceId.FotaStartTransaction), RacePacket.Response, ct).ConfigureAwait(false);
        if (Run("twsTransaction")) await OkAsync(Cmd(RaceId.TwsStartTransaction), RacePacket.Indication, ct).ConfigureAwait(false);
        if (Run("state300")) await WriteStateAsync(PairStateErasing, ct).ConfigureAwait(false);
        if (Run("twsState300")) await WritePairStateAsync(PairStateErasing, ct).ConfigureAwait(false);
        if (Run("erase")) await ErasePairAsync(agent, partner, storage, basePct, ct).ConfigureAwait(false);
        if (Run("state301")) await WriteStateAsync(PairStateErased, ct).ConfigureAwait(false);
        if (Run("twsState301")) await WritePairStateAsync(PairStateErased, ct).ConfigureAwait(false);
        if (Run("state310")) await WriteStateAsync(PairStateProgramming, ct).ConfigureAwait(false);
        if (Run("program")) await ProgramAsync(agent, storage, ct, basePct + 8, 41).ConfigureAwait(false);

        Report("The earbud is verifying the image…", basePct + 49);
        var check = await link.RequestAsync(Cmd(RaceId.FotaCheckIntegrity, 1, 0, storage), RacePacket.Indication, ReplyTimeout, ct).ConfigureAwait(false);
        if (check.Status != 0) throw new InvalidDataException("The earbud rejected the firmware image after its integrity check. Nothing was installed.");
        await WriteStateAsync(PairStateDone, ct).ConfigureAwait(false);
        if (partnerComplete)
        {
            var other = await link.RequestAsync(Cmd(RaceId.FotaCheckIntegrity, 1, 1, storage), RacePacket.Indication, ReplyTimeout, ct).ConfigureAwait(false);
            if (other.Status != 0) throw new InvalidDataException("The other earbud rejected the firmware image after its integrity check. Nothing was installed.");
            await WritePairStateAsync(PairStateDone, ct).ConfigureAwait(false);
        }
    }

    private Task WritePairStateAsync(ushort state, CancellationToken ct) =>
        OkAsync(Cmd(RaceId.TwsWriteState, (byte)state, (byte)(state >> 8), (byte)state, (byte)(state >> 8)), RacePacket.Indication, ct);

    private async Task ErasePairAsync(List<Block> agent, List<Block> partner, byte storage, int basePct, CancellationToken ct)
    {
        var a = agent.Where(b => b.NeedsProgram && !b.Erased).ToList();
        var p = partner.Where(b => b.NeedsProgram && !b.Erased).ToList();
        int total = Math.Max(a.Count, p.Count);
        for (int i = 0; i < total; i++)
        {
            ct.ThrowIfCancellationRequested();
            uint aAddr = i < a.Count ? a[i].Address : 0, pAddr = i < p.Count ? p[i].Address : 0;
            var payload = new byte[18];
            payload[0] = storage;
            if (i < a.Count) BinaryPrimitives.WriteUInt32LittleEndian(payload.AsSpan(1), BlockSize);
            BinaryPrimitives.WriteUInt32LittleEndian(payload.AsSpan(5), aAddr);
            payload[9] = storage;
            if (i < p.Count) BinaryPrimitives.WriteUInt32LittleEndian(payload.AsSpan(10), BlockSize);
            BinaryPrimitives.WriteUInt32LittleEndian(payload.AsSpan(14), pAddr);
            await OkAsync(new RacePacket(RacePacket.HeadFota, RacePacket.Command, RaceId.TwsErase, payload), RacePacket.Indication, ct, minPayload: 19,
                match: r => r.Payload.Length >= 19 && BinaryPrimitives.ReadUInt32LittleEndian(r.Payload.AsSpan(6)) == aAddr &&
                            BinaryPrimitives.ReadUInt32LittleEndian(r.Payload.AsSpan(15)) == pAddr).ConfigureAwait(false);
            if (i < a.Count) a[i].Erased = true;
            if (i < p.Count) p[i].Erased = true;
            Report($"Erasing: {i + 1} / {total}", basePct + 2 + 6 * (i + 1) / total);
        }
    }

    private async Task SwitchRolesAsync(Func<CancellationToken, Task<RaceLink>> reopen, CancellationToken ct)
    {
        var reply = await link.RequestAsync(Cmd(RaceId.RoleSwitch), RacePacket.Indication, NewGeneration ? RoleSwitchTimeout : ReplyTimeout, ct).ConfigureAwait(false);
        if (reply.Status != 0) throw new InvalidOperationException($"The earbuds refused to swap roles (status 0x{reply.Status:X2}).");
        _sessionOpen = false;
        await link.DisposeAsync().ConfigureAwait(false);
        Exception? last = null;
        for (int attempt = 0; attempt < 20; attempt++)
        {
            await Task.Delay(RoleSwitchPause, ct).ConfigureAwait(false);
            try
            {
                link = await reopen(ct).WaitAsync(ReconnectTimeout, ct).ConfigureAwait(false);
                return;
            }
            catch (Exception ex) when (ex is not OperationCanceledException) { last = ex; }
        }
        throw new IOException("Could not reconnect to the earbuds after they swapped roles. The transfer resumes when you press Install again.", last);
    }

    private void StartKeepAlive()
    {
        _pingCts = new CancellationTokenSource();
        var token = _pingCts.Token;
        _ping = Task.Run(async () =>
        {
            int missed = 0;
            while (!token.IsCancellationRequested)
            {
                try { await Task.Delay(PingInterval, token).ConfigureAwait(false); } catch (OperationCanceledException) { return; }
                try
                {
                    var pong = await link.RequestAsync(Cmd(RaceId.TwsPing, 1, NewGeneration && _pair ? (byte)1 : (byte)0), RacePacket.Indication, PingInterval, token, tries: 1).ConfigureAwait(false);
                    missed = pong.Status == 0 ? 0 : missed + 1;
                }
                catch (OperationCanceledException) { return; }
                catch (TimeoutException) { missed++; }
                catch (Exception ex) { _pingFailure = ex; return; }
                if (missed > 3) { _pingFailure = new TimeoutException("The earbuds stopped answering after the transfer."); return; }
            }
        });
    }

    public RaceLink Link => link;

    public async Task CloseAsync()
    {
        try { await StopKeepAliveAsync().ConfigureAwait(false); } catch (Exception) { }
        try { await link.DisposeAsync().ConfigureAwait(false); } catch (Exception) { }
    }

    internal async Task StopKeepAliveAsync()
    {
        if (_pingCts == null) return;
        _pingCts.Cancel();
        if (_ping != null) { try { await _ping.ConfigureAwait(false); } catch (Exception) { } }
        _pingCts.Dispose();
        _pingCts = null;
        if (_pingFailure is { } failure) throw new IOException("The connection to the earbuds was lost before the install could start: " + failure.Message, failure);
    }

    private static List<Block> Split(byte[] image, uint address)
    {
        var blocks = new List<Block>((image.Length + BlockSize - 1) / BlockSize);
        for (int offset = 0; offset < image.Length; offset += BlockSize)
            blocks.Add(new Block(address + (uint)offset, image[offset..Math.Min(offset + BlockSize, image.Length)]));
        return blocks;
    }

    private static byte[] AddressAndLength(byte storage, uint address, uint length, byte role = 0)
    {
        var p = new byte[10];
        p[0] = storage;
        p[1] = role;
        BinaryPrimitives.WriteUInt32LittleEndian(p.AsSpan(2), address);
        BinaryPrimitives.WriteUInt32LittleEndian(p.AsSpan(6), length);
        return p;
    }

    private async Task ReadEraseStatusAsync(List<Block> blocks, byte storage, CancellationToken ct, byte role = 0)
    {
        int perRequest = CompareSpan / BlockSize, index = 0;
        while (index < blocks.Count)
        {
            int count = Math.Min(perRequest, blocks.Count - index);
            uint address = blocks[index].Address;
            var reply = await OkAsync(new RacePacket(Head, RacePacket.Command, RaceId.GetEraseStatus,
                    AddressAndLength(storage, address, (uint)(count * BlockSize), role)), RacePacket.Indication, ct, minPayload: 13,
                match: p => p.Payload.Length >= 7 && p.Payload[2] == role && BinaryPrimitives.ReadUInt32LittleEndian(p.Payload.AsSpan(3)) == address).ConfigureAwait(false);
            int bitBytes = BinaryPrimitives.ReadUInt16LittleEndian(reply.Payload.AsSpan(11));
            if (reply.Payload.Length < 13 + bitBytes || bitBytes * 8 < count)
                throw new InvalidDataException("The headset sent an incomplete erase-status map.");
            for (int i = 0; i < count; i++)
                blocks[index + i].Erased = (reply.Payload[13 + i / 8] & (0x80 >> (i % 8))) != 0;
            index += count;
        }
    }

    private enum Resume { None, SkipErase, Complete }

    private async Task<Resume> CompareAsync(List<Block> blocks, byte storage, CancellationToken ct, byte role = 0)
    {
        int last = -1;
        for (int i = 0; i < blocks.Count && !blocks[i].Erased; i++) last = i;
        if (last < 0) return Resume.SkipErase;

        var requests = new List<(uint Address, List<Block> Blocks)> { (blocks[last].Address, [blocks[last]]) };
        int perGroup = CompareSpan / BlockSize;
        for (int start = 0; start < last; start += perGroup)
            requests.Add((blocks[start].Address, blocks.GetRange(start, Math.Min(perGroup, last - start))));

        bool allMatch = true;
        int done = 0;
        foreach (var (address, group) in requests)
        {
            uint length = (uint)group.Sum(b => b.Data.Length);
            var reply = await OkAsync(new RacePacket(Head, RacePacket.Command, RaceId.GetSha256,
                    AddressAndLength(storage, address, length, role)), RacePacket.Indication, ct, minPayload: 43,
                match: p => p.Payload.Length >= 7 && p.Payload[2] == role && BinaryPrimitives.ReadUInt32LittleEndian(p.Payload.AsSpan(3)) == address).ConfigureAwait(false);
            var expected = SHA256.HashData(group.SelectMany(b => b.Data).ToArray());
            if (reply.Payload.AsSpan(11, 32).SequenceEqual(expected))
                foreach (var b in group) b.NeedsProgram = false;
            else allMatch = false;
            Report($"Comparing with the headset: {++done} / {requests.Count}", 2);
        }
        if (!allMatch) return Resume.None;
        return last == blocks.Count - 1 ? Resume.Complete : Resume.SkipErase;
    }

    private Task WriteStateAsync(ushort state, CancellationToken ct) =>
        OkAsync(Cmd(RaceId.FotaWriteState, (byte)state, (byte)(state >> 8)), RacePacket.Response, ct);

    private async Task EraseAsync(List<Block> blocks, byte storage, CancellationToken ct)
    {
        var todo = blocks.Where(b => b.NeedsProgram && !b.Erased).ToList();
        var commands = todo.Select(block =>
        {
            var p = new byte[9];
            p[0] = storage;
            BinaryPrimitives.WriteUInt32LittleEndian(p.AsSpan(1), BlockSize);
            BinaryPrimitives.WriteUInt32LittleEndian(p.AsSpan(5), block.Address);
            return (new RacePacket(RacePacket.HeadFota, RacePacket.Command, RaceId.Erase, p), block.Address);
        }).ToList();
        await WindowAsync(commands, RacePacket.Indication,
            (r, address) => r.Payload.Length >= 10 && BinaryPrimitives.ReadUInt32LittleEndian(r.Payload.AsSpan(6)) == address,
            done => Report($"Erasing: {done} / {todo.Count}", 3 + 12 * done / Math.Max(1, todo.Count)), ct).ConfigureAwait(false);
        foreach (var block in todo) block.Erased = true;
    }

    private async Task ProgramAsync(List<Block> blocks, byte storage, CancellationToken ct, int fromPct = 15, int spanPct = 83)
    {
        const int entry = 1 + 4 + PageSize;
        var pages = new List<(uint Address, byte[] Entry)>();
        foreach (var block in blocks.Where(b => b.NeedsProgram))
            for (int offset = 0; offset < block.Data.Length; offset += PageSize)
            {
                var p = new byte[entry];
                var page = p.AsSpan(5);
                page.Fill(0xFF);
                block.Data.AsSpan(offset, Math.Min(PageSize, block.Data.Length - offset)).CopyTo(page);
                if (page.IndexOfAnyExcept((byte)0xFF) < 0) continue;
                uint address = block.Address + (uint)offset;
                p[0] = RaceCrc8.Compute(page);
                BinaryPrimitives.WriteUInt32LittleEndian(p.AsSpan(1), address);
                pages.Add((address, p));
            }
        var commands = pages.Chunk(PagesPerCommand).Select(group => (new RacePacket(RacePacket.HeadFota, RacePacket.Command, RaceId.Program,
            [storage, (byte)group.Length, .. group.SelectMany(g => g.Entry)]), group[0].Address)).ToList();
        await WindowAsync(commands, RacePacket.Response, (r, address) =>
            {
                for (int i = 0; r.Payload.Length >= 3 && i < r.Payload[2] && 7 + 4 * i <= r.Payload.Length; i++)
                    if (BinaryPrimitives.ReadUInt32LittleEndian(r.Payload.AsSpan(3 + 4 * i)) == address) return true;
                return false;
            },
            done => Report($"Sending firmware: {done * 100L / Math.Max(1, commands.Count)}%", fromPct + (int)((long)spanPct * done / Math.Max(1, commands.Count))), ct).ConfigureAwait(false);
    }

    private async Task WindowAsync(IReadOnlyList<(RacePacket Command, uint Address)> commands, byte replyType,
        Func<RacePacket, uint, bool> answers, Action<int> progress, CancellationToken ct)
    {
        int window = background && chip != AirohaChip.Mt2855 ? 3 : 4;
        for (int start = 0; start < commands.Count; start += window)
        {
            ct.ThrowIfCancellationRequested();
            var pending = commands.Skip(start).Take(window).ToList();
            ushort id = pending[0].Command.Id;
            for (int attempt = 1; pending.Count > 0; attempt++)
            {
                if (attempt > 3) throw new TimeoutException($"The headset did not confirm update command 0x{id:X4} at 0x{pending[0].Address:X8}.");
                var waits = pending.Select(c => link.WaitAsync(p => p.Id == id && p.Type == replyType && answers(p, c.Address), ReplyTimeout, ct)).ToList();
                if (background) await link.SendAsync(pending.Select(c => c.Command).ToList(), ct).ConfigureAwait(false);
                else foreach (var c in pending) await link.SendAsync(c.Command, ct).ConfigureAwait(false);

                var still = new List<(RacePacket, uint)>();
                for (int i = 0; i < waits.Count; i++)
                {
                    try { if ((await waits[i].ConfigureAwait(false)).Status != 0) still.Add(pending[i]); }
                    catch (TimeoutException) { still.Add(pending[i]); }
                }
                pending = still;
            }
            progress(Math.Min(start + window, commands.Count));
            if (background && BackgroundPause > TimeSpan.Zero) await Task.Delay(BackgroundPause, ct).ConfigureAwait(false);
        }
    }

    private static string FailText(string what) => $"The headset {what}";

    private async Task<RacePacket> OkAsync(RacePacket command, byte replyType, CancellationToken ct, string? failure = null,
        int minPayload = 1, Func<RacePacket, bool>? match = null)
    {
        var reply = await link.RequestAsync(command, replyType, ReplyTimeout, ct, match).ConfigureAwait(false);
        if (reply.Status != 0)
            throw new InvalidOperationException($"{failure ?? $"The headset refused update command 0x{command.Id:X4}"} (status 0x{reply.Status:X2}).");
        if (reply.Payload.Length < minPayload)
            throw new InvalidDataException($"The headset's answer to update command 0x{command.Id:X4} is too short.");
        return reply;
    }

    private int _reported;

    private void Report(string text, int percent) => Progress?.Invoke(text, _reported = Math.Max(_reported, Math.Clamp(percent, 0, 100)));
}
