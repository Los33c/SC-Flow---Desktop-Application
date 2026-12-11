using System.Collections.Concurrent;
using System.IO.Pipelines;
using System.Reflection;
using SCFlow.Protocol.Device;
using SCFlow.Protocol.Device.V2;
using SCFlow.Protocol.Transport;
using static SCFlow.Protocol.Device.V2.V2SoundCodec;

namespace SCFlow.Protocol.Tests;

public class V2SoundCodecTests
{
    [Fact]
    public void SoundEffect_capability_and_status()
    {
        var cap = ParseSoundEffectCapability([0x51, 0x30, 0x03, 0x00, 0x01, 0x05, 0x01, 0x00])!.Value;
        Assert.Equal(new byte[] { 0x00, 0x01, 0x05 }, cap.Effects);
        Assert.Equal(new byte[] { 0x00 }, cap.Exclusive);

        var st = ParseSoundEffectStatus([0x55, 0x30, 0x00, 0x02, 0x01, 0x00, 0x05, 0x01])!.Value;
        Assert.True(st.Enabled);
        Assert.Equal([(0x01, true), (0x05, false)], st.Effects.Select(e => ((int)e.Effect, e.Enabled)));
        Assert.Equal(new byte[] { 0x58, 0x30, 0x05 }, SetSoundEffect(0x05));
    }

    [Fact]
    public void CustomEq_builders_and_parsers()
    {
        Assert.Equal((5, 21), ParseCustomEqCapability([0x51, 0x31, 0x05, 0x15]));
        Assert.Equal(new[] { 10, 12, 8 }, ParseBandLevels([0x59, 0x31, 0x03, 10, 12, 8], 2));
        Assert.Null(ParseBandLevels([0x59, 0x31, 0x05, 10], 2));
        Assert.Equal(new byte[] { 0x58, 0x31, 0x03, 10, 12, 8 }, SetCustomEq([10, 12, 8]));
    }

    [Fact]
    public void PresetUlt_param_roundtrip()
    {
        var bytes = SetPresetUlt(0x10, 0x02, [1, 2, 3]);
        Assert.Equal(new byte[] { 0x58, 0x03, 0x10, 0x02, 0x03, 1, 2, 3 }, bytes);
        var p = ParsePresetUltParam(bytes)!.Value;
        Assert.Equal((byte)0x10, p.Preset);
        Assert.Equal((byte)0x02, p.Ult);
        Assert.Equal(new[] { 1, 2, 3 }, p.Levels);
    }

    [Fact]
    public void CustomizableSoundEffect_messages()
    {
        var cap = ParseCseCapability([0x51, 0x33, 0x05, 0x0B, 0x02, 0x04, 0x06])!.Value;
        Assert.Equal(5, cap.A);
        Assert.Equal(11, cap.B);
        Assert.Equal(new byte[] { 0x04, 0x06 }, cap.Effects);

        var ret = ParseCseSelectRet([0x57, 0x33, 0x04, 0x00, 0x02, 0x02, 5, 6, 0x02, 7, 8])!.Value;
        Assert.Equal((byte)0x04, ret.Selected);
        Assert.Empty(ret.Exclusive);
        Assert.Equal(2, ret.Blocks.Count);
        Assert.Equal(new[] { 7, 8 }, ret.Blocks[1]);

        var none = ParseCseSelectNtfy([0x59, 0x33, 0xFF, 0x01, 0x00])!.Value;
        Assert.Equal((byte)0xFF, none.Selected);
        Assert.Equal(new byte[] { 0x00 }, none.Exclusive);

        var lv = ParseCseLevelsNtfy([0x59, 0x35, 0x04, 0x03, 1, 2, 3])!.Value;
        Assert.Equal((byte)0x04, lv.Effect);
        Assert.Equal(new[] { 1, 2, 3 }, lv.Levels);

        var ext = ParseCseExternalUpdate([0x59, 0x36, 0x06, 0x00, 0x02, 9, 9])!.Value;
        Assert.Equal((byte)0x06, ext.Effect);
        Assert.Equal(new[] { 9, 9 }, ext.Levels);

        Assert.Equal(new byte[] { 0x58, 0x35, 0x00, 0x04, 0x02, 3, 4 }, SetCseCustom(0x04, [3, 4]));
        Assert.Equal(new byte[] { 0x58, 0x34, 0x04 }, SetCseReset(0x04));
        Assert.Equal(new byte[] { 0x58, 0x33, 0x06 }, SetCseSelect(0x06));
    }

