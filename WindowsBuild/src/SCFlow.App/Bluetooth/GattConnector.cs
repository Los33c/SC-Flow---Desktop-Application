using System.IO;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Threading.Channels;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Devices.Enumeration;

namespace SCFlow.App.Bluetooth;

public interface IHeadsetLink : IDisposable
{
    Stream Stream { get; }
    Guid ServiceUuid { get; }
    string Transport { get; }
}

public static class GattConnector
{
    private static readonly Guid Service = Guid.Parse("5b833e20-6bc7-4802-8e9a-723ceca4bd8f");
    private static readonly Guid ToAccessory = Guid.Parse("5b833c60-6bc7-4802-8e9a-723ceca4bd8f");
    private static readonly Guid FromAccessory = Guid.Parse("5b833c61-6bc7-4802-8e9a-723ceca4bd8f");
    private static readonly Guid WritableLength = Guid.Parse("5b833c91-6bc7-4802-8e9a-723ceca4bd8f");
    private static readonly Guid DetermineMtu = Guid.Parse("5b833c93-6bc7-4802-8e9a-723ceca4bd8f");
    private const int DefaultChunk = 17;

    public static async Task<IHeadsetLink> ConnectAsync(PairedDevice device, Action<string>? log = null, CancellationToken ct = default)
    {
        var le = await BluetoothLEDevice.FromBluetoothAddressAsync(device.Address).AsTask(ct)
                 ?? throw new InvalidOperationException($"{device.Name} was not found over Bluetooth LE.");
        GattDeviceService? service = null;
        try
        {
            var services = await le.GetGattServicesForUuidAsync(Service, BluetoothCacheMode.Uncached).AsTask(ct);
            if (services.Status != GattCommunicationStatus.Success || services.Services.Count == 0)
                throw new InvalidOperationException($"{device.Name} does not offer Sony's LE control service ({services.Status}).");
            service = services.Services[0];

            var to = await FindAsync(service, ToAccessory, ct) ?? throw new InvalidOperationException("LE control service has no write characteristic.");
            var from = await FindAsync(service, FromAccessory, ct) ?? throw new InvalidOperationException("LE control service has no notify characteristic.");

            if (await FindAsync(service, DetermineMtu, ct) is { } mtu && mtu.CharacteristicProperties.HasFlag(GattCharacteristicProperties.Notify))
            {
                var determined = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                void OnMtu(GattCharacteristic c, GattValueChangedEventArgs e) { if (e.CharacteristicValue.ToArray() is [0x01, ..]) determined.TrySetResult(); }
                mtu.ValueChanged += OnMtu;
                if (await SetNotifyAsync(mtu, true, ct))
                {
                    await Task.WhenAny(determined.Task, Task.Delay(5000, ct));
                    await SetNotifyAsync(mtu, false, ct);
                }
                mtu.ValueChanged -= OnMtu;
            }

            int chunk = DefaultChunk;
            if (await FindAsync(service, WritableLength, ct) is { } length)
            {
                var read = await length.ReadValueAsync(BluetoothCacheMode.Uncached).AsTask(ct);
                if (read.Status == GattCommunicationStatus.Success && read.Value.ToArray() is [var hi, var lo] && (hi << 8 | lo) is >= 17 and <= 509)
                    chunk = hi << 8 | lo;
            }
            log?.Invoke($"Bluetooth LE control service: {chunk} bytes per write");

            var stream = new GattStream(to, from, chunk);
            if (!await SetNotifyAsync(from, true, ct)) { stream.Dispose(); throw new IOException("Could not subscribe to the headset's LE control characteristic."); }
            log?.Invoke("Connected over Bluetooth LE (experimental)");
            return new GattConnection(le, service, stream);
        }
        catch
        {
            service?.Dispose();
            le.Dispose();
            throw;
        }
    }

    private static readonly Guid UpdateService = Guid.Parse("dc405470-a351-4a59-97d8-2e2e3b207fbb");
    private static readonly Guid UpdateTx = Guid.Parse("bfd869fa-a3f2-4c2f-bcff-3eb1ec80cead");
    private static readonly Guid UpdateRx = Guid.Parse("2a6b6575-faf6-418c-923f-ccd63a56d955");

