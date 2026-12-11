using System.Collections.Concurrent;
using System.IO.Pipelines;
using System.Reflection;
using SCFlow.Protocol.Device;
using SCFlow.Protocol.Device.V2;
using SCFlow.Protocol.Transport;
using static SCFlow.Protocol.Device.V2.V2PlatformCodec;

namespace SCFlow.Protocol.Tests;

public class V2PlatformCodecTests
{
    [Fact]
    public void Connection_established_time_matches_app_layout()
    {
        var t = new DateTimeOffset(2024, 3, 1, 12, 34, 56, TimeSpan.FromMinutes(330));
        Assert.Equal(new byte[]
        {
            0x18, 0x05, 0x00, 0, 0, 0, 0, 0x65, 0xE1, 0x7E, 0x18, 0x07, 0xE8, 3, 1, 7, 4, 56, 5, 30,
        }, ConnectionEstablishedTime(t));
    }

    [Fact]
    public void Connection_established_time_negative_offset_is_signed()
    {
        var b = ConnectionEstablishedTime(new DateTimeOffset(2024, 1, 1, 0, 0, 0, TimeSpan.FromMinutes(-210)));
        Assert.Equal(0xFD, b[18]);
        Assert.Equal(0xE2, b[19]);
    }

    [Fact]
    public void Builders_match_spec()
    {
        Assert.Equal(new byte[] { 0x94, 0x00, 0x00 }, AlertEnable(AlFixedMessage));
        Assert.Equal(new byte[] { 0x98, 0x00, 0x07, 0x01 }, AlertReply(AlFixedMessage, 0x07, true));
        Assert.Equal(new byte[] { 0x98, 0x04, 0x19, 0x00 }, AlertReply(AlAppForeground, 0x19, false));
        Assert.Equal(new byte[] { 0x98, 0x02, 0x01, 0x02 }, AlertLrReply(0x01, 0x02));
        Assert.Equal(new byte[] { 0x98, 0x01, 0x00 }, VibratorAlert());
        Assert.Equal(new byte[] { 0x94, 0x05, 0x01 }, LeAudioAlertConfirm(true));
        Assert.Equal(new byte[] { 0x48, 0x0C, 0x01, 0x01 }, LeaSetClassicOnlySetting(false));
        Assert.Equal(new byte[] { 0xF8, 0x09, 0x00 }, ResetSettingsOnly());
        Assert.Equal(new byte[] { 0xF4, 0x10, 0x00 }, HeadGestureTraining(true));
        Assert.Equal(new byte[] { 0xF4, 0x10, 0x01 }, HeadGestureTraining(false));
        Assert.Equal(new byte[] { 0xF8, 0x0D, 0x02, 0x01, 0x00 }, SetQuickAccess([0x01, 0x00]));
        Assert.Equal(new byte[] { 0xF8, 0x08, 0x00, 0x03, 0x04 }, SetCallSettings(true, 3, 4));
    }

    [Fact]
    public void Quick_access_capability_parses_and_rejects_truncation()
    {
        byte[] cap = [0xF1, 0x0D, 0x00, 0x00, 0x02, 0x01, 0x00, 0x02, 0x00, 0x01, 0x02, 0x00, 0x03, 0x00, 0x01, 0x07];
        var qa = ParseQuickAccessCapability(cap)!;
        Assert.Equal(2, qa.Gestures.Count);
        Assert.Equal(0x01, qa.Gestures[0].Action);
        Assert.Equal(new byte[] { 0x00, 0x01 }, qa.Gestures[0].Functions);
        Assert.Equal(new byte[] { 0x00, 0x01, 0x07 }, qa.Gestures[1].Functions);
        Assert.Null(ParseQuickAccessCapability(cap[..^1]));
        Assert.Null(ParseQuickAccessCapability([0xF1, 0x0D]));
        Assert.Equal(new byte[] { 0x01, 0x07 }, ParseQuickAccessParam([0xF7, 0x0D, 0x02, 0x01, 0x07]));
        Assert.Null(ParseQuickAccessParam([0xF7, 0x0D, 0x03, 0x01]));
    }

