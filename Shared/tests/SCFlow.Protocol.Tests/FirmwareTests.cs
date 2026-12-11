using System.Collections.Concurrent;
using System.IO.Pipelines;
using SCFlow.Protocol.Update.Airoha;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using SCFlow.Protocol.Device;
using SCFlow.Protocol.Device.V2;
using SCFlow.Protocol.Transport;
using SCFlow.Protocol.Update;
using U = SCFlow.Protocol.Device.V2.V2UpdateCodec;

namespace SCFlow.Protocol.Tests;

public class FirmwareCatalogTests
{
    internal const string Cat = "HP002", Svc = "HP0021";

    internal static string InfoXml(string uri, string mac, int size) => $"""
        <?xml version="1.0" encoding="UTF-8"?>
        <InformationFile>
          <ApplyConditions>
            <ApplyCondition>
              <Rules>
                <Rule Type="System" Key="Model" Value="WH-TEST" Operator="Equal"/>
                <Rule Type="System" Key="FirmwareVersion" Value="2.0.0" Operator="LessThan"/>
                <Rule Type="System" Key="ClientVersion" Value="9.9" Operator="GreaterThanEqual"/>
              </Rules>
              <Distributions>
                <Distribution InstallType="notice" Version="1" URI="https://x/notice.xml" MAC="00" Size="1"/>
                <Distribution InstallType="binary" Version="2.0.0" URI="{uri}" MAC="{mac}" Size="{size}"/>
                <Distribution InstallType="binary" Version="9.9.9" URI="https://x/second.bin" MAC="00" Size="1"/>
              </Distributions>
              <Descriptions DefaultLang="en">
                <Description Lang="en"><![CDATA[Improves stability.]]></Description>
              </Descriptions>
            </ApplyCondition>
          </ApplyConditions>
        </InformationFile>
        """;

    internal static byte[] InfoFile(string xml)
    {
        var body = Encoding.UTF8.GetBytes(xml);
        string inner = Convert.ToHexString(SHA1.HashData(body)).ToLowerInvariant();
        string digest = Convert.ToHexString(SHA1.HashData(Encoding.UTF8.GetBytes(inner + Svc + Cat))).ToLowerInvariant();
        var header = Encoding.UTF8.GetBytes($"eaid:ENC0003\ndaid:HAS0003\ndigest:{digest}\n\n");
        return [.. header, .. FirmwareCatalog.EncryptAes(body)];
    }

    private static FirmwareQuery Query(string version) => new("WH-TEST", version, Cat, Svc, "1234", "US");

    [Fact]
    public void Info_uri_matches_the_app()
    {
        Assert.Equal("https://info.update.sony.net/HP002/HP0021/info/info.xml", FirmwareCatalog.InfoUri(Cat, Svc).ToString());
    }

    [Fact]
    public void Decrypts_verifies_and_offers_update_for_older_firmware()
    {
        var info = FirmwareCatalog.ParseInfoFile(InfoFile(InfoXml("https://x/fw/WH_TEST_200.bin", "ab", 3)), Cat, Svc);
        Assert.Equal(FirmwareDigest.Sha1, info.Digest);
        var offer = FirmwareCatalog.FindOffer(info, Query("1.5.0"));
        Assert.NotNull(offer);
        Assert.Equal("2.0.0", offer.Version);
        Assert.Equal("Improves stability.", offer.Description);
        Assert.Equal(new FirmwareFile("https://x/fw/WH_TEST_200.bin", "ab", 3), Assert.Single(offer.Files));
        Assert.Null(FirmwareCatalog.FindOffer(info, Query("2.0.0")));
        Assert.Null(FirmwareCatalog.FindOffer(info, Query("10.0.0")));
        Assert.Null(FirmwareCatalog.FindOffer(info, Query("1.5.0") with { Model = "WH-OTHER" }));
    }

    [Fact]
    public void Rejects_tampered_info_file()
    {
        var data = InfoFile(InfoXml("https://x/a.bin", "ab", 3));
        data[^1] ^= 0x55;
        Assert.Throws<InvalidDataException>(() => FirmwareCatalog.ParseInfoFile(data, Cat, Svc));
        Assert.Throws<InvalidDataException>(() => FirmwareCatalog.ParseInfoFile(InfoFile(InfoXml("https://x/a.bin", "ab", 3)), Cat, "OTHER"));
    }