    [Fact]
    public void UltAssign_roundtrip()
    {
        Assert.Equal((1, 2), ParseUltAssignCapability([0x51, 0x40, 0x01, 0x02]));
        var bytes = SetUltAssign([(0x02, true), (0x03, false)]);
        Assert.Equal(new byte[] { 0x58, 0x40, 0x02, 0x02, 0x00, 0x03, 0x01 }, bytes);
        Assert.Equal([(0x02, true), (0x03, false)], ParseUltAssign(bytes)!.Select(x => ((int)x.Effect, x.Enabled)));
        Assert.Null(ParseUltAssign([0x59, 0x40, 0x02, 0x02, 0x00]));
    }

    [Fact]
    public void LrBalance_messages()
    {
        Assert.Equal(new byte[] { 0x58, 0x50, 0x00 }, SetLrBalance(true));
        Assert.Equal((7, -10, 10), ParseLrAdjustCapability([0x51, 0x51, 0x07, 0xF6, 0x0A]));
        Assert.Equal((7, 0, 20), ParseLrAdjustCapability([0x51, 0x51, 0x07, 0x00, 0x14]));
        var adj = ParseLrAdjustParam([0x57, 0x51, 0x04, 0x02, 0x01, 0xFE, 0x02, 0x03])!.Value;
        Assert.Equal((byte)0x04, adj.Phase);
        Assert.Equal([(1, (byte)0xFE), (2, (byte)0x03)], adj.Entries);
        Assert.Equal(new byte[] { 0x58, 0x51, 0x04, 0x02, 0x01, 0xFE, 0x02, 0x03 }, SetLrAdjust(LrPhaseApply, [(1, -2), (2, 3)]));
    }

    [Fact]
    public void Audio_listening_assign_and_360_upmix()
    {
        var cap = ParseListeningAssignCapability([0xE1, 0x08, 0x01, 0x03, 0x00, 0x00, 0x01, 0x01, 0x01, 0x01])!.Value;
        Assert.True(cap.Flexible);
        Assert.Equal([(0, true), (1, false)], cap.Items.Select(x => ((int)x.Item, x.Mandatory)));
        Assert.Equal(new byte[] { 0x00, 0x02 }, ParseListeningAssignParam([0xE9, 0x08, 0x02, 0x00, 0x02]));
        Assert.Equal(new byte[] { 0xE8, 0x08, 0x02, 0x00, 0x01 }, SetListeningAssign([0x00, 0x01]));

        Assert.Equal(new byte[] { 0x01, 0x03 }, ParseUpmix360Capability([0xE1, 0x0C, 0x05, 0x02, 0x01, 0x03]));
        Assert.Equal(new byte[] { 0x02 }, ParseUpmix360Capability([0xE1, 0x0D, 0x01, 0x02]));
        Assert.Equal([(1, true), (3, false)], ParseUpmix360Param([0xE9, 0x0C, 0x02, 0x01, 0x00, 0x03, 0x01])!.Select(x => ((int)x.Item, x.On)));
        Assert.Equal(new byte[] { 0xE8, 0x0D, 0x01, 0x00 }, SetUpmix360(0x0D, 0x01, true));
    }

