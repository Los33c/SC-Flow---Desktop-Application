using System.Threading.Channels;

namespace SCFlow.Protocol.Transport;

public sealed record MdrMessage(DataType Type, byte[] Payload)
{
    public byte Command => Payload.Length > 0 ? Payload[0] : (byte)0xFF;
    public override string ToString() => $"{Type} {Convert.ToHexString(Payload)}";
}

public sealed class MdrSession : IAsyncDisposable
{
    public static readonly TimeSpan AckTimeout = TimeSpan.FromMilliseconds(750);
    public const int MaxResends = 10;

    private readonly Stream _stream;
    private readonly SemaphoreSlim _sendLock = new(1, 1);
    private readonly SemaphoreSlim _writeLock = new(1, 1);
    private readonly CancellationTokenSource _cts = new();
    private readonly MdrFrameReader _reader = new();
    private readonly List<(Func<MdrMessage, bool> Match, TaskCompletionSource<MdrMessage> Tcs)> _waiters = new();
    private readonly Channel<MdrMessage> _inbound = Channel.CreateUnbounded<MdrMessage>(new() { SingleReader = true });
    private Task? _readLoop, _dispatchLoop;
    private TaskCompletionSource<byte>? _pendingAck;
    private byte _sendSeq;
    private int _lastRecvSeq = -1;

    public MdrSession(Stream stream) => _stream = stream;

    public event Action<MdrMessage>? MessageReceived;
    public event Action<bool, MdrFrame>? FrameTraced;
    public event Action<Exception?>? Disconnected;

    public void Start()
    {
        _readLoop = Task.Run(ReadLoopAsync);
        _dispatchLoop = Task.Run(DispatchLoopAsync);
    }

    public async Task SendAsync(DataType type, byte[] payload, CancellationToken ct = default)
    {
        await _sendLock.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (!type.AckRequired())
            {
                await WriteFrameAsync(type, _sendSeq, payload, ct).ConfigureAwait(false);
                return;
            }
            for (int attempt = 0; attempt <= MaxResends; attempt++)
            {
                var tcs = new TaskCompletionSource<byte>(TaskCreationOptions.RunContinuationsAsynchronously);
                Volatile.Write(ref _pendingAck, tcs);
                await WriteFrameAsync(type, _sendSeq, payload, ct).ConfigureAwait(false);
                var done = await Task.WhenAny(tcs.Task, Task.Delay(AckTimeout, ct)).ConfigureAwait(false);
                if (done == tcs.Task)
                {
                    _sendSeq = tcs.Task.Result;
                    return;
                }
                ct.ThrowIfCancellationRequested();
            }
            throw new TimeoutException($"Device did not acknowledge message {Convert.ToHexString(payload)}");
        }
        finally
        {
            Volatile.Write(ref _pendingAck, null);
            _sendLock.Release();
        }
    }

    public async Task<MdrMessage> RequestAsync(DataType type, byte[] payload, Func<MdrMessage, bool> match,
        TimeSpan? timeout = null, CancellationToken ct = default)
    {
        var tcs = new TaskCompletionSource<MdrMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        var entry = (match, tcs);
        lock (_waiters) _waiters.Add(entry);
        try
        {
            await SendAsync(type, payload, ct).ConfigureAwait(false);
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            timeoutCts.CancelAfter(timeout ?? TimeSpan.FromSeconds(5));
            return await tcs.Task.WaitAsync(timeoutCts.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new TimeoutException($"No reply to {Convert.ToHexString(payload)}");
        }
        finally
        {
            lock (_waiters) _waiters.Remove(entry);
        }
    }

    private async Task WriteFrameAsync(DataType type, byte seq, byte[] payload, CancellationToken ct)
    {
        var bytes = MdrFrameCodec.Encode(type, seq, payload);
        await _writeLock.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            await _stream.WriteAsync(bytes, ct).ConfigureAwait(false);
            await _stream.FlushAsync(ct).ConfigureAwait(false);
        }
        finally { _writeLock.Release(); }
        FrameTraced?.Invoke(true, new MdrFrame(type, seq, payload));
    }

    private async Task ReadLoopAsync()
    {
        var buffer = new byte[4096];
        Exception? error = null;
        try
        {
            while (!_cts.IsCancellationRequested)
            {
                int n = await _stream.ReadAsync(buffer, _cts.Token).ConfigureAwait(false);
                if (n == 0) break;
                foreach (var frame in _reader.Feed(buffer.AsMemory(0, n)))
                    await OnFrameAsync(frame).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { error = ex; }
        _inbound.Writer.TryComplete();
        if (!_cts.IsCancellationRequested) Disconnected?.Invoke(error);
    }

    private async Task OnFrameAsync(MdrFrame frame)
    {
        FrameTraced?.Invoke(false, frame);
        if (frame.Type == DataType.Ack)
        {
            var pending = Volatile.Read(ref _pendingAck);
            if (pending != null && frame.Sequence != _sendSeq) pending.TrySetResult(frame.Sequence);
            return;
        }
        if (frame.Type.AckRequired())
        {
            await WriteFrameAsync(DataType.Ack, (byte)(1 - frame.Sequence), Array.Empty<byte>(), _cts.Token).ConfigureAwait(false);
            bool alwaysAccept = frame.Payload.Length > 0 &&
                ((frame.Type == DataType.DataMdr && frame.Payload[0] == 0x01) ||
                 (frame.Type == DataType.DataMdrNo2 && frame.Payload[0] == 0x07));
            if (_lastRecvSeq == frame.Sequence && !alwaysAccept) return;
            _lastRecvSeq = frame.Sequence;
        }
        _inbound.Writer.TryWrite(new MdrMessage(frame.Type, frame.Payload));
    }

    private async Task DispatchLoopAsync()
    {
        await foreach (var msg in _inbound.Reader.ReadAllAsync().ConfigureAwait(false))
        {
            lock (_waiters)
            {
                foreach (var w in _waiters)
                    if (!w.Tcs.Task.IsCompleted && w.Match(msg)) { w.Tcs.TrySetResult(msg); break; }
            }
            try { MessageReceived?.Invoke(msg); } catch { }
        }
    }

    public async ValueTask DisposeAsync()
    {
        _cts.Cancel();
        try { _stream.Dispose(); } catch { }
        if (_readLoop != null) try { await _readLoop.ConfigureAwait(false); } catch { }
        if (_dispatchLoop != null) try { await _dispatchLoop.ConfigureAwait(false); } catch { }
    }
}