    [Theory]
    [InlineData("1.2.10", "1.2.9", "GreaterThan", true)]
    [InlineData("1.2", "1.2.0.0", "Equal", true)]
    [InlineData("1.10.0", "1.9.0", "LessThan", false)]
    public void Compares_dotted_versions_numerically(string a, string b, string op, bool expected) =>
        Assert.Equal(expected, FirmwareCatalog.CompareVersion(a, b, op));

    [Fact]
    public void Transfer_file_name_is_java_hash_of_last_segment()
    {
        Assert.Equal("17862", FirmwareCatalog.TransferFileName("https://host/path/abc"));
        int h = 0;
        foreach (char c in "WH_TEST_200.bin") h = unchecked(31 * h + c);
        Assert.Equal(((uint)h).ToString("x"), FirmwareCatalog.TransferFileName("https://x/fw/WH_TEST_200.bin"));
    }

    [Fact]
    public void Verifies_downloaded_file()
    {
        var data = new byte[] { 1, 2, 3 };
        string sha = Convert.ToHexString(SHA1.HashData(data)).ToLowerInvariant();
        Assert.True(FirmwareCatalog.VerifyFile(new("u", sha, 3), FirmwareDigest.Sha1, data));
        Assert.False(FirmwareCatalog.VerifyFile(new("u", sha, 4), FirmwareDigest.Sha1, data));
        Assert.False(FirmwareCatalog.VerifyFile(new("u", sha, 3), FirmwareDigest.Sha1, [1, 2, 4]));
    }
}

public class V2UpdateCodecTests
{
    [Fact]
    public void Parses_update_params()
    {
        static byte[] S(string s) => [(byte)s.Length, .. Encoding.ASCII.GetBytes(s)];
        byte[] p = [0x37, 0x10, .. S("HP002"), .. S("HP0021"), .. S("US"), .. S("en"), .. S("1234"), 30, 10, .. S("UID")];
        var prm = U.ParseParams(p);
        Assert.NotNull(prm);
        Assert.Equal(("HP002", "HP0021", "US", "1234", 30, 10, "UID"),
            (prm.CategoryId, prm.ServiceId, prm.Nation, prm.SerialNumber, prm.BatteryThreshold, prm.InterruptBatteryThreshold, prm.UniqueId));
        Assert.Null(U.ParseParams(p[..^2]));
    }

    [Fact]
    public void Builds_tandem_messages()
    {
        Assert.Equal("381101", Convert.ToHexString(U.Mode(U.CmdEnter)));
        string mac = new('a', 40);
        Assert.Equal("381203" + "05322E302E30" + "0001" + "03616263" + "02" + "28" + Convert.ToHexString(Encoding.ASCII.GetBytes(mac)),
            Convert.ToHexString(U.StartTransfer("2.0.0", "abc", U.MacSha1, mac)));
        Assert.Throws<ArgumentException>(() => U.StartTransfer("2.0.0", "abc", U.MacMd5, mac));
        Assert.Equal("3E12" + "00000010" + "00000002" + "AABB", Convert.ToHexString(U.Data(16, [0xAA, 0xBB])));
        Assert.Equal("381306" + "05322E302E30" + "01" + "03616263", Convert.ToHexString(U.Execute("2.0.0", ["abc"])));
    }

    [Fact]
    public void Parses_tandem_replies()
    {
        Assert.Equal(((byte)0x01, (byte)0x06), U.ParseModeResult([0x39, 0x11, 0x01, 0x06]));
        Assert.Equal(new U.StartResult(0, 512, 1024), U.ParseStartResult([0x39, 0x12, 0x03, 0x00, 0, 0, 2, 0, 0, 0, 4, 0]));
        Assert.Equal(((byte)0, 300), U.ParseExecuteResult([0x39, 0x13, 0x06, 0x00, 0x01, 0x2C]));
        Assert.Equal((byte)U.StatusReceiving, U.ParseTandemStatus([0x35, 0x10, 0x03]));
        Assert.Equal((byte)U.MessageUpdateCompleted, U.ParseMessage([0x3F, 0x10, 0x01, 0x00]));
        Assert.Null(U.ParseMessage([0x3F, 0x10, 0x01, 0x02, 0x00]));
    }
}

public class V2FirmwareFlowTests
{
    private const BindingFlags Priv = BindingFlags.NonPublic | BindingFlags.Instance;

