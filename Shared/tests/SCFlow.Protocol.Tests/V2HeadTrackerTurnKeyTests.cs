using System.Collections.Concurrent;
using System.IO.Pipelines;
using SCFlow.Protocol.Device;
using SCFlow.Protocol.Device.V2;
using SCFlow.Protocol.Transport;

namespace SCFlow.Protocol.Tests;

public partial class V2SoundHeadsetTests
{
    private static async Task<(V2Headset H, ConcurrentQueue<byte[]> Sets, CancellationTokenSource Cts)> StartAs(
        string model, Dictionary<string, byte[]> extra, params byte[] functions)
    {
        var a = new Pipe(); var b = new Pipe();
        var cts = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var sets = new ConcurrentQueue<byte[]>();
        var replies = Script();
        foreach (var (k, v) in extra) replies[k] = v;
        _ = RunDevice(new DuplexStream(b.Reader.AsStream(), a.Writer.AsStream()), replies, sets, cts.Token);
        var session = new MdrSession(new DuplexStream(a.Reader.AsStream(), b.Writer.AsStream()));
        session.Start();
        var h = new V2Headset(session);
        typeof(Headset).GetProperty(nameof(Headset.Info))!.SetValue(h,
            new DeviceInfo(ProtocolGeneration.V2, 0, model, "1.0", 0, 0, ""));
        var fn1 = (HashSet<byte>)typeof(V2Headset).GetField("_fn1", Priv)!.GetValue(h)!;
        foreach (var f in functions) fn1.Add(f);
        await (Task)typeof(V2Headset).GetMethod("InitSoundAsync", Priv)!.Invoke(h, [cts.Token])!;
        return (h, sets, cts);
    }

    [Theory]
    [InlineData((byte)0xB5, (byte)0x20, true)]
    [InlineData((byte)0xB7, (byte)0x21, false)]
    public async Task Head_tracker_flags_offer_sensor_calibration(byte function, byte type, bool compass)
    {
        var (h, sets, cts) = await StartAs("WH-1000XM6",
            new() { [$"B2{type:X2}"] = [0xB3, type, 0x00, 0x01] }, function);
        try
        {
            Assert.Equal("Optimized", h.Infos.Single(i => i.Key == "snd:sar:cal:status").Text);
            Assert.Contains(h.Infos, i => i.Key == "snd:sar:ht");
            var start = h.Actions.Single(a => a.Key == "snd:sar:cal:accel");
            Assert.Equal("Head tracking calibration", start.Title);
            Assert.Equal(compass, h.Actions.Any(a => a.Key == "snd:sar:cal:compass"));
            await h.RunActionAsync(start);
            for (int i = 0; i < 100 && sets.IsEmpty; i++) await Task.Delay(20);
            Assert.Contains(sets, p => Convert.ToHexString(p) == $"B8{type:X2}00");
        }
        finally { cts.Cancel(); await h.DisposeAsync(); }
    }

    [Fact]
    public void Turn_key_preset_install_payload()
    {
        Assert.Equal("583203AABBCC", Convert.ToHexString(V2SoundCodec.InstallTurnKeyPreset([0xAA, 0xBB, 0xCC])));
        Assert.Throws<ArgumentException>(() => V2SoundCodec.InstallTurnKeyPreset([]));
        Assert.Throws<ArgumentException>(() => V2SoundCodec.InstallTurnKeyPreset(new byte[256]));
    }

    [Fact]
    public async Task Turn_key_install_offered_only_on_wh1000xm4()
    {
        var (h, sets, cts) = await StartAs("WH-1000XM4", new(), 0x56);
        try
        {
            var add = h.Actions.Single(a => a.Key == "snd:eq:tk:install");
            Assert.NotNull(add.ConfirmText);
            await h.RunActionAsync(add);
            for (int i = 0; i < 100 && sets.IsEmpty; i++) await Task.Delay(20);
            var sent = sets.Single(p => p[0] == 0x58 && p[1] == 0x32);
            Assert.Equal(49, sent[2]);
            Assert.Equal(52, sent.Length);
        }
        finally { cts.Cancel(); await h.DisposeAsync(); }

        var (h2, _, cts2) = await StartAs("WF-1000XM5", new(), 0x56);
        try { Assert.DoesNotContain(h2.Actions, a => a.Key == "snd:eq:tk:install"); }
        finally { cts2.Cancel(); await h2.DisposeAsync(); }
    }
}