    [Fact]
    public void Alert_notifications_parse()
    {
        var fixedMsg = ParseAlertNtfy([0x99, 0x00, 0x07, 0x01])!;
        Assert.Equal((AlFixedMessage, (byte)0x07, (byte)0x01), (fixedMsg.Type, fixedMsg.Message, fixedMsg.ActionType));
        var flex = ParseAlertNtfy([0x99, 0x06, 0x0B, 0x02, 0x00, 0x01, 0x00])!;
        Assert.Equal(new byte[] { 0x00, 0x01 }, flex.Items);
        Assert.Equal(0x00, flex.ActionType);
        var lr = ParseAlertNtfy([0x99, 0x02, 0x01, 0x01])!;
        Assert.Equal(0x01, lr.DefaultSide);
        Assert.Null(ParseAlertNtfy([0x99, 0x06, 0x00, 0x05, 0x00]));
        Assert.Null(ParseAlertNtfy([0x99, 0x01, 0x00]));
        Assert.Null(ParseAlertNtfy([0x99, 0x09, 0x00, 0x00]));
    }

    [Fact]
    public void Alert_texts_are_readable()
    {
        Assert.Contains("multipoint", AlertMessageText(0x07));
        Assert.Equal("Caution: Bluetooth LE (GATT) to on.", AlertMessageText(32));
        Assert.Contains("0x3C", AlertMessageText(0x3C));
        Assert.Contains("Equalizer, DSEE", FlexibleMessageText(0x0B, [0x00, 0x01]));
        Assert.Contains("right side", LrSelectionText(0x01, 0x01));
        Assert.Contains("touch sensor", LrSelectionText(0x01, 0x01));
    }

    [Fact]
    public void Status_parsers_handle_short_payloads()
    {
        Assert.Equal("Left: good fit; best tip: Hybrid silicone M — Right: poor fit; best tip: Hybrid silicone L",
            ParseFitResult([0xFB, 0x06, 0x00, 0x01, 0x02, 0x02, 0x02, 0x03]));
        Assert.Null(ParseFitResult([0xFB, 0x06, 0x00]));
        Assert.Null(ParseFitProgress([0xF9, 0x06]));
        Assert.Equal("Normal", ParseSpecialModes([0x13, 0x06, 0x00]));
        Assert.Equal("Two-device connection (multipoint), Auracast receiver", ParseSpecialModes([0x13, 0x06, 0x02, 0x01, 0x08]));
        Assert.Null(ParseSpecialModes([0x13, 0x06, 0x02, 0x01]));
        Assert.Equal("1.2.3", ParseLengthPrefixedString([0x11, 0x09, 0x05, (byte)'1', (byte)'.', (byte)'2', (byte)'.', (byte)'3']));
        Assert.Null(ParseLengthPrefixedString([0x11, 0x09, 0x05, (byte)'1']));
        Assert.Contains("1 of 2", ParseLeaUnavailable([0x45, 0xFC, 0x00, 0x02, 0x01, 0x00, 0x02, 0x01]));
        Assert.Null(ParseCallStatus([0xF3, 0x08, 0x00]));
    }

    [Fact]
    public void Fit_test_builders_match_app_layout()
    {
        Assert.Equal(new byte[] { 0xF4, 0x06, 0x01, 0x01 }, FitDetectionMode(true, 1));
        Assert.Equal(new byte[] { 0xF4, 0x06, 0x00, 0x03 }, FitDetectionMode(false, 3));
        Assert.Equal(new byte[] { 0xF8, 0x06, 0x00, 0x00, 0x02, 0xFF }, FitOperation(FitOpStart, 0, 0x02, EarpieceNotDetermined));
        Assert.Equal(new byte[] { 0xF8, 0x06, 0x01, 0x02, 0x01, 0x03 }, FitOperation(FitOpCancel, 2, 0x01, 0x03));
        Assert.Equal(new byte[] { 0xF8, 0x06, 0x02, 0x00, 0x02, 0xFF }, FitOperation(FitOpStartForceful, 0, 0x02, 0xFF));
        Assert.Equal(new byte[] { 0xFA, 0x06 }, FitRequestResult());
    }