    private sealed class FakeSource(byte[] info, byte[] file) : IFirmwareSource
    {
        public int Downloads;
        public Task<byte[]> GetInfoFileAsync(string c, string s, CancellationToken ct) => Task.FromResult(info);
        public Task<byte[]> DownloadAsync(string uri, IProgress<double>? p, CancellationToken ct) { Downloads++; return Task.FromResult(file); }
    }

    private sealed class DuplexStream(Stream read, Stream write) : Stream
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

    private sealed class FakeTandem
    {
        public byte Status = U.StatusIdle;
        public byte EnterResult = U.ResultOk;
        public bool RefuseUpdateMode;
        public readonly ConcurrentQueue<byte[]> Received = new();
        public readonly MemoryStream Image = new();
        public const int MaxPacket = 5;

        public IEnumerable<(DataType, byte[])> React(MdrFrame f)
        {
            var p = f.Payload;
            Received.Enqueue(p);
            string hex = Convert.ToHexString(p);
            static byte[] S(string s) => [(byte)s.Length, .. Encoding.ASCII.GetBytes(s)];
            if (hex == "3610")
                yield return (DataType.DataMdr, [0x37, 0x10, .. S(FirmwareCatalogTests.Cat), .. S(FirmwareCatalogTests.Svc),
                    .. S("US"), .. S("en"), .. S("1234"), 20, 10, .. S("UID")]);
            else if (hex == "3210") yield return (DataType.DataMdr, [0x33, 0x10, Status]);
            else if (p.Length == 2 && p[0] == 0x30) yield return (DataType.DataMdr, [0x31, p[1], 0x03, 0x00, 0x01, 0x00]);
            else if (p.Length == 3 && p[0] == 0x34) yield return (DataType.DataMdr, [0x35, p[1], RefuseUpdateMode ? (byte)1 : p[2]]);
            else if (hex == "381101")
            {
                yield return (DataType.DataMdr, [0x39, 0x11, 0x01, EnterResult]);
                if (EnterResult == 0) { Status = U.StatusIdle; yield return (DataType.DataMdr, [0x35, 0x10, Status]); }
            }
            else if (hex.StartsWith("381203"))
            {
                yield return (DataType.DataMdr, [0x39, 0x12, 0x03, 0x00, 0, 0, 0, MaxPacket, 0, 0, 0, 0]);
                Status = U.StatusReceiving; yield return (DataType.DataMdr, [0x35, 0x10, Status]);
            }
            else if (f.Type == DataType.LargeDataMdr && p[0] == 0x3E)
            {
                int off = (p[2] << 24) | (p[3] << 16) | (p[4] << 8) | p[5];
                Assert.Equal(Image.Length, off);
                Image.Write(p, 10, p.Length - 10);
            }
            else if (hex is "381104" or "381105" or "381102")
            {
                yield return (DataType.DataMdr, [0x39, 0x11, p[2], 0x00]);
                Status = U.StatusIdle; yield return (DataType.DataMdr, [0x35, 0x10, Status]);
            }
            else if (hex.StartsWith("381306"))
            {
                yield return (DataType.DataMdr, [0x39, 0x13, 0x06, 0x00, 0x00, 0x01]);
                Status = U.StatusUpdating; yield return (DataType.DataMdr, [0x35, 0x10, Status]);
                yield return (DataType.DataMdr, [0x3F, 0x10, 0x01, 0x00]);
            }
        }
    }

    private static async Task RunDevice(Stream device, FakeTandem fake, CancellationToken ct)
    {
        var reader = new MdrFrameReader();
        var buf = new byte[4096];
        byte seq = 0;
        try
        {
            while (!ct.IsCancellationRequested)
            {
                int n = await device.ReadAsync(buf, ct);
                if (n == 0) return;
                foreach (var f in reader.Feed(buf.AsMemory(0, n)))
                {
                    if (f.Type == DataType.Ack) { seq = f.Sequence; continue; }
                    await device.WriteAsync(MdrFrameCodec.Encode(DataType.Ack, (byte)(1 - f.Sequence), []), ct);
                    foreach (var (type, reply) in fake.React(f).ToList())
                    {
                        await device.WriteAsync(MdrFrameCodec.Encode(type, seq, reply), ct);
                        seq ^= 1;
                    }
                }
            }
        }
        catch (OperationCanceledException) { }
    }