    [Fact]
    public void Status_with_reasons_is_lenient()
    {
        var r = ParseStatusWithReasons([0xE5, 0x0B, 0x01, 0x02, 0x00, 0x08])!.Value;
        Assert.False(r.Enabled);
        Assert.Equal(new byte[] { 0x00, 0x08 }, r.Reasons);
        Assert.Equal(new byte[] { 0x00 }, ParseStatusWithReasons([0xE5, 0x0B, 0x01, 0x05, 0x00])!.Value.Reasons);
        Assert.True(ParseStatusWithReasons([0xE5, 0x0B, 0x00])!.Value.Enabled);
        Assert.Null(ParseStatusWithReasons([0xE5, 0x0B]));
        Assert.Equal("Unavailable because a call is in progress, Cinema upmix is on",
            ReasonsText(false, [0x00, 0x08], AudioDisableReason));
    }

    [Fact]
    public void Volume_param_reports_mute()
    {
        Assert.Equal(((byte)0x31, 7, (bool?)true), ParseVolumeParam([0xA9, 0x31, 0x07, 0x00]));
        Assert.Equal(((byte)0x21, 9, (bool?)null), ParseVolumeParam([0xA9, 0x21, 0x09]));
        Assert.Null(ParseVolumeParam([0xA9, 0x01, 0x09]));
        Assert.Equal(new byte[] { 0xA8, 0x40, 0x02 }, SetPlayMode(0x02));
    }

    [Fact]
    public void Sense_items_and_notifications()
    {
        var nc = BuildSenseNcItem(0x17, new NcAsmState { Mode = NcAsmModeKind.Ambient, VoiceFocus = true, AmbientLevel = 12 })!;
        Assert.Equal(new byte[] { 0x06, 0x01, 0x01, 0x01, 0x01, 12 }, nc);
        var na = BuildSenseNcItem(0x19, new NcAsmState { Mode = NcAsmModeKind.NoiseCancelling, NoiseAdaptive = true, NoiseAdaptiveSensitivity = 2 })!;
        Assert.Equal(new byte[] { 0x08, 0x01, 0x01, 0x00, 0x00, 0x00, 0x00, 0x02 }, na);
        Assert.Equal(SenseItemBodyLength(nc[0]), nc.Length - 1);
        Assert.Equal(SenseItemBodyLength(na[0]), na.Length - 1);
        Assert.Null(BuildSenseNcItem(0x01, new NcAsmState()));

        Assert.Equal(new byte[] { 0x78, 0x01, 0x00, 0x02, 0x10, 0x05, 0x20, 0x01 }, SetSenseAdaptive(0x01, true, [[0x10, 0x05], [0x20, 0x01]]));

        var res = ParseSenseAdaptiveNtfy([0x79, 0x01, 0x02, 0x00, 0x10, 0x05, 0x01, 0x20, 0x00])!;
        Assert.Equal([(0x10, true), (0x20, false)], res.Select(r => ((int)r.Function, r.Accepted)));
        Assert.Null(ParseSenseAdaptiveNtfy([0x79, 0x01, 0x01, 0x00, 0x99, 0x00]));
        Assert.Null(ParseSenseAdaptiveNtfy([0x79, 0x01, 0x01, 0x00, 0x08, 0x00]));
        Assert.False(ParseSenseAdaptiveNtfy([0x79, 0x00, 0x01])![0].Accepted);
        Assert.Equal(new byte[] { 0x78, 0x02, 0x00 }, SetSenseOnOff(0x02, true));
    }

    [Fact]
    public void Opt_and_sar_builders()
    {
        Assert.Equal(new byte[] { 0x84, 0x00, 0x00, 0x01 }, OptimizerControl(0x00, true));
        Assert.Equal(new byte[] { 0x84, 0x01, 0x00, 0x00 }, OptimizerControl(0x01, false));
        Assert.Equal(new byte[] { 0x88, 0x30, 0x01 }, SetSoundField(false));
        Assert.Equal(new byte[] { 0x88, 0x31, 0x00, 0x05 }, SetTvBooster(true, 9));
        Assert.Equal(((bool?)true, (byte?)0x0A), ParseOptimizerResult([0x89, 0x00, 0x01, 0x0A]));
        Assert.Equal(((bool?)null, (byte?)0x08), ParseOptimizerResult([0x89, 0x02, 0x08]));
        Assert.Null(ParseOptimizerResult([0x89, 0x00, 0x01]));
        Assert.Equal(new byte[] { 0xB8, 0x10, 0x01 }, SetGattConnectable(false));
        Assert.Equal(new byte[] { 0xB8, 0x20, 0x03 }, SetSarCalibration(0x20, CalCompassStart));
    }