    [Fact]
    public void Fit_test_parsers_decode_and_reject_truncation()
    {
        var cap = ParseFitCapability([0xF1, 0x06, 0x0A, 0x02, 0x02, 0x03, 0x01, 0x02, 0x03, 0x01, 0x01, 0x02])!;
        Assert.Equal(0x0A, cap.DetectionTime);
        Assert.Equal(2, cap.Earpieces.Count);
        Assert.Equal((byte)0x02, cap.Earpieces[0].Series);
        Assert.Equal(new byte[] { 0x01, 0x02, 0x03 }, cap.Earpieces[0].Sizes);
        Assert.Equal(new byte[] { 0x02 }, cap.Earpieces[1].Sizes);
        Assert.Null(ParseFitCapability([0xF1, 0x06, 0x0A, 0x02, 0x02, 0x03, 0x01]));
        Assert.Null(ParseFitCapability([0xF1, 0x06, 0x0A]));

        Assert.Equal(new FitModeStatus(true, true, 3, 0), ParseFitModeStatus([0xF5, 0x06, 0x00, 0x01, 0x03, 0x00]));
        Assert.Null(ParseFitModeStatus([0xF5, 0x06, 0x00, 0x01, 0x03]));
        Assert.Equal(new FitProgress(0x01, 0x00, 3, 1, 0x02, 0x02), ParseFitProgressRecord([0xF9, 0x06, 0x01, 0x00, 0x03, 0x01, 0x02, 0x02]));

        Assert.Equal("Measuring — keep the earbuds in and stay still — tip 2 of 3: Hybrid silicone M",
            ParseFitProgress([0xF9, 0x06, 0x01, 0x00, 0x03, 0x01, 0x02, 0x02]));
        Assert.Equal("Not started (The left earbud doesn't seem to be in your ear)",
            ParseFitProgress([0xF9, 0x06, 0x00, 0x04, 0x01, 0x00, 0x02, 0xFF]));
        Assert.Equal("Left: good fit — Right: good fit", ParseFitResult([0xFD, 0x06, 0x00, 0x00, 0xFF, 0xFF, 0xFF, 0xFF]));

        var r = ParseFitResultRecord([0xFD, 0x06, 0x00, 0x01, 0x02, 0x02, 0x02, 0x03])!;
        Assert.True(r.LeftGood);
        Assert.False(r.RightGood);
        string msg = FitResultMessage(r);
        Assert.Contains("Right earbud: poor fit", msg);
        Assert.Contains("left: Hybrid silicone M, right: Hybrid silicone L", msg);
        Assert.StartsWith("Both earbuds fit well", FitResultMessage(r with { RightGood = true, LeftSize = 0xFF, RightSize = 0xFF }));
    }

    [Fact]
    public void Call_settings_builders_and_parsers()
    {
        Assert.Equal(new byte[] { 0xF4, 0x08, 0x00 }, CallSettingsMode(start: true));
        Assert.Equal(new byte[] { 0xF4, 0x08, 0x01 }, CallSettingsMode(start: false));
        Assert.Equal(new byte[] { 0xFC, 0x08, 0x00 }, CallSettingsTestSound());
        Assert.Equal(new byte[] { 0xF8, 0x08, 0x01, 0x02, 0x03 }, SetCallSettings(false, 2, 3));

        Assert.Equal((5, 4), ParseCallSettingsCapability([0xF1, 0x08, 0x05, 0x04]));
        Assert.Null(ParseCallSettingsCapability([0xF1, 0x08, 0x01, 0x04]));
        Assert.Null(ParseCallSettingsCapability([0xF1, 0x08, 0x05]));
        Assert.Equal(new CallSettingsParam(true, 3, 1), ParseCallSettingsParam([0xF7, 0x08, 0x00, 0x03, 0x01]));
        Assert.Null(ParseCallSettingsParam([0xF7, 0x08, 0x02, 0x03, 0x01]));
        Assert.Null(ParseCallSettingsParam([0xF7, 0x08, 0x00, 0x03]));
        Assert.Equal(new CallSettingsStatus(true, true, false, false), ParseCallSettingsStatus([0xF5, 0x08, 0x00, 0x01, 0x01, 0x01]));
        Assert.Equal("Not in a call; adjustment mode on; test sound available", ParseCallStatus([0xF3, 0x08, 0x00, 0x01, 0x00, 0x01]));
        Assert.Equal("Unavailable right now", ParseCallStatus([0xF3, 0x08, 0x01, 0x00, 0x00, 0x01]));
    }
}