    private static async Task<(V2Headset H, FakeTandem Fake, CancellationTokenSource Cts)> Start(FakeSource source, int battery = 80)
    {
        var a = new Pipe(); var b = new Pipe();
        var cts = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var fake = new FakeTandem();
        _ = RunDevice(new DuplexStream(b.Reader.AsStream(), a.Writer.AsStream()), fake, cts.Token);
        var session = new MdrSession(new DuplexStream(a.Reader.AsStream(), b.Writer.AsStream()));
        session.Start();
        var h = new V2Headset(session) { FirmwareSource = source };
        typeof(Headset).GetProperty(nameof(Headset.Info))!.SetValue(h, new DeviceInfo(ProtocolGeneration.V2, 0, "WH-TEST", "1.5.0", 0, 0, ""));
        typeof(Headset).GetProperty(nameof(Headset.Battery))!.SetValue(h, new BatteryState(new BatteryLevel(battery, false), null, null, null));
        ((HashSet<byte>)typeof(V2Headset).GetField("_fn1", Priv)!.GetValue(h)!).Add(0x30);
        typeof(V2Headset).GetField("FwStatusPoll", BindingFlags.NonPublic | BindingFlags.Static)!.SetValue(null, TimeSpan.FromMilliseconds(20));
        await (Task)typeof(V2Headset).GetMethod("InitFirmwareAsync", Priv)!.Invoke(h, [cts.Token])!;
        return (h, fake, cts);
    }

    private static string Info(V2Headset h, string key) => h.Infos.Single(i => i.Key == key).Text;

    private static FakeSource Source(byte[] image, string? macOverride = null)
    {
        string mac = macOverride ?? Convert.ToHexString(SHA1.HashData(image)).ToLowerInvariant();
        var info = FirmwareCatalogTests.InfoFile(FirmwareCatalogTests.InfoXml("https://dl.example/fw/WH_TEST_200.bin", mac, image.Length));
        return new FakeSource(info, image);
    }

    [Fact]
    public async Task Check_then_install_sends_the_image_and_completes()
    {
        var image = Enumerable.Range(0, 23).Select(i => (byte)i).ToArray();
        var (h, fake, cts) = await Start(Source(image));
        try
        {
            Assert.Equal("Not checked", Info(h, "fw:status"));
            await h.RunActionAsync(h.Actions.Single(a => a.Key == "fw:check"));
            Assert.Equal("Version 2.0.0 is available (installed: 1.5.0)", Info(h, "fw:status"));
            Assert.Equal("Improves stability.", Info(h, "fw:notes"));
            var install = h.Actions.Single(a => a.Key == "fw:install");
            Assert.Contains("20%", install.ConfirmText);

            await h.RunActionAsync(install);
            Assert.Equal(image, fake.Image.ToArray());
            Assert.StartsWith("Update complete", Info(h, "fw:progress"));
            var sent = fake.Received.Select(Convert.ToHexString).ToList();
            int enter = sent.IndexOf("381101"), finish = sent.IndexOf("381104");
            int start = sent.FindIndex(s => s.StartsWith("381203")), exec = sent.FindIndex(s => s.StartsWith("381306"));
            Assert.True(enter >= 0 && enter < start && start < finish && finish < exec, string.Join(" ", sent));
            Assert.Equal(5, sent.Count(s => s.StartsWith("3E12")));
            Assert.DoesNotContain("381102", sent);
        }
        finally { cts.Cancel(); await h.DisposeAsync(); }
    }

    [Fact]
    public async Task A_local_file_is_installed_with_its_own_version_label_and_no_download()
    {
        var image = Enumerable.Range(0, 23).Select(i => (byte)(200 - i)).ToArray();
        var source = Source([9, 9, 9]);
        var (h, fake, cts) = await Start(source);
        try
        {
            var target = h.FirmwareTarget!;
            Assert.Equal(("WH-TEST", "1.5.0", FirmwareCatalogTests.Cat, FirmwareCatalogTests.Svc), (target.Model, target.FirmwareVersion, target.CategoryId, target.ServiceId));
            Assert.Null(target.CannotInstallReason);
            Assert.True(target.VersionSentToHeadset);

            await h.InstallFirmwareFileAsync(image, @"C:\\fw\\WH_TEST_120.bin", "1.2.0");

            Assert.Equal(image, fake.Image.ToArray());
            Assert.StartsWith("Update complete", Info(h, "fw:progress"));
            Assert.Equal(0, source.Downloads);
            Assert.Same(source, h.FirmwareSource);
            var sent = fake.Received.Select(Convert.ToHexString).ToList();
            string start = sent.Single(s => s.StartsWith("381203"));
            Assert.Contains(Convert.ToHexString("1.2.0"u8), start);
            Assert.Contains(Convert.ToHexString(Encoding.ASCII.GetBytes(FirmwareCatalog.TransferFileName("WH_TEST_120.bin"))), start);
            Assert.False(h.FirmwareBusy);
        }
        finally { cts.Cancel(); await h.DisposeAsync(); }
    }