    public static async Task<IReadOnlyList<Stream>> OpenUpdateChannelsAsync(PairedDevice device, bool pair, Action<string>? log = null, CancellationToken ct = default)
    {
        var streams = new List<Stream>();
        var seen = new HashSet<ulong>();
        string last = "no Bluetooth LE device found";
        async Task TryAsync(BluetoothLEDevice? le)
        {
            if (le == null) return;
            if (!seen.Add(le.BluetoothAddress)) { le.Dispose(); return; }
            try { streams.Add(await OpenUpdateChannelAsync(le, log, ct)); }
            catch (Exception ex) when (ex is not OperationCanceledException) { last = ex.Message; }
        }
        try
        {
            await TryAsync(await BluetoothLEDevice.FromBluetoothAddressAsync(device.Address).AsTask(ct));
            if (streams.Count < (pair ? 2 : 1))
            {
                var paired = await DeviceInformation.FindAllAsync(BluetoothLEDevice.GetDeviceSelectorFromPairingState(true)).AsTask(ct);
                foreach (var info in paired.Where(i => PlainName(i.Name) == PlainName(device.Name)))
                    await TryAsync(await BluetoothLEDevice.FromIdAsync(info.Id).AsTask(ct));
            }
        }
        catch
        {
            foreach (var s in streams) s.Dispose();
            throw;
        }
        return streams.Count > 0 ? streams : throw new IOException($"The update channel is not available over Bluetooth LE ({last.TrimEnd('.')}).");
    }

    private static string PlainName(string name) =>
        (name.StartsWith("LE_", StringComparison.OrdinalIgnoreCase) || name.StartsWith("LE-", StringComparison.OrdinalIgnoreCase) ? name[3..] : name).Trim().ToUpperInvariant();

    private static async Task<Stream> OpenUpdateChannelAsync(BluetoothLEDevice le, Action<string>? log, CancellationToken ct)
    {
        GattDeviceService? service = null;
        GattSession? session = null;
        GattStream? stream = null;
        try
        {
            var services = await le.GetGattServicesForUuidAsync(UpdateService, BluetoothCacheMode.Uncached).AsTask(ct);
            if (services.Status != GattCommunicationStatus.Success || services.Services.Count == 0)
                throw new IOException($"{le.Name} does not offer the update service ({services.Status})");
            service = services.Services[0];
            var tx = await FindAsync(service, UpdateTx, ct) ?? throw new IOException("the update service has no write characteristic");
            var rx = await FindAsync(service, UpdateRx, ct) ?? throw new IOException("the update service has no notify characteristic");
            session = await GattSession.FromDeviceIdAsync(le.BluetoothDeviceId).AsTask(ct);
            session.MaintainConnection = true;
            int chunk = Math.Clamp(session.MaxPduSize - 3, 20, 514);
            stream = new GattStream(tx, rx, chunk);
            var (s, g, st) = (service, session, stream);
            void OnStatus(BluetoothLEDevice d, object _) { if (d.ConnectionStatus == BluetoothConnectionStatus.Disconnected) st.Complete(); }
            stream.OnClosed = () => { le.ConnectionStatusChanged -= OnStatus; g.Dispose(); s.Dispose(); le.Dispose(); };
            le.ConnectionStatusChanged += OnStatus;
            if (!await SetNotifyAsync(rx, true, ct)) throw new IOException("could not subscribe to the update characteristic");
            log?.Invoke($"Update channel over Bluetooth LE: {le.Name}, {chunk} bytes per write");
            return stream;
        }
        catch
        {
            if (stream != null) stream.Dispose();
            else { session?.Dispose(); service?.Dispose(); le.Dispose(); }
            throw;
        }
    }

    private static async Task<GattCharacteristic?> FindAsync(GattDeviceService service, Guid uuid, CancellationToken ct)
    {
        var result = await service.GetCharacteristicsForUuidAsync(uuid, BluetoothCacheMode.Uncached).AsTask(ct);
        return result.Status == GattCommunicationStatus.Success && result.Characteristics.Count > 0 ? result.Characteristics[0] : null;
    }

