using System.Collections.Concurrent;
using System.IO.Pipelines;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using SCFlow.Protocol.Device;
using SCFlow.Protocol.Device.V1;
using SCFlow.Protocol.Transport;
using SCFlow.Protocol.Update;
using SCFlow.Protocol.Update.Airoha;
using SCFlow.Protocol.Update.Gaia;

namespace SCFlow.Protocol.Tests;

[Collection("gaia-timing")]
public class V1FirmwareTests
{
    private const BindingFlags Priv = BindingFlags.NonPublic | BindingFlags.Instance;

    private sealed class Source(byte[] info, byte[] file) : IFirmwareSource
    {
        public Task<byte[]> GetInfoFileAsync(string c, string s, CancellationToken ct) => Task.FromResult(info);
        public Task<byte[]> DownloadAsync(string uri, IProgress<double>? p, CancellationToken ct) => Task.FromResult(file);
    }

    private sealed class Duplex(Stream read, Stream write) : Stream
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

    private sealed class FakeV1(byte method)
    {
        public readonly ConcurrentQueue<string> Received = new();

        public IEnumerable<byte[]> React(byte[] p)
        {
            Received.Enqueue(Convert.ToHexString(p));
            static byte[] S(byte type, string s) => [0x37, type, (byte)s.Length, .. Encoding.ASCII.GetBytes(s)];
            if (p is [0x36, var type])
                yield return type switch
                {
                    0x02 => S(type, FirmwareCatalogTests.Cat), 0x03 => S(type, FirmwareCatalogTests.Svc), 0x04 => S(type, "US"), 0x06 => S(type, "1234"),
                    0x08 => [0x37, type, 30], 0x09 => [0x37, type, method], 0x0A => [0x37, type, 10], _ => [0x37, type, 0],
                };
        }
    }

    private static async Task<(V1Headset H, FakeV1 Mdr, CancellationTokenSource Cts)> Start(byte method, byte[] image, int battery = 80, bool pair = false,
        uint protocol = 0x5000, string model = "WH-TEST")
    {
        var a = new Pipe(); var b = new Pipe();
        var cts = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var fake = new FakeV1(method);
        var device = new Duplex(b.Reader.AsStream(), a.Writer.AsStream());
        _ = Task.Run(async () =>
        {
            var reader = new MdrFrameReader();
            var buf = new byte[4096];
            byte seq = 0;
            try
            {
                while (!cts.IsCancellationRequested)
                {
                    int n = await device.ReadAsync(buf, cts.Token);
                    if (n == 0) return;
                    foreach (var f in reader.Feed(buf.AsMemory(0, n)))
                    {
                        if (f.Type == DataType.Ack) { seq = f.Sequence; continue; }
                        await device.WriteAsync(MdrFrameCodec.Encode(DataType.Ack, (byte)(1 - f.Sequence), []), cts.Token);
                        foreach (var reply in fake.React(f.Payload).ToList())
                        {
                            await device.WriteAsync(MdrFrameCodec.Encode(DataType.DataMdr, seq, reply), cts.Token);
                            seq ^= 1;
                        }
                    }
                }
            }
            catch (Exception) { }
        });
        var session = new MdrSession(new Duplex(a.Reader.AsStream(), b.Writer.AsStream()));
        session.Start();
        string mac = Convert.ToHexString(SHA1.HashData(image)).ToLowerInvariant();
        var info = FirmwareCatalogTests.InfoFile(FirmwareCatalogTests.InfoXml("https://dl.example/fw/WH_TEST_200.bin", mac, image.Length));
        var h = new V1Headset(session) { FirmwareSource = new Source(info, image) };
        typeof(Headset).GetProperty(nameof(Headset.Info))!.SetValue(h, new DeviceInfo(ProtocolGeneration.V1, protocol, model, "1.5.0", 0, 0, ""));
        typeof(Headset).GetProperty(nameof(Headset.Battery))!.SetValue(h, pair
            ? new BatteryState(null, new BatteryLevel(battery, false), new BatteryLevel(battery, false), null)
            : new BatteryState(new BatteryLevel(battery, false), null, null, null));
        ((HashSet<byte>)typeof(V1Headset).GetField("_fn", Priv)!.GetValue(h)!).Add(0x30);
        typeof(V1Headset).GetField("FwReopenPause", BindingFlags.NonPublic | BindingFlags.Static)!.SetValue(null, TimeSpan.Zero);
        return (h, fake, cts);
    }

    private static Task Init(V1Headset h) => (Task)typeof(V1Headset).GetMethod("InitFirmwareAsync", Priv)!.Invoke(h, [CancellationToken.None])!;
    private static string Info(V1Headset h, string key) => h.Infos.Single(i => i.Key == key).Text;

    private static byte[] Image(int length = 6 * 4096 + 300)
    {
        var image = new byte[length];
        new Random(31).NextBytes(image);
        return image;
    }