    [Fact]
    public async Task A_local_file_goes_through_the_mediatek_installer_too()
    {
        var image = MtkImage();
        var (h, mdr, race, cts) = await StartMtk(image);
        try
        {
            Assert.Contains("MediaTek/Airoha", h.FirmwareTarget!.Method);
            Assert.False(h.FirmwareTarget.VersionSentToHeadset);
            await h.InstallFirmwareFileAsync(image, "old.bin", "1.0.9");
            Assert.Contains("restarting to install 1.0.9", Info(h, "fw:progress"));
            Assert.True(race.Flash.AsSpan(0, image.Length).SequenceEqual(image));
            Assert.True(race.Committed);
            Assert.Contains("340400", mdr.Received.Select(Convert.ToHexString));
        }
        finally { cts.Cancel(); await h.DisposeAsync(); }
    }

    [Fact]
    public async Task Bad_checksum_never_touches_the_headset()
    {
        var (h, fake, cts) = await Start(Source([1, 2, 3], macOverride: new string('0', 40)));
        try
        {
            await h.RunActionAsync(h.Actions.Single(a => a.Key == "fw:check"));
            await h.RunActionAsync(h.Actions.Single(a => a.Key == "fw:install"));
            Assert.Contains("checksum", Info(h, "fw:progress"));
            Assert.DoesNotContain(fake.Received, p => p[0] == 0x38);
        }
        finally { cts.Cancel(); await h.DisposeAsync(); }
    }

    [Fact]
    public async Task Low_battery_refuses_and_device_errors_exit_update_mode()
    {
        var (h, fake, cts) = await Start(Source([1, 2, 3]), battery: 10);
        try
        {
            await h.RunActionAsync(h.Actions.Single(a => a.Key == "fw:check"));
            await h.RunActionAsync(h.Actions.Single(a => a.Key == "fw:install"));
            Assert.Contains("at least 20%", Info(h, "fw:progress"));
            Assert.DoesNotContain(fake.Received, p => p[0] == 0x38);
        }
        finally { cts.Cancel(); await h.DisposeAsync(); }

        var (h2, fake2, cts2) = await Start(Source([1, 2, 3]));
        try
        {
            fake2.EnterResult = U.ResultTooHot;
            await h2.RunActionAsync(h2.Actions.Single(a => a.Key == "fw:check"));
            await h2.RunActionAsync(h2.Actions.Single(a => a.Key == "fw:install"));
            Assert.Contains("too hot", Info(h2, "fw:progress"));
            Assert.DoesNotContain(fake2.Received, p => p.Length > 2 && p[0] == 0x38 && p[1] == 0x12);
        }
        finally { cts2.Cancel(); await h2.DisposeAsync(); }
    }

    [Fact]
    public async Task Mtk_headsets_get_the_check_but_no_installer()
    {
        var image = new byte[] { 1 };
        var (h, _, cts) = await Start(Source(image));
        try
        {
            var fn1 = (HashSet<byte>)typeof(V2Headset).GetField("_fn1", Priv)!.GetValue(h)!;
            fn1.Clear(); fn1.Add(0x32);
            typeof(V2Headset).GetField("_fwType", Priv)!.SetValue(h, U.TypeMtk);
            await h.RunActionAsync(h.Actions.Single(a => a.Key == "fw:check"));
            Assert.DoesNotContain(h.Actions, a => a.Key == "fw:install");
            Assert.Contains("Sound Connect", Info(h, "fw:how"));
        }
        finally { cts.Cancel(); await h.DisposeAsync(); }
    }

    private static byte[] MtkImage()
    {
        var image = new byte[6 * 4096 + 300];
        new Random(3).NextBytes(image);
        return image;
    }