    private static async Task<bool> SetNotifyAsync(GattCharacteristic c, bool on, CancellationToken ct)
    {
        try
        {
            var value = on ? GattClientCharacteristicConfigurationDescriptorValue.Notify : GattClientCharacteristicConfigurationDescriptorValue.None;
            return await c.WriteClientCharacteristicConfigurationDescriptorAsync(value).AsTask(ct) == GattCommunicationStatus.Success;
        }
        catch (Exception ex) when (ex is not OperationCanceledException) { return false; }
    }

    private sealed record GattConnection(BluetoothLEDevice Device, GattDeviceService Service, GattStream Gatt) : IHeadsetLink
    {
        public Stream Stream => Gatt;
        public Guid ServiceUuid => RfcommConnector.MdrServiceV2;
        public string Transport => "Bluetooth LE";
        public void Dispose() { Gatt.Dispose(); Service.Dispose(); Device.Dispose(); }
    }

    private sealed class GattStream : Stream
    {
        private readonly GattCharacteristic _to, _from;
        private readonly int _chunk;
        private readonly GattWriteOption _writeOption;
        private readonly Channel<byte[]> _incoming = Channel.CreateUnbounded<byte[]>();
        private byte[] _pending = [];
        private int _pendingOffset;

        public Action? OnClosed;
        public void Complete() => _incoming.Writer.TryComplete();

        public GattStream(GattCharacteristic to, GattCharacteristic from, int chunk)
        {
            _to = to; _from = from; _chunk = chunk;
            _writeOption = to.CharacteristicProperties.HasFlag(GattCharacteristicProperties.WriteWithoutResponse)
                ? GattWriteOption.WriteWithoutResponse : GattWriteOption.WriteWithResponse;
            _from.ValueChanged += OnValue;
        }

        private void OnValue(GattCharacteristic c, GattValueChangedEventArgs e) => _incoming.Writer.TryWrite(e.CharacteristicValue.ToArray());

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default)
        {
            if (_pendingOffset >= _pending.Length)
            {
                try { _pending = await _incoming.Reader.ReadAsync(ct).ConfigureAwait(false); }
                catch (ChannelClosedException) { return 0; }
                _pendingOffset = 0;
            }
            int n = Math.Min(buffer.Length, _pending.Length - _pendingOffset);
            _pending.AsMemory(_pendingOffset, n).CopyTo(buffer);
            _pendingOffset += n;
            return n;
        }

        public override async ValueTask WriteAsync(ReadOnlyMemory<byte> data, CancellationToken ct = default)
        {
            for (int offset = 0; offset < data.Length; offset += _chunk)
            {
                var piece = data.Slice(offset, Math.Min(_chunk, data.Length - offset)).ToArray();
                var status = await _to.WriteValueAsync(piece.AsBuffer(), _writeOption).AsTask(ct).ConfigureAwait(false);
                if (status != GattCommunicationStatus.Success) throw new IOException($"Bluetooth LE write failed ({status}).");
            }
        }

        public override Task<int> ReadAsync(byte[] b, int o, int c, CancellationToken ct) => ReadAsync(b.AsMemory(o, c), ct).AsTask();
        public override Task WriteAsync(byte[] b, int o, int c, CancellationToken ct) => WriteAsync(b.AsMemory(o, c), ct).AsTask();
        public override int Read(byte[] b, int o, int c) => ReadAsync(b.AsMemory(o, c)).AsTask().GetAwaiter().GetResult();
        public override void Write(byte[] b, int o, int c) => WriteAsync(b.AsMemory(o, c)).AsTask().GetAwaiter().GetResult();
        public override void Flush() { }
        public override bool CanRead => true; public override bool CanWrite => true; public override bool CanSeek => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override long Seek(long o, SeekOrigin s) => throw new NotSupportedException();
        public override void SetLength(long v) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                _from.ValueChanged -= OnValue;
                _incoming.Writer.TryComplete();
                Interlocked.Exchange(ref OnClosed, null)?.Invoke();
            }
            base.Dispose(disposing);
        }
    }
}