public partial class V2PlatformFlowTests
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

    private sealed class Rig : IAsyncDisposable
    {
        public required V2Headset H { get; init; }
        public required ConcurrentQueue<byte[]> Received { get; init; }
        public required CancellationTokenSource Cts { get; init; }
        public List<HeadsetPrompt> Prompts { get; } = new();

        public bool Handle(params byte[] p) =>
            (bool)typeof(V2Headset).GetMethod("HandlePlatformMessage", Priv)!.Invoke(H, [new MdrMessage(DataType.DataMdr, p)])!;

        public Task Call(string method, params object[] args) => (Task)typeof(V2Headset).GetMethod(method, Priv)!.Invoke(H, args)!;

        public async Task Expect(string hex)
        {
            for (int i = 0; i < 200; i++)
            {
                if (Received.Any(p => Convert.ToHexString(p) == hex)) return;
                await Task.Delay(25);
            }
            Assert.Fail($"Expected {hex}; got {string.Join(" ", Received.Select(Convert.ToHexString))}");
        }

        public async Task<HeadsetPrompt> PromptAt(int index)
        {
            for (int i = 0; i < 200 && Prompts.Count <= index; i++) await Task.Delay(25);
            lock (Prompts) return Prompts[index];
        }

        public string Info(string key) => H.Infos.Single(i => i.Key == key).Text;

        public async ValueTask DisposeAsync() { Cts.Cancel(); await H.DisposeAsync(); }
    }

    private static async Task RunDevice(Stream device, Dictionary<string, byte[]> replies, ConcurrentQueue<byte[]> received, CancellationToken ct)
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
                    received.Enqueue(f.Payload);
                    if (replies.TryGetValue(Convert.ToHexString(f.Payload), out var r))
                        await device.WriteAsync(MdrFrameCodec.Encode(f.Type, seq, r), ct);
                }
            }
        }
        catch (OperationCanceledException) { }
    }

    private static Rig Start(Dictionary<string, byte[]> replies)
    {
        var a = new Pipe(); var b = new Pipe();
        var host = new DuplexStream(a.Reader.AsStream(), b.Writer.AsStream());
        var device = new DuplexStream(b.Reader.AsStream(), a.Writer.AsStream());
        var cts = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        var received = new ConcurrentQueue<byte[]>();
        _ = RunDevice(device, replies, received, cts.Token);
        var session = new MdrSession(host);
        session.Start();
        var rig = new Rig { H = new V2Headset(session), Received = received, Cts = cts };
        rig.H.PromptRequested += p => { lock (rig.Prompts) rig.Prompts.Add(p); };
        return rig;
    }

    private static Dictionary<string, byte[]> FitScript() => new()
    {
        ["F006"] = [0xF1, 0x06, 0x0A, 0x01, 0x02, 0x03, 0x01, 0x02, 0x03],
        ["FA06"] = [0xFB, 0x06, 0x01, 0x00, 0xFF, 0xFF, 0xFF, 0xFF],
        ["F206"] = [0xF3, 0x06, 0x00, 0x00, 0x00, 0x00],
        ["F4060101"] = [0xF5, 0x06, 0x00, 0x01, 0x01, 0x00],
        ["F4060103"] = [0xF5, 0x06, 0x00, 0x01, 0x03, 0x00],
    };

    [Fact]
    public async Task Single_fit_test_enters_mode_starts_and_reports_result()
    {
        await using var rig = Start(FitScript());
        await rig.Call("PlatInitFitAsync", rig.Cts.Token);
        Assert.Equal("Left: poor fit — Right: good fit", rig.Info("plat:fit"));
        Assert.Contains(rig.H.Actions, a => a.Key == "plat:fit:compare");
        var start = rig.H.Actions.Single(a => a.Key == "plat:fit:start");
        Assert.Contains("test sound", start.Description);
        Assert.NotNull(start.ConfirmText);

        await rig.H.RunActionAsync(start);
        await rig.Expect("F4060101");
        await rig.Expect("F806000002FF");

        Assert.True(rig.Handle(0xF9, 0x06, 0x01, 0x00, 0x01, 0x00, 0x02, 0xFF));
        Assert.StartsWith("Measuring", rig.Info("plat:fit:progress"));
        Assert.True(rig.Handle(0xFD, 0x06, 0x00, 0x01, 0xFF, 0xFF, 0xFF, 0xFF));
        await rig.Expect("F4060001");
        Assert.Equal("Left: good fit — Right: poor fit", rig.Info("plat:fit"));
        var done = await rig.PromptAt(0);
        Assert.Contains("Right earbud: poor fit", done.Message);
        for (int i = 0; i < 200 && !rig.Info("plat:fit:progress").StartsWith("Completed"); i++) await Task.Delay(25);
        Assert.StartsWith("Completed", rig.Info("plat:fit:progress"));
    }

    [Fact]
    public async Task Not_worn_error_offers_start_anyway()
    {
        await using var rig = Start(FitScript());
        await rig.Call("PlatInitFitAsync", rig.Cts.Token);
        await rig.H.RunActionAsync(rig.H.Actions.Single(a => a.Key == "plat:fit:start"));
        await rig.Expect("F806000002FF");

        Assert.True(rig.Handle(0xF9, 0x06, 0x00, 0x06, 0x01, 0x00, 0x02, 0xFF));
        var ask = await rig.PromptAt(0);
        Assert.True(ask.AskYesNo);
        Assert.Contains("Neither earbud", ask.Message);
        await ask.Respond!(true, CancellationToken.None);
        await rig.Expect("F806020002FF");

        await rig.H.RunActionAsync(rig.H.Actions.Single(a => a.Key == "plat:fit:stop"));
        await rig.Expect("F806010002FF");
        await rig.Expect("F4060001");
        Assert.Equal("Stopped", rig.Info("plat:fit:progress"));
    }

    [Fact]
    public async Task Tip_comparison_measures_each_size_then_shows_best()
    {
        await using var rig = Start(FitScript());
        await rig.Call("PlatInitFitAsync", rig.Cts.Token);
        await rig.H.RunActionAsync(rig.H.Actions.Single(a => a.Key == "plat:fit:compare"));
        await rig.Expect("F4060103");

        for (int i = 0; i < 3; i++)
        {
            var step = await rig.PromptAt(i);
            Assert.Contains($"Step {i + 1} of 3", step.Message);
            await step.Respond!(true, CancellationToken.None);
            await rig.Expect($"F80600{i:X2}02{i + 1:X2}");
            Assert.True(rig.Handle(0xF9, 0x06, 0x01, 0x00, 0x03, (byte)i, 0x02, (byte)(i + 1)));
            bool last = i == 2;
            Assert.True(rig.Handle(0xFD, 0x06, 0x00, 0x00, 0x02, 0x02, last ? (byte)0x02 : (byte)0xFF, last ? (byte)0x03 : (byte)0xFF));
        }
        await rig.Expect("F4060003");
        var result = await rig.PromptAt(3);
        Assert.Contains("left: Hybrid silicone M, right: Hybrid silicone L", result.Message);
    }

    [Fact]
    public async Task Fit_status_notifications_toggle_availability_and_headset_exit()
    {
        await using var rig = Start(FitScript());
        await rig.Call("PlatInitFitAsync", rig.Cts.Token);
        Assert.True(rig.Handle(0xF5, 0x06, 0x01, 0x00, 0x00, 0x00));
        Assert.False(rig.H.Actions.Single(a => a.Key == "plat:fit:start").Enabled);
        Assert.True(rig.Handle(0xF5, 0x06, 0x00, 0x00, 0x00, 0x00));
        Assert.True(rig.H.Actions.Single(a => a.Key == "plat:fit:start").Enabled);

        await rig.H.RunActionAsync(rig.H.Actions.Single(a => a.Key == "plat:fit:start"));
        await rig.Expect("F806000002FF");
        Assert.True(rig.Handle(0xF5, 0x06, 0x00, 0x00, 0x01, 0x01));
        Assert.Equal("Stopped by the headset (error)", rig.Info("plat:fit:progress"));
        Assert.True(rig.Handle(0xFD, 0x06, 0x00, 0x00, 0xFF, 0xFF, 0xFF, 0xFF));
        Assert.Empty(rig.Prompts);
    }

    [Fact]
    public async Task Call_settings_expose_levels_adjustment_mode_and_test_sound()
    {
        await using var rig = Start(new()
        {
            ["F608"] = [0xF7, 0x08, 0x00, 0x03, 0x01],
            ["F008"] = [0xF1, 0x08, 0x05, 0x04],
            ["F208"] = [0xF3, 0x08, 0x00, 0x00, 0x01, 0x01],
        });
        await rig.Call("PlatInitCallSettingsAsync", rig.Cts.Token);
        var h = rig.H;
        Assert.True(h.Toggles.Single(t => t.Key == "plat:call").Value);
        var a = h.Sliders.Single(s => s.Key == "plat:call:a");
        Assert.Equal((0, 4, 3), (a.Min, a.Max, a.Value));
        Assert.Equal("4 of 5", a.Format!(3));
        Assert.Equal((0, 3, 1), (h.Sliders.Single(s => s.Key == "plat:call:b").Min, h.Sliders.Single(s => s.Key == "plat:call:b").Max,
            h.Sliders.Single(s => s.Key == "plat:call:b").Value));
        var mode = h.Toggles.Single(t => t.Key == "plat:call:mode");
        var test = h.Actions.Single(x => x.Key == "plat:call:test");
        Assert.False(mode.Value);
        Assert.False(test.Enabled);
        Assert.Equal("Not in a call; adjustment mode off; test sound unavailable", rig.Info("plat:call:status"));

        await h.SetSliderAsync(a, 4);
        await rig.Expect("F808000401");
        await h.SetToggleAsync(mode, true);
        await rig.Expect("F40800");
        Assert.True(rig.Handle(0xF5, 0x08, 0x00, 0x01, 0x00, 0x01));
        Assert.True(mode.Value);
        Assert.True(test.Enabled);
        await h.RunActionAsync(test);
        await rig.Expect("FC0800");
        Assert.True(rig.Handle(0xFD, 0x08, 0x00));
        await h.SetToggleAsync(mode, false);
        await rig.Expect("F40801");

        Assert.True(rig.Handle(0xF9, 0x08, 0x01, 0x02, 0x03));
        Assert.False(h.Toggles.Single(t => t.Key == "plat:call").Value);
        Assert.Equal(2, a.Value);
        Assert.True(rig.Handle(0xF5, 0x08, 0x00, 0x00, 0x01, 0x00));
        Assert.False(test.Enabled);
        Assert.StartsWith("In a call", rig.Info("plat:call:status"));
    }
}