    private static async Task<(V2Headset H, FakeTandem Mdr, FakeAirohaDevice Race, CancellationTokenSource Cts)> StartMtk(
        byte[] image, bool trueWireless = false, string chip = "MT2811", int battery = 80)
    {
        AirohaUpdater.ReplyTimeout = TimeSpan.FromMilliseconds(500);
        AirohaUpdater.BackgroundPause = TimeSpan.Zero;
        typeof(V2Headset).GetField("FwReopenPause", BindingFlags.NonPublic | BindingFlags.Static)!.SetValue(null, TimeSpan.Zero);
        var (h, mdr, cts) = await Start(Source(image), battery);
        var race = new FakeAirohaDevice(image, 16) { ChipName = chip, NewGeneration = chip is "MT2822" or "MT2833" or "MT2855" };
        h.AuxChannelFactory = (service, _) =>
        {
            Assert.Equal(V2Headset.AirohaService, service);
            return Task.FromResult(race.Start().Host);
        };
        typeof(V2Headset).GetField("_fwType", Priv)!.SetValue(h, U.TypeMtkAuto);
        typeof(V2Headset).GetField("_fwMtkCap", Priv)!.SetValue(h, new U.MtkCapability(true, trueWireless, true));
        await h.RunActionAsync(h.Actions.Single(a => a.Key == "fw:check"));
        return (h, mdr, race, cts);
    }

    [Fact]
    public void Mtk_capability_and_update_mode_messages()
    {
        Assert.Equal(new U.MtkCapability(true, false, true), U.ParseMtkCapability([0x31, 0x04, 0x03, 0x00, 0x01, 0x00]));
        Assert.Equal(new U.MtkCapability(false, true, false, true), U.ParseMtkCapability([0x31, 0x06, 0x04, 0x01, 0x00, 0x01, 0x00]));
        Assert.Null(U.ParseMtkCapability([0x31, 0x04, 0x03, 0x00, 0x01]));
        Assert.Equal(new byte[] { 0x34, 0x04, 0x00 }, U.SetUpdateMode(U.TypeMtkAuto, true));
        Assert.True(U.ParseUpdateMode([0x35, 0x04, 0x00], U.TypeMtkAuto));
        Assert.False(U.ParseUpdateMode([0x35, 0x04, 0x01], U.TypeMtkAuto));
        Assert.Null(U.ParseUpdateMode([0x35, 0x02, 0x00], U.TypeMtkAuto));
    }

    [Fact]
    public async Task Mtk_install_transfers_then_enters_update_mode_then_commits()
    {
        var image = MtkImage();
        var (h, mdr, race, cts) = await StartMtk(image);
        try
        {
            var install = h.Actions.Single(a => a.Key == "fw:install");
            Assert.Contains("NOT yet been confirmed on real hardware", install.ConfirmText);
            await h.RunActionAsync(install);

            Assert.Contains("restarting to install 2.0.0", Info(h, "fw:progress"));
            Assert.True(race.Flash.AsSpan(0, image.Length).SequenceEqual(image));
            Assert.True(race.Committed);
            Assert.Contains("340400", mdr.Received.Select(Convert.ToHexString));
            Assert.DoesNotContain(race.Received, p => p.Id == RaceId.FotaActive);
        }
        finally { cts.Cancel(); await h.DisposeAsync(); }
    }

    [Theory]
    [InlineData("MT2822")]
    [InlineData("MT2833")]
    [InlineData("MT2855")]
    public async Task Mtk_install_works_for_the_newer_chip_families(string chip)
    {
        var image = MtkImage();
        var (h, mdr, race, cts) = await StartMtk(image, chip: chip);
        try
        {
            await h.RunActionAsync(h.Actions.Single(a => a.Key == "fw:install"));
            Assert.Contains("restarting to install 2.0.0", Info(h, "fw:progress"));
            Assert.Empty(race.Violations);
            Assert.Equal(chip == "MT2855" ? (byte)2 : (byte)0, race.StartMode);
            Assert.True(race.Flash.AsSpan(0, image.Length).SequenceEqual(image));
            Assert.True(race.Committed);
        }
        finally { cts.Cancel(); await h.DisposeAsync(); }
    }