    public static IEnumerable<object[]> Garbage()
    {
        var rnd = new Random(1234);
        yield return [Array.Empty<byte>()];
        yield return new object[] { new byte[] { 0x59 } };
        for (int i = 0; i < 60; i++)
        {
            var b = new byte[rnd.Next(0, 12)];
            rnd.NextBytes(b);
            yield return [b];
        }
    }

    [Theory]
    [MemberData(nameof(Garbage))]
    public void Parsers_never_throw(byte[] p)
    {
        foreach (byte cmd in new byte[] { 0x51, 0x53, 0x57, 0x59, 0xE1, 0xE7, 0xA9, 0x79, 0x89 })
            foreach (byte type in new byte[] { 0x03, 0x08, 0x0C, 0x0D, 0x30, 0x31, 0x33, 0x34, 0x35, 0x36, 0x40, 0x50, 0x51, 0x00, 0x01, 0x02 })
            {
                byte[] q = p.Length >= 2 ? [cmd, type, .. p[2..]] : p;
                _ = ParseSoundEffectCapability(q); _ = ParseSoundEffectStatus(q); _ = ParseCustomEqCapability(q);
                _ = ParseBandLevels(q, 2); _ = ParsePresetUltParam(q); _ = ParseCseCapability(q); _ = ParseCseSelectRet(q);
                _ = ParseCseSelectNtfy(q); _ = ParseCseLevelsNtfy(q); _ = ParseCseExternalUpdate(q); _ = ParseUltAssignCapability(q);
                _ = ParseUltAssign(q); _ = ParseLrAdjustCapability(q); _ = ParseLrAdjustParam(q); _ = ParseListeningAssignCapability(q);
                _ = ParseListeningAssignParam(q); _ = ParseUpmix360Capability(q); _ = ParseUpmix360Param(q); _ = ParseVolumeParam(q);
                _ = ParseSenseAdaptiveNtfy(q); _ = ParseOptimizerResult(q); _ = ParseStatusWithReasons(q); _ = CountedList(q, 2);
            }
    }
}

public partial class V2SoundHeadsetTests
{
    private const BindingFlags Priv = BindingFlags.NonPublic | BindingFlags.Instance;

    private sealed class DuplexStream(Stream read, Stream write) : Stream
    {
        public override bool CanRead => true; public override bool CanWrite => true; public override bool CanSeek => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
        public override void Flush() => write.Flush();
        public override Task FlushAsync(CancellationToken ct) => write.FlushAsync(ct);
        public override int Read(byte[] b, int o, int c) => read.Read(b, o, c);
        public override ValueTask<int> ReadAsync(Memory<byte> m, CancellationToken ct = default) => read.ReadAsync(m, ct);
        public override void Write(byte[] b, int o, int c) => write.Write(b, o, c);
        public override ValueTask WriteAsync(ReadOnlyMemory<byte> m, CancellationToken ct = default) => write.WriteAsync(m, ct);
        public override long Seek(long o, SeekOrigin s) => throw new NotSupportedException();
        public override void SetLength(long v) => throw new NotSupportedException();
    }

    private static readonly HashSet<byte> SetCommands = [0x58, 0xE4, 0xE8, 0xA4, 0xA8, 0xB8, 0x74, 0x78, 0x84, 0x88];