public class V2PlatformHeadsetTests
{
    private static readonly MethodInfo Handle = typeof(V2Headset).GetMethod("HandlePlatformMessage", BindingFlags.NonPublic | BindingFlags.Instance)!;

    private static (V2Headset Headset, List<HeadsetPrompt> Prompts) Create()
    {
        var h = new V2Headset(new MdrSession(Stream.Null));
        var prompts = new List<HeadsetPrompt>();
        h.PromptRequested += prompts.Add;
        return (h, prompts);
    }

    private static bool Send(V2Headset h, params byte[] payload) =>
        (bool)Handle.Invoke(h, [new MdrMessage(DataType.DataMdr, payload)])!;

    private static string Info(V2Headset h, string key) => h.Infos.Single(i => i.Key == key).Text;

    [Fact]
    public void Common_notifications_update_status_lines()
    {
        var (h, _) = Create();
        Assert.True(Send(h, 0x15, 0x02, 0x10));
        Assert.Equal("LDAC", Info(h, "plat:codec"));
        Assert.True(Send(h, 0x15, 0x02, 0x02));
        Assert.Equal("AAC", Info(h, "plat:codec"));
        Assert.True(Send(h, 0x15, 0x03, 0x02, 0x01));
        Assert.StartsWith("DSEE Extreme: active", Info(h, "plat:dsee"));
        Assert.True(Send(h, 0x13, 0x01, 0x01, 0x00));
        Assert.Equal("Left: connected, Right: not connected", Info(h, "plat:lr"));
        Assert.Single(h.Infos, i => i.Key == "plat:codec");
    }