    private static void FastGaia()
    {
        GaiaUpdater.ReplyTimeout = GaiaUpdater.HandshakeTimeout = GaiaUpdater.DataRequestTimeout = TimeSpan.FromSeconds(2);
        GaiaUpdater.InstallTimeout = TimeSpan.FromSeconds(3);
        GaiaUpdater.ReconnectPause = TimeSpan.FromMilliseconds(20);
        GaiaUpdater.AfterReconnectPause = GaiaUpdater.AfterOneSidePause = TimeSpan.Zero;
    }

    [Fact]
    public async Task Qualcomm_headset_is_put_in_update_mode_then_upgraded_over_gaia()
    {
        FastGaia();
        var image = Image();
        var (h, mdr, cts) = await Start(0x11, image);
        var gaia = new FakeGaiaDevice(image);
        var services = new List<Guid>();
        string? noticed = null;
        h.AuxChannelFactory = (service, _) => { services.Add(service); return gaia.Connect(); };
        h.UserNotice = (_, text) => noticed = text;
        try
        {
            await Init(h);
            await h.RunActionAsync(h.Actions.Single(a => a.Key == "fw:check"));
            var install = h.Actions.Single(a => a.Key == "fw:install");
            Assert.Contains("at least 30%", install.ConfirmText);
            Assert.Contains("NOT yet been confirmed on real hardware", install.ConfirmText);

            await h.RunActionAsync(install);

            Assert.Empty(gaia.Violations);
            Assert.True(gaia.Committed);
            Assert.Equal(image, gaia.Stored.ToArray());
            Assert.All(services, s => Assert.Equal(GaiaUpdater.Service, s));
            Assert.Contains("340100", mdr.Received);
            Assert.DoesNotContain("340101", mdr.Received);
            Assert.Contains("is installed", noticed);
        }
        finally { cts.Cancel(); await h.DisposeAsync(); }
    }

    [Fact]
    public async Task A_local_file_is_installed_on_a_v1_headset_without_a_check()
    {
        FastGaia();
        var image = Image();
        var (h, mdr, cts) = await Start(0x11, [1, 2, 3]);
        var gaia = new FakeGaiaDevice(image);
        h.AuxChannelFactory = (_, _) => gaia.Connect();
        try
        {
            await Init(h);
            var target = h.FirmwareTarget!;
            Assert.Equal("WH-TEST", target.Model);
            Assert.Contains("Qualcomm", target.Method);
            Assert.Null(target.CannotInstallReason);

            await h.InstallFirmwareFileAsync(image, "old.bin", "1.0.0");

            Assert.Empty(gaia.Violations);
            Assert.True(gaia.Committed);
            Assert.Equal(image, gaia.Stored.ToArray());
            Assert.Contains("340100", mdr.Received);
        }
        finally { cts.Cancel(); await h.DisposeAsync(); }
    }

    [Fact]
    public async Task Qualcomm_upgrade_that_fails_early_leaves_update_mode_again()
    {
        FastGaia();
        var image = Image();
        var (h, mdr, cts) = await Start(0x11, image);
        var gaia = new FakeGaiaDevice(Image(5000));
        h.AuxChannelFactory = (_, _) => gaia.Connect();
        try
        {
            await Init(h);
            await h.RunActionAsync(h.Actions.Single(a => a.Key == "fw:check"));
            await h.RunActionAsync(h.Actions.Single(a => a.Key == "fw:install"));
            Assert.Contains("keeps its current firmware", Info(h, "fw:progress"));
            Assert.False(gaia.Committed);
            Assert.True(gaia.Aborted);
            await Task.Delay(100);
            Assert.Contains("340101", mdr.Received);
        }
        finally { cts.Cancel(); await h.DisposeAsync(); }
    }

    [Fact]
    public async Task Low_battery_is_refused_before_anything_is_sent_and_qualcomm_pairs_are_updated()
    {
        var image = Image();
        var (low, lowMdr, cts1) = await Start(0x11, image, battery: 20);
        var gaia = new FakeGaiaDevice(image);
        low.AuxChannelFactory = (_, _) => gaia.Connect();
        try
        {
            await Init(low);
            await low.RunActionAsync(low.Actions.Single(a => a.Key == "fw:check"));
            await low.RunActionAsync(low.Actions.Single(a => a.Key == "fw:install"));
            Assert.Contains("at least 30%", Info(low, "fw:progress"));
            Assert.Equal(0, gaia.Connections);
            Assert.DoesNotContain("340100", lowMdr.Received);
        }
        finally { cts1.Cancel(); await low.DisposeAsync(); }

        var (pair, _, cts2) = await Start(0x13, image, pair: true);
        FastGaia();
        var buds = new FakeGaiaPair(image);
        pair.AuxChannelFactory = (_, _) => buds.Connect();
        try
        {
            await Init(pair);
            await pair.RunActionAsync(pair.Actions.Single(a => a.Key == "fw:check"));
            await pair.RunActionAsync(pair.Actions.Single(a => a.Key == "fw:install"));
            Assert.Empty(buds.AllViolations);
            Assert.True(buds.Left.Committed);
            Assert.Equal(image, buds.Right.Stored.ToArray());
            Assert.Contains("is installed", Info(pair, "fw:progress"));
        }
        finally { cts2.Cancel(); await pair.DisposeAsync(); }
    }