    private static async Task RunDevice(Stream device, Dictionary<string, byte[]> replies, ConcurrentQueue<byte[]> sets, CancellationToken ct)
    {
        var reader = new MdrFrameReader();
        var buf = new byte[1024];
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
                    if (SetCommands.Contains(f.Payload[0])) { sets.Enqueue(f.Payload); continue; }
                    var reply = replies.TryGetValue(Convert.ToHexString(f.Payload), out var r) ? r : [(byte)(f.Payload[0] + 1), f.Payload[1]];
                    await device.WriteAsync(MdrFrameCodec.Encode(f.Type, seq, reply), ct);
                }
            }
        }
        catch (OperationCanceledException) { }
    }

    private static Dictionary<string, byte[]> Script() => new()
    {
        ["50300" + "1"] = [0x51, 0x30, 0x03, 0x00, 0x01, 0x06, 0x00],
        ["5630"] = [0x57, 0x30, 0x01],
        ["5230"] = [0x53, 0x30, 0x00, 0x01, 0x06, 0x01],
        ["503101"] = [0x51, 0x31, 0x03, 0x0B],
        ["5631"] = [0x57, 0x31, 0x03, 5, 6, 7],
        ["5A31"] = [0x5B, 0x31, 0x03, 0x01, 0x01, 0x90, 0x02, 0x00, 0x01, 0x02, 0x00, 0x10],
        ["5040"] = [0x51, 0x40, 0x01, 0x02],
        ["5640"] = [0x57, 0x40, 0x02, 0x02, 0x00, 0x03, 0x01],
        ["E008"] = [0xE1, 0x08, 0x01, 0x03, 0x00, 0x00, 0x01, 0x01, 0x02, 0x01],
        ["E608"] = [0xE7, 0x08, 0x02, 0x00, 0x01],
        ["E20B"] = [0xE3, 0x0B, 0x01, 0x01, 0x02],
        ["A001"] = [0xA1, 0x01, 0x1F, 0x10],
        ["A630"] = [0xA7, 0x30, 0x0C, 0x01],
        ["A201"] = [0xA3, 0x01, 0x00, 0x02],
        ["A601"] = [0xA7, 0x01, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00],
        ["A631"] = [0xA7, 0x31, 0x08, 0x01],
        ["B610"] = [0xB7, 0x10, 0x00],
        ["B210"] = [0xB3, 0x10, 0x00],
        ["8000"] = [0x81, 0x00, 0x0A, 0x05, 0x05],
        ["8200"] = [0x83, 0x00, 0x00, 0x00],
        ["8600"] = [0x87, 0x00, 0x01, 0x0A],
        ["8631"] = [0x87, 0x31, 0x00, 0x02],
        ["8231"] = [0x83, 0x31, 0x00, 0x00],
    };

    private static async Task<(V2Headset H, ConcurrentQueue<byte[]> Sets, CancellationTokenSource Cts)> Start(params byte[] functions)
    {
        var a = new Pipe(); var b = new Pipe();
        var host = new DuplexStream(a.Reader.AsStream(), b.Writer.AsStream());
        var device = new DuplexStream(b.Reader.AsStream(), a.Writer.AsStream());
        var cts = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var sets = new ConcurrentQueue<byte[]>();
        _ = RunDevice(device, Script(), sets, cts.Token);
        var session = new MdrSession(host);
        session.Start();
        var h = new V2Headset(session);
        var fn1 = (HashSet<byte>)typeof(V2Headset).GetField("_fn1", Priv)!.GetValue(h)!;
        foreach (var f in functions) fn1.Add(f);
        await (Task)typeof(V2Headset).GetMethod("InitSoundAsync", Priv)!.Invoke(h, [cts.Token])!;
        return (h, sets, cts);
    }

    private static bool Handle(V2Headset h, params byte[] p) =>
        (bool)typeof(V2Headset).GetMethod("HandleSoundMessage", Priv)!.Invoke(h, [new MdrMessage(DataType.DataMdr, p)])!;

    [Fact]
    public async Task Highest_music_volume_is_one_below_the_reported_step_count()
    {
        var (h, _, cts) = await Start(0xA2);
        try
        {
            await (Task)typeof(V2Headset).GetMethod("InitPlaybackAsync", Priv)!.Invoke(h, [cts.Token])!;
            Assert.Equal(30, h.Volume!.Max);
            Assert.Equal(12, h.Volume.Value);
        }
        finally { cts.Cancel(); }
    }

    [Fact]
    public async Task Init_builds_settings_and_sends_expected_sets()
    {
        var (h, sets, cts) = await Start(0x54, 0x55, 0x58, 0xEA, 0xED, 0xA2, 0xB2, 0x80, 0x84);
        try
        {
            var se = h.Choices.Single(c => c.Key == "snd:eq:se");
            Assert.Equal(new byte[] { 0x00, 0x01, 0x06 }, se.Options.Select(o => o.Value));
            Assert.Equal((byte)0x01, se.Value);
            Assert.Contains(h.Infos, i => i.Key == "snd:eq:se:status" && i.Text == "Live");

            var bands = h.Sliders.Where(s => s.Key.StartsWith("snd:eq:ceq:")).ToList();
            Assert.Equal(3, bands.Count);
            Assert.Equal("Custom EQ 400", bands[0].Title);
            Assert.Equal(new[] { 5, 6, 7 }, bands.Select(s => s.Value));
            Assert.Equal("+2", bands[2].Format!(7));

            Assert.True(h.Toggles.Single(t => t.Key == "snd:eq:ultbtn:2").Value);
            Assert.False(h.Toggles.Single(t => t.Key == "snd:eq:ultbtn:3").Value);

            var std = h.Toggles.Single(t => t.Key == "snd:aud:lo:0");
            Assert.True(std.Value);
            Assert.False(std.Enabled);
            Assert.False(h.Toggles.Single(t => t.Key == "snd:aud:lo:2").Value);

            Assert.Equal("Unavailable because LE Audio is connected", h.Infos.Single(i => i.Key == "snd:aud:dsee:reason").Text);

            var call = h.Sliders.Single(s => s.Key == "snd:play:callvol");
            Assert.Equal(15, call.Max);
            Assert.Equal(8, call.Value);
            Assert.Equal("Not muted", h.Infos.Single(i => i.Key == "snd:play:callmute").Text);

            Assert.True(h.Toggles.Single(t => t.Key == "snd:sar:gatt").Value);
            Assert.Equal("Idle", h.Infos.Single(i => i.Key == "snd:opt:nc:status").Text);
            Assert.Equal("personal: measured, air pressure: 1.0 atm", h.Infos.Single(i => i.Key == "snd:opt:nc:result").Text);
            Assert.False(h.Actions.Single(a => a.Key == "snd:opt:nc:cancel").Enabled);
            Assert.Equal((byte)0x02, h.Choices.Single(c => c.Key == "snd:opt:tv:sync").Value);

            await h.SetSliderAsync(bands[1], 9);
            await h.SetToggleAsync(h.Toggles.Single(t => t.Key == "snd:aud:lo:2"), true);
            await h.SetToggleAsync(h.Toggles.Single(t => t.Key == "snd:eq:ultbtn:2"), false);
            await h.SetToggleAsync(h.Toggles.Single(t => t.Key == "snd:eq:ultbtn:3"), true);
            await h.SetSliderAsync(call, 3);
            await h.SetToggleAsync(h.Toggles.Single(t => t.Key == "snd:opt:tv"), false);
            await h.RunActionAsync(h.Actions.Single(a => a.Key == "snd:opt:nc:start"));

            Assert.Equal(new[]
            {
                "5831030509" + "07",
                "E80803000102",
                "5840020200" + "0300",
                "A83103",
                "88310102",
                "84000001",
            }, sets.Select(Convert.ToHexString));
            Assert.True(h.Toggles.Single(t => t.Key == "snd:eq:ultbtn:2").Value);
        }
        finally { cts.Cancel(); }
    }

    [Fact]
    public async Task Notifications_update_state()
    {
        var (h, _, cts) = await Start(0x54, 0x55, 0x58, 0xEA, 0xED, 0xA2, 0xB2, 0x80, 0x84);
        try
        {
            Assert.True(Handle(h, 0x59, 0x30, 0x06));
            Assert.Equal((byte)0x06, h.Choices.Single(c => c.Key == "snd:eq:se").Value);

            Assert.True(Handle(h, 0x59, 0x31, 0x03, 1, 2, 3));
            Assert.Equal(new[] { 1, 2, 3 }, h.Sliders.Where(s => s.Key.StartsWith("snd:eq:ceq:")).Select(s => s.Value));

            Assert.True(Handle(h, 0x55, 0x31, 0x01));
            Assert.All(h.Sliders.Where(s => s.Key.StartsWith("snd:eq:ceq:")), s => Assert.False(s.Enabled));

            Assert.True(Handle(h, 0x59, 0x40, 0x02, 0x02, 0x01, 0x03, 0x00));
            Assert.False(h.Toggles.Single(t => t.Key == "snd:eq:ultbtn:2").Value);

            Assert.True(Handle(h, 0xE9, 0x08, 0x01, 0x00));
            Assert.False(h.Toggles.Single(t => t.Key == "snd:aud:lo:1").Value);

            Assert.False(Handle(h, 0xE5, 0x0B, 0x00, 0x00));
            Assert.Equal("Available", h.Infos.Single(i => i.Key == "snd:aud:dsee:reason").Text);
            Assert.False(Handle(h, 0xA9, 0x30, 0x05, 0x00));
            Assert.Equal("Muted", h.Infos.Single(i => i.Key == "snd:play:musicmute").Text);

            Assert.True(Handle(h, 0xA9, 0x31, 0x0C, 0x00));
            Assert.Equal(12, h.Sliders.Single(s => s.Key == "snd:play:callvol").Value);
            Assert.Equal("Muted", h.Infos.Single(i => i.Key == "snd:play:callmute").Text);

            Assert.True(Handle(h, 0xB9, 0x10, 0x01));
            Assert.False(h.Toggles.Single(t => t.Key == "snd:sar:gatt").Value);

            Assert.True(Handle(h, 0x85, 0x00, 0x00, 0x10));
            Assert.Equal("Optimizing...", h.Infos.Single(i => i.Key == "snd:opt:nc:status").Text);
            Assert.True(h.Actions.Single(a => a.Key == "snd:opt:nc:cancel").Enabled);
            Assert.False(h.Actions.Single(a => a.Key == "snd:opt:nc:start").Enabled);

            Assert.True(Handle(h, 0x89, 0x31, 0x00, 0x04));
            Assert.True(h.Toggles.Single(t => t.Key == "snd:opt:tv").Value);
            Assert.Equal((byte)0x04, h.Choices.Single(c => c.Key == "snd:opt:tv:sync").Value);

            Assert.False(Handle(h, 0x69, 0x17, 0x01, 0x01));
            Assert.False((bool)typeof(V2Headset).GetMethod("HandleSoundMessage", Priv)!
                .Invoke(h, [new MdrMessage(DataType.DataMdrNo2, [0x59, 0x30, 0x01])])!);

            var rnd = new Random(7);
            foreach (byte cmd in new byte[] { 0x55, 0x59, 0xE5, 0xE9, 0xA5, 0xA9, 0xB5, 0xB9, 0x75, 0x79, 0x85, 0x89 })
                for (int i = 0; i < 200; i++)
                {
                    var p = new byte[rnd.Next(1, 10)];
                    rnd.NextBytes(p);
                    p[0] = cmd;
                    _ = Handle(h, p);
                }
        }
        finally { cts.Cancel(); }
    }
}