    [Fact]
    public void Fixed_alert_raises_prompt_with_the_right_answer_mode()
    {
        var (h, prompts) = Create();
        Assert.True(Send(h, 0x99, 0x00, 0x07, 0x01));
        var p = Assert.Single(prompts);
        Assert.True(p.AskYesNo);
        Assert.NotNull(p.Respond);
        Assert.Contains("multipoint", p.Message);

        Assert.True(Send(h, 0x99, 0x06, 0x0B, 0x01, 0x02, 0x00));
        Assert.False(prompts[1].AskYesNo);
        Assert.Contains("Speak-to-Chat", prompts[1].Message);

        Assert.True(Send(h, 0x99, 0x02, 0x00, 0x00));
        Assert.True(prompts[2].AskYesNo);
        Assert.Contains("left side", prompts[2].Message);
    }

    [Fact]
    public void Malformed_messages_are_consumed_without_throwing()
    {
        var (h, prompts) = Create();
        Assert.True(Send(h, 0x99, 0x06, 0x00, 0x09, 0x00));
        Assert.True(Send(h, 0x15, 0x01));
        Assert.True(Send(h, 0x45, 0x00, 0x00));
        Assert.True(Send(h, 0xF9, 0x06, 0x01));
        Assert.Empty(prompts);
        Assert.Empty(h.Infos);
    }