    [Theory]
    [InlineData("MT2811")]
    [InlineData("MT2833")]
    public async Task Mtk_install_updates_both_earbuds_of_a_pair(string chip)
    {
        AirohaUpdater.PairPause = TimeSpan.Zero;
        AirohaUpdater.RoleSwitchPause = TimeSpan.FromMilliseconds(20);
        AirohaUpdater.PingInterval = TimeSpan.FromMilliseconds(80);
        var image = MtkImage();
        var (h, mdr, _, cts) = await StartMtk(image, trueWireless: true);
        var pair = new FakeAirohaPair(image, 16) { NewGeneration = chip != "MT2811", ChipName = chip == "MT2811" ? "" : chip };
        h.AuxChannelFactory = (_, _) => Task.FromResult(pair.Connect());
        try
        {
            await h.RunActionAsync(h.Actions.Single(a => a.Key == "fw:install"));

            Assert.Contains("restarting to install 2.0.0", Info(h, "fw:progress"));
            Assert.Empty(pair.Violations);
            Assert.True(pair.Flash[0].AsSpan(0, image.Length).SequenceEqual(image));
            Assert.True(pair.Flash[1].AsSpan(0, image.Length).SequenceEqual(image));
            Assert.Equal(1, pair.RoleSwitches);
            Assert.True(pair.Committed);
            Assert.Contains("340400", mdr.Received.Select(Convert.ToHexString));
        }
        finally { cts.Cancel(); await h.DisposeAsync(); }
    }

    [Fact]
    public async Task Speakers_install_over_the_same_channel_without_an_update_mode_switch()
    {
        var image = MtkImage();
        var (h, mdr, race, cts) = await StartMtk(image, chip: "MT2833");
        try
        {
            typeof(V2Headset).GetField("_fwType", Priv)!.SetValue(h, U.TypeMcApp);
            string? noticed = null;
            h.UserNotice = (_, text) => noticed = text;
            await h.RunActionAsync(h.Actions.Single(a => a.Key == "fw:install"));
            Assert.Contains("restarting to install 2.0.0", Info(h, "fw:progress"));
            Assert.Contains("restarting to install 2.0.0", noticed);
            Assert.True(race.Committed);
            Assert.DoesNotContain(mdr.Received, p => p[0] == 0x34);
        }
        finally { cts.Cancel(); await h.DisposeAsync(); }
    }