    [Theory]
    [InlineData("WH-1000XM2", false)]
    [InlineData("WF-SP700N", true)]
    public async Task Headsets_too_old_to_name_their_method_are_taken_as_qualcomm(string model, bool isPair)
    {
        FastGaia();
        var image = Image();
        var (h, mdr, cts) = await Start(0x00, image, protocol: 0x3000, model: model);
        var single = new FakeGaiaDevice(image);
        var buds = new FakeGaiaPair(image);
        h.AuxChannelFactory = (_, _) => isPair ? buds.Connect() : single.Connect();
        try
        {
            await Init(h);
            Assert.DoesNotContain("3609", mdr.Received);
            await h.InstallFirmwareFileAsync(image, "fw.bin", "2.0.0");
            Assert.Empty(single.Violations);
            Assert.Empty(buds.AllViolations);
            Assert.Equal((!isPair, isPair), (single.Committed, buds.Left.Committed));
        }
        finally { cts.Cancel(); await h.DisposeAsync(); }
    }

    [Fact]
    public async Task Mediatek_v1_pair_is_updated_over_the_airoha_channel()
    {
        AirohaUpdater.ReplyTimeout = TimeSpan.FromMilliseconds(500);
        AirohaUpdater.BackgroundPause = AirohaUpdater.PairPause = TimeSpan.Zero;
        AirohaUpdater.RoleSwitchPause = TimeSpan.FromMilliseconds(20);
        AirohaUpdater.PingInterval = TimeSpan.FromMilliseconds(80);
        var image = Image();
        var (h, mdr, cts) = await Start(0x27, image, pair: true);
        var pair = new FakeAirohaPair(image, 16);
        h.AuxChannelFactory = (service, _) =>
        {
            Assert.Equal(SCFlow.Protocol.Device.V2.V2Headset.AirohaService, service);
            return Task.FromResult(pair.Connect());
        };
        try
        {
            await Init(h);
            await h.RunActionAsync(h.Actions.Single(a => a.Key == "fw:check"));
            await h.RunActionAsync(h.Actions.Single(a => a.Key == "fw:install"));

            Assert.Contains("restarting to install 2.0.0", Info(h, "fw:progress"));
            Assert.Empty(pair.Violations);
            Assert.True(pair.Flash[0].AsSpan(0, image.Length).SequenceEqual(image));
            Assert.True(pair.Flash[1].AsSpan(0, image.Length).SequenceEqual(image));
            Assert.True(pair.Committed);
            Assert.DoesNotContain(pair.Received, p => p.Id == RaceId.FotaActive);
            Assert.Contains("340100", mdr.Received);
        }
        finally { cts.Cancel(); await h.DisposeAsync(); }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Ab1562_v1_headset_or_pair_is_updated_with_its_own_updater(bool pair)
    {
        Ab1562Updater.ReplyTimeout = TimeSpan.FromMilliseconds(500);
        Ab1562Updater.CommitTimeout = TimeSpan.FromSeconds(2);
        Ab1562Updater.ActionPause = TimeSpan.Zero;
        var image = Image();
        var (h, mdr, cts) = await Start(pair ? (byte)0x27 : (byte)0x25, image, pair: pair);
        var device = new FakeAb1562(image, 16, pair);
        h.AuxChannelFactory = (_, _) => Task.FromResult<Stream>(new V2FirmwareFlowTests.ChipNameStream(device.Connect(), "AB1562A"));
        try
        {
            await Init(h);
            await h.RunActionAsync(h.Actions.Single(a => a.Key == "fw:check"));
            await h.RunActionAsync(h.Actions.Single(a => a.Key == "fw:install"));

            Assert.Contains("restarting to install 2.0.0", Info(h, "fw:progress"));
            Assert.Empty(device.Violations);
            Assert.All(device.Buds, bud =>
            {
                Assert.True(bud.Flash.AsSpan(0, image.Length).SequenceEqual(image));
                Assert.True(bud.Committed);
            });
            Assert.Contains("340100", mdr.Received);
        }
        finally { cts.Cancel(); await h.DisposeAsync(); }
    }

    [Fact]
    public async Task Without_an_update_channel_only_the_check_is_offered()
    {
        var image = Image();
        var (h, _, cts) = await Start(0x11, image);
        try
        {
            await Init(h);
            await h.RunActionAsync(h.Actions.Single(a => a.Key == "fw:check"));
            Assert.Equal("Version 2.0.0 is available (installed: 1.5.0)", Info(h, "fw:status"));
            Assert.DoesNotContain(h.Actions, a => a.Key == "fw:install");
            Assert.Contains("Sound Connect", Info(h, "fw:how"));
        }
        finally { cts.Cancel(); await h.DisposeAsync(); }
    }
}