    [Fact]
    public void Lea_and_system_notifications_update_infos_and_prompts()
    {
        var (h, prompts) = Create();
        Assert.True(Send(h, 0x45, 0x00, 0x00, 0x03, 0x02));
        Assert.Equal("Left: streaming via LE Audio; Right: streaming via Classic Bluetooth (A2DP)", Info(h, "plat:lea:stream"));
        Assert.True(Send(h, 0x43, 0xF5, 0x00));
        Assert.Equal("Not available while LE Audio is prioritised", Info(h, "plat:lea:F5"));
        Assert.True(Send(h, 0xF9, 0x10, 0x00));
        Assert.StartsWith("Nod", Info(h, "plat:hgt:last"));
        Assert.True(Send(h, 0xF9, 0x09, 0x00));
        Assert.Contains("reset", Assert.Single(prompts).Message);
        Assert.True(Send(h, 0x95, 0x05, 0x00));
        Assert.Equal("LE Audio", prompts[1].Title);
        Assert.True(Send(h, 0x95, 0x05, 0x00));
        Assert.Equal(2, prompts.Count);
    }

    [Fact]
    public void Messages_owned_by_other_code_are_not_consumed()
    {
        var (h, _) = Create();
        Assert.False(Send(h, 0xF9, 0x0F, 0x00));
        Assert.False(Send(h, 0xF5, 0x02, 0x00, 0x01));
        Assert.False(Send(h, 0x69, 0x17, 0x01));
        Assert.False(Send(h, 0x29, 0x0B, 0x00, 0x00));
        Assert.Equal("Active", Info(h, "plat:bsm:effect"));
        Assert.False((bool)Handle.Invoke(h, [new MdrMessage(DataType.DataMdrNo2, [0x15, 0x02, 0x10])])!);
    }

    [Fact]
    public void LeaRestriction_MapsToSettingKeys()
    {
        Assert.Contains("plat:qa:", V2PlatformCodec.LeaRestrictedKeys(0xFC));
        Assert.Equal(["peers"], V2PlatformCodec.LeaRestrictedKeys(0xF7));
        Assert.Contains("Classic Bluetooth only", V2PlatformCodec.LeaRestrictionNote(0x00));
        Assert.Equal("Can't be used with an LE Audio connection.", V2PlatformCodec.LeaRestrictionNote(0x01));
    }
}