    [Fact]
    public async Task Mtk_install_does_not_commit_when_update_mode_is_refused()
    {
        var image = MtkImage();
        var (h, mdr, race, cts) = await StartMtk(image);
        try
        {
            mdr.RefuseUpdateMode = true;
            await h.RunActionAsync(h.Actions.Single(a => a.Key == "fw:install"));
            Assert.Contains("would not enter update mode", Info(h, "fw:progress"));
            Assert.False(race.Committed);
        }
        finally { cts.Cancel(); await h.DisposeAsync(); }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Mtk_install_uses_the_ab1562_updater_for_that_chip(bool pair)
    {
        Ab1562Updater.ReplyTimeout = TimeSpan.FromMilliseconds(500);
        Ab1562Updater.CommitTimeout = TimeSpan.FromSeconds(2);
        Ab1562Updater.ActionPause = TimeSpan.Zero;
        var image = MtkImage();
        var (h, mdr, _, cts) = await StartMtk(image, trueWireless: pair);
        var device = new FakeAb1562(image, 16, pair);
        h.AuxChannelFactory = (_, _) => Task.FromResult<Stream>(new ChipNameStream(device.Connect(), "AB1562A"));
        try
        {
            await h.RunActionAsync(h.Actions.Single(a => a.Key == "fw:install"));

            Assert.Contains("restarting to install 2.0.0", Info(h, "fw:progress"));
            Assert.Empty(device.Violations);
            Assert.All(device.Buds, bud =>
            {
                Assert.True(bud.Flash.AsSpan(0, image.Length).SequenceEqual(image));
                Assert.True(bud.Committed);
            });
            Assert.Contains("340400", mdr.Received.Select(Convert.ToHexString));
        }
        finally { cts.Cancel(); await h.DisposeAsync(); }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Mtk_install_falls_back_to_bluetooth_le_when_the_serial_channel_is_not_there(bool controlOverLe)
    {
        AirohaUpdater.PingInterval = TimeSpan.FromMilliseconds(80);
        var image = MtkImage();
        var (h, mdr, _, cts) = await StartMtk(image, trueWireless: true);
        var partner = new FakeAirohaDevice(image, 16) { NewGeneration = true, ChipName = "MT2833", LeRole = 0x20 };
        var agent = new FakeAirohaDevice(image, 16) { NewGeneration = true, ChipName = "MT2833", LeRole = 0x40, LePartner = partner };
        int classicTries = 0;
        h.AuxChannelFactory = (_, _) => { classicTries++; return Task.FromException<Stream>(new IOException("no such service")); };
        h.AuxLeChannelsFactory = (pair, _) => { Assert.True(pair); return Task.FromResult<IReadOnlyList<Stream>>([partner.Start().Host, agent.Start().Host]); };
        h.ControlLinkIsLe = controlOverLe;
        try
        {
            await h.RunActionAsync(h.Actions.Single(a => a.Key == "fw:install"));
            Assert.Contains("restarting to install 2.0.0", Info(h, "fw:progress"));
            Assert.Equal(controlOverLe ? 0 : 1, classicTries);
            Assert.Empty(agent.Violations);
            Assert.Empty(partner.Violations);
            Assert.Equal(1, agent.PairCommits);
            Assert.True(partner.Flash.AsSpan(0, image.Length).SequenceEqual(image));
            Assert.Contains("340400", mdr.Received.Select(Convert.ToHexString));
        }
        finally { cts.Cancel(); await h.DisposeAsync(); }
    }

    internal sealed class ChipNameStream(Stream inner, string name) : Stream
    {
        private readonly Pipe _toHost = new();
        private readonly Stream _reader = new MemoryStream();
        private Task? _pump;

        private readonly object _gate = new();
        private void EnsurePump() { lock (_gate) _pump ??= Task.Run(PumpAsync); }
        private async Task PumpAsync()
        {
            var buffer = new byte[4096];
            try
            {
                int n;
                while ((n = await inner.ReadAsync(buffer)) > 0) await _toHost.Writer.WriteAsync(buffer.AsMemory(0, n));
            }
            catch (Exception) { }
            await _toHost.Writer.CompleteAsync();
        }

        public override async ValueTask WriteAsync(ReadOnlyMemory<byte> b, CancellationToken ct = default)
        {
            EnsurePump();
            var bytes = b.ToArray();
            if (bytes is [0x05, 0x5A, _, _, 0x00, 0x0A, 0x02, 0x10, ..])
            {
                var text = Encoding.ASCII.GetBytes(name);
                byte[] reply = [0x05, 0x5B, (byte)(text.Length + 4), 0x00, 0x00, 0x0A, (byte)text.Length, 0x00, .. text];
                await _toHost.Writer.WriteAsync(reply, ct);
                return;
            }
            await inner.WriteAsync(b, ct);
        }

        public override ValueTask<int> ReadAsync(Memory<byte> b, CancellationToken ct = default)
        {
            EnsurePump();
            return _toHost.Reader.AsStream().ReadAsync(b, ct);
        }

        public override bool CanRead => true; public override bool CanSeek => false; public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override Task FlushAsync(CancellationToken ct) => Task.CompletedTask;
        public override int Read(byte[] b, int o, int c) => ReadAsync(b.AsMemory(o, c)).AsTask().GetAwaiter().GetResult();
        public override void Write(byte[] b, int o, int c) => WriteAsync(b.AsMemory(o, c)).AsTask().GetAwaiter().GetResult();
        public override long Seek(long o, SeekOrigin s) => throw new NotSupportedException();
        public override void SetLength(long v) => throw new NotSupportedException();
        protected override void Dispose(bool disposing) { if (disposing) inner.Dispose(); base.Dispose(disposing); }
    }

    [Fact]
    public async Task Mtk_probe_only_reads()
    {
        var image = MtkImage();
        var (h, _, race, cts) = await StartMtk(image);
        try
        {
            await (Task)typeof(V2Headset).GetMethod("FwInitMtkAsync", Priv)!.Invoke(h, [CancellationToken.None])!;
            await h.RunActionAsync(h.Actions.First(a => a.Key == "fw:probe"));
            string text = Info(h, "fw:channel");
            Assert.Contains("Chipset: MediaTek/Airoha MT2811 family (reports itself as \"MT2811\")", text);
            Assert.Contains("only be read during an update session", text);
            Assert.Contains("supported", text);
            Assert.DoesNotContain(race.Received, p => p.Id is RaceId.FotaStart or RaceId.Erase or RaceId.Program or RaceId.FotaWriteState);
        }
        finally { cts.Cancel(); await h.DisposeAsync(); }
    }
}
