using System.IO;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.Rfcomm;
using Windows.Devices.Enumeration;
using Windows.Networking.Sockets;

namespace SCFlow.App.Bluetooth;

public sealed record PairedDevice(string Id, string Name, ulong Address, bool IsConnected)
{
    public string AddressText => string.Join(':', BitConverter.GetBytes(Address).Take(6).Reverse().Select(b => b.ToString("X2")));
    public override string ToString() => Name;
}

public sealed record RfcommConnection(StreamSocket Socket, Stream Stream, Guid ServiceUuid) : IHeadsetLink
{
    public string Transport => "Bluetooth Classic";
    public void Dispose() { Stream.Dispose(); Socket.Dispose(); }
}

public static class RfcommConnector
{
    public static readonly Guid MdrServiceV2 = Guid.Parse("956C7B26-D49A-4BA8-B03F-B17D393CB6E2");
    public static readonly Guid MdrServiceV1 = Guid.Parse("96CC203E-5068-46AD-B32D-E316F5E069BA");

    public static IReadOnlyList<Guid> ServiceOrder { get; set; } = [MdrServiceV2, MdrServiceV1];

    public static async Task<IReadOnlyList<PairedDevice>> GetPairedDevicesAsync()
    {
        var selector = BluetoothDevice.GetDeviceSelectorFromPairingState(true);
        var infos = await DeviceInformation.FindAllAsync(selector);
        var result = new List<PairedDevice>();
        foreach (var info in infos)
        {
            try
            {
                using var dev = await BluetoothDevice.FromIdAsync(info.Id);
                if (dev == null) continue;
                result.Add(new PairedDevice(info.Id, dev.Name, dev.BluetoothAddress,
                    dev.ConnectionStatus == BluetoothConnectionStatus.Connected));
            }
            catch { }
        }
        return result
            .OrderByDescending(d => d.IsConnected)
            .ThenByDescending(d => LooksLikeSony(d.Name))
            .ThenBy(d => d.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    public static bool LooksLikeSony(string name) =>
        name.StartsWith("WH-", StringComparison.OrdinalIgnoreCase) ||
        name.StartsWith("WF-", StringComparison.OrdinalIgnoreCase) ||
        name.StartsWith("WI-", StringComparison.OrdinalIgnoreCase) ||
        name.StartsWith("MDR-", StringComparison.OrdinalIgnoreCase) ||
        name.StartsWith("ULT", StringComparison.OrdinalIgnoreCase) ||
        name.Contains("LinkBuds", StringComparison.OrdinalIgnoreCase) ||
        name.Contains("Sony", StringComparison.OrdinalIgnoreCase);

    public static async Task<RfcommConnection> ConnectAsync(PairedDevice device, Action<string>? log = null,
        CancellationToken ct = default)
    {
        using var bt = await BluetoothDevice.FromIdAsync(device.Id)
            ?? throw new InvalidOperationException($"Could not open {device.Name}.");

        var errors = new List<string>();
        foreach (var uuid in ServiceOrder)
        {
            ct.ThrowIfCancellationRequested();
            RfcommDeviceServicesResult services;
            try
            {
                services = await bt.GetRfcommServicesForIdAsync(RfcommServiceId.FromUuid(uuid), BluetoothCacheMode.Uncached);
                if (services.Services.Count == 0)
                    services = await bt.GetRfcommServicesForIdAsync(RfcommServiceId.FromUuid(uuid), BluetoothCacheMode.Cached);
            }
            catch (Exception ex)
            {
                errors.Add($"{uuid}: {ex.Message}");
                continue;
            }
            log?.Invoke($"Service {uuid}: {services.Error}, {services.Services.Count} found");
            if (services.Services.Count == 0) { errors.Add($"{uuid}: not offered ({services.Error})"); continue; }

            var svc = services.Services[0];
            var socket = new StreamSocket();
            try
            {
                await socket.ConnectAsync(svc.ConnectionHostName, svc.ConnectionServiceName,
                    SocketProtectionLevel.BluetoothEncryptionAllowNullAuthentication).AsTask(ct);
                var stream = new DuplexSocketStream(socket);
                log?.Invoke($"Connected over RFCOMM service {uuid}");
                return new RfcommConnection(socket, stream, uuid);
            }
            catch (Exception ex)
            {
                socket.Dispose();
                errors.Add($"{uuid}: {ex.Message}");
            }
        }
        throw new InvalidOperationException(
            $"{device.Name} does not expose Sony's control service. Make sure it is powered on, paired, and not " +
            $"connected to the Sony app on a phone.\n" + string.Join("\n", errors));
    }

    public static async Task<Stream> OpenServiceAsync(PairedDevice device, Guid service, CancellationToken ct = default)
    {
        using var bt = await BluetoothDevice.FromIdAsync(device.Id) ?? throw new InvalidOperationException($"Could not open {device.Name}.");
        var services = await bt.GetRfcommServicesForIdAsync(RfcommServiceId.FromUuid(service), BluetoothCacheMode.Uncached);
        if (services.Services.Count == 0)
            services = await bt.GetRfcommServicesForIdAsync(RfcommServiceId.FromUuid(service), BluetoothCacheMode.Cached);
        if (services.Services.Count == 0) throw new IOException($"{device.Name} does not offer service {service} ({services.Error}).");
        var svc = services.Services[0];
        var socket = new StreamSocket();
        try
        {
            await socket.ConnectAsync(svc.ConnectionHostName, svc.ConnectionServiceName,
                SocketProtectionLevel.BluetoothEncryptionAllowNullAuthentication).AsTask(ct);
            return new DuplexSocketStream(socket, ownsSocket: true);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    private sealed class DuplexSocketStream(StreamSocket socket, bool ownsSocket = false) : Stream
    {
        private readonly Stream _in = socket.InputStream.AsStreamForRead(0);
        private readonly Stream _out = socket.OutputStream.AsStreamForWrite(0);
        public override bool CanRead => true; public override bool CanWrite => true; public override bool CanSeek => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() => _out.Flush();
        public override Task FlushAsync(CancellationToken ct) => _out.FlushAsync(ct);
        public override int Read(byte[] b, int o, int c) => _in.Read(b, o, c);
        public override ValueTask<int> ReadAsync(Memory<byte> m, CancellationToken ct = default) => _in.ReadAsync(m, ct);
        public override void Write(byte[] b, int o, int c) => _out.Write(b, o, c);
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> m, CancellationToken ct = default) => _out.WriteAsync(m, ct);
        public override long Seek(long o, SeekOrigin s) => throw new NotSupportedException();
        public override void SetLength(long v) => throw new NotSupportedException();
        protected override void Dispose(bool disposing)
        {
            if (disposing) { _in.Dispose(); _out.Dispose(); if (ownsSocket) socket.Dispose(); }
            base.Dispose(disposing);
        }
    }
}
