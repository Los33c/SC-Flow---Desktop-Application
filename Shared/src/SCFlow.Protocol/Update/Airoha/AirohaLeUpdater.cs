using System.Runtime.ExceptionServices;

namespace SCFlow.Protocol.Update.Airoha;

public sealed class AirohaLeUpdater(IReadOnlyList<RaceLink> links, bool background)
{
    public const byte RoleAgent = 0x40, RolePartner = 0x20;

    public event Action<string, int>? Progress;

    private AirohaUpdater? _agent, _partner;
    private RaceLink? _agentLink, _partnerLink;
    public AirohaChip Chip { get; private set; }

    public async Task<AirohaChip> IdentifyAsync(CancellationToken ct)
    {
        if (links.Count is < 1 or > 2) throw new InvalidOperationException($"Found {links.Count} Bluetooth LE update links; one or two are expected.");
        for (int i = 0; i < links.Count; i++)
        {
            var chip = AirohaUpdater.ChipFromName(await new AirohaUpdater(links[i]).ReadChipNameAsync(ct).ConfigureAwait(false));
            if (chip is not (AirohaChip.Mt2822 or AirohaChip.Mt2833 or AirohaChip.Mt2855))
                throw new NotSupportedException($"The {AirohaUpdater.FamilyName(chip)} chip family has no Bluetooth LE update.");
            if (i > 0 && chip != Chip) throw new InvalidOperationException("The two Bluetooth LE links lead to different kinds of headset.");
            Chip = chip;
            var reply = await links[i].RequestAsync(new RacePacket(RacePacket.HeadPlain, RacePacket.Command, RaceId.GetDeviceRole, []),
                RacePacket.Response, AirohaUpdater.ReplyTimeout, ct).ConfigureAwait(false);
            byte role = reply.Payload.Length >= 2 ? reply.Payload[1] : (byte)0;
            if (role == RolePartner) _partnerLink = links[i]; else _agentLink = links[i];
        }
        if (_agentLink == null || (links.Count == 2 && _partnerLink == null))
            throw new InvalidOperationException(links.Count == 1
                ? "Only the secondary earbud could be reached over Bluetooth LE."
                : "The two Bluetooth LE links are not the two halves of one pair.");
        return Chip;
    }

    public async Task TransferAsync(byte[] image, CancellationToken ct)
    {
        if (_agentLink == null) await IdentifyAsync(ct).ConfigureAwait(false);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var agentStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int waiting = links.Count, agentPct = 0, partnerPct = 0;
        bool pair = links.Count == 2;

        Task Ready(CancellationToken c)
        {
            if (Interlocked.Decrement(ref waiting) == 0) ready.TrySetResult();
            return ready.Task.WaitAsync(c);
        }
        void Report(string text) => Progress?.Invoke(text,
            pair ? (Volatile.Read(ref agentPct) + Volatile.Read(ref partnerPct)) / 2 : Volatile.Read(ref agentPct));

        _agent = new AirohaUpdater(_agentLink!, background, Chip)
        {
            Le = pair ? AirohaUpdater.LeRole.Agent : AirohaUpdater.LeRole.Single,
            BeforeStart = Ready,
            Started = () => agentStarted.TrySetResult(),
        };
        _agent.Progress += (text, pct) => { Volatile.Write(ref agentPct, pct); Report(text); };
        if (pair)
        {
            _partner = new AirohaUpdater(_partnerLink!, background, Chip)
            {
                Le = AirohaUpdater.LeRole.Partner,
                BeforeStart = async c =>
                {
                    await Ready(c).ConfigureAwait(false);
                    await agentStarted.Task.WaitAsync(c).ConfigureAwait(false);
                },
            };
            _partner.Progress += (text, pct) => { Volatile.Write(ref partnerPct, pct); Report(text); };
        }

        var agentRun = _agent.TransferAsync(image, stop.Token);
        var left = new List<Task> { agentRun };
        if (_partner != null) left.Add(_partner.TransferAsync(image, stop.Token));
        Exception? first = null;
        while (left.Count > 0)
        {
            var done = await Task.WhenAny(left).ConfigureAwait(false);
            left.Remove(done);
            try { await done.ConfigureAwait(false); }
            catch (Exception ex) { first ??= ex; stop.Cancel(); }
        }
        try
        {
            if (first != null) ExceptionDispatchInfo.Throw(first);
            if (pair) await _agent.ConfirmBothAsync(ct).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            if (agentRun.IsCompletedSuccessfully)
                await _agent.AbandonAsync(ex is OperationCanceledException ? (byte)0 : ex is TimeoutException ? (byte)2 : (byte)1).ConfigureAwait(false);
            throw;
        }
        Progress?.Invoke(pair ? "Transfer complete on both earbuds." : "Transfer complete.", 100);
    }

    public async Task CommitAsync(CancellationToken ct)
    {
        if (_agent == null) throw new InvalidOperationException("There is nothing to install yet.");
        if (_partner != null) await _partner.StopKeepAliveAsync().ConfigureAwait(false);
        await _agent.CommitAsync(ct).ConfigureAwait(false);
    }

    public async Task CloseAsync()
    {
        if (_agent != null) await _agent.CloseAsync().ConfigureAwait(false);
        if (_partner != null) await _partner.CloseAsync().ConfigureAwait(false);
        foreach (var link in links) { try { await link.DisposeAsync().ConfigureAwait(false); } catch (Exception) { } }
    }
}
