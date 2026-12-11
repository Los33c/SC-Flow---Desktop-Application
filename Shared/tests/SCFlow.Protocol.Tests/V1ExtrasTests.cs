using System.Reflection;
using System.Text;
using SCFlow.Protocol.Device;
using SCFlow.Protocol.Device.V1;
using SCFlow.Protocol.Transport;
using Xunit;
using X = SCFlow.Protocol.Device.V1.V1ExtrasCodec;

namespace SCFlow.Protocol.Tests;

public class V1ExtrasTests
{
    private static byte[] H(string hex) => Convert.FromHexString(hex.Replace(" ", ""));
    private static string Hex(byte[] b) => Convert.ToHexString(b);

    private static byte[] Addr(string a) => Encoding.ASCII.GetBytes(a);

    [Fact]
    public void Upscaling_indicator_parses_and_labels()
    {
        Assert.Equal(((byte)0x02, (byte)0x01), X.ParseUpscalingIndicator(H("17 00 02 01")));
        Assert.Equal("DSEE Extreme: Active", X.UpscalingIndicatorText(0x02, 0x01));
        Assert.StartsWith("DSEE HX: Off", X.UpscalingIndicatorText(0x00, 0x00));
        Assert.Null(X.ParseUpscalingIndicator(H("17 00 02")));
        Assert.Null(X.ParseUpscalingIndicator(H("18 00 02 01")));
    }

    [Fact]
    public void LeftRight_connection_parses()
    {
        Assert.Equal((true, false), X.ParseLeftRightConnection(H("27 01 01 00")));
        Assert.Equal("Left: connected, Right: not connected", X.LeftRightConnectionText(true, false));
        Assert.Null(X.ParseLeftRightConnection(H("27 02 01 00")));
        Assert.Null(X.ParseLeftRightConnection(H("27 01 01")));
    }

    [Fact]
    public void Bluetooth_device_info_validates_address()
    {
        byte[] ok = [0x1D, 0x00, 17, .. Addr("AC:80:0A:12:34:56")];
        Assert.Equal("AC:80:0A:12:34:56", X.ParseBluetoothDeviceInfo(ok)!.Value.Value);
        byte[] bad = [0x1D, 0x00, 5, .. Addr("hello")];
        Assert.Equal("", X.ParseBluetoothDeviceInfo(bad)!.Value.Value);
        Assert.Equal("AB", X.ParseBluetoothDeviceInfo([0x1D, 0x01, 40, (byte)'A', (byte)'B'])!.Value.Value);
        Assert.Equal("", X.ParseBluetoothDeviceInfo(H("1D 00"))!.Value.Value);
        Assert.Null(X.ParseBluetoothDeviceInfo(H("1D")));
    }

    [Fact]
    public void Codec_text_for_empty_codec() => Assert.Equal("Not streaming", X.CodecText(""));

    [Fact]
    public void Vpt_capability_uses_device_names_and_fallbacks()
    {
        byte[] p = [0x41, 0x01, 0x03, 0x00, 0x00, 0x02, 0x05, .. Encoding.UTF8.GetBytes("Arena"), 0x04, 0x00];
        var list = X.ParseVptCapability(p)!;
        Assert.Equal(new[] { "Off", "Arena", "Club" }, list.Select(c => c.Label));
        Assert.Equal(new byte[] { 0, 2, 4 }, list.Select(c => c.Value));
    }

    [Fact]
    public void Vpt_capability_truncated_does_not_throw()
    {
        var list = X.ParseVptCapability(H("41 01 05 01 09 41"))!;
        Assert.Single(list);
        Assert.Equal("A", list[0].Label);
        Assert.Null(X.ParseVptCapability(H("41 02 01")));
    }

    [Fact]
    public void Vpt_params_and_status()
    {
        Assert.Equal("400101", Hex(X.GetVptCapability(0x01)));
        Assert.Equal("480211", Hex(X.SetVptParam(0x02, 0x11)));
        Assert.Equal(((byte)0x02, (byte)0x12), X.ParseVptParam(H("49 02 12")));
        Assert.Null(X.ParseVptParam(H("49 03 12")));
        Assert.Equal(((byte)0x01, true), X.ParseVptStatus(H("45 01 00")));
        Assert.Equal(((byte)0x01, false), X.ParseVptStatus(H("43 01 01")));
        Assert.Equal(6, X.SoundPositionChoices.Count);
    }

    [Fact]
    public void Sense_and_optimizer_commands()
    {
        Assert.Equal("74010001", Hex(X.SenseStart()));
        Assert.Equal("84010001", Hex(X.OptimizerControl(true)));
        Assert.Equal("84010000", Hex(X.OptimizerControl(false)));
    }

    [Fact]
    public void Optimizer_status_and_result()
    {
        Assert.Equal((true, (byte)0x10), X.ParseOptimizerStatus(H("85 01 00 10")));
        Assert.True(X.OptimizerRunning(0x10));
        Assert.False(X.OptimizerRunning(0x11));
        Assert.Equal("Optimization finished", X.OptimizerStatusText(0x11));
        Assert.Null(X.ParseOptimizerStatus(H("85 01 00")));

        var r = X.ParseOptimizerResult(H("89 01 01 01 01 09"))!.Value;
        Assert.Equal("Personal: measured, Air pressure: 0.9 atm", X.OptimizerResultText(r.HasPersonal, r.Personal, r.HasBarometric, r.Barometric));
        Assert.Equal("Air pressure: 1.0 atm", X.OptimizerResultText(false, 0, true, 0x0A));
        Assert.Contains("unknown", X.OptimizerResultText(true, 0x05, false, 0));
        Assert.Null(X.ParseOptimizerResult(H("87 01 01 01 01")));

        var cap = X.ParseOptimizerCapability(H("81 01 0F 01 05 01 05"))!;
        Assert.Equal(15, cap.OptimizationTime);
        Assert.True(cap.HasBarometric);
    }

    [Fact]
    public void Alert_commands_and_texts()
    {
        Assert.Equal("940100", Hex(X.EnableFixedMessageAlerts()));
        Assert.Equal("98010601", Hex(X.AlertReply(0x06, true)));
        Assert.Equal("98010100", Hex(X.AlertReply(0x01, false)));
        Assert.Equal("980200", Hex(X.VibratorAlert()));
        Assert.Equal(((byte)0x07, (byte)0x01), X.ParseAlert(H("99 01 07 01")));
        Assert.Null(X.ParseAlert(H("99 02 07 01")));
        Assert.Null(X.ParseAlert(H("99 01 07")));
        for (byte m = 0; m <= 0x09; m++)
        {
            var (title, msg) = X.AlertText(m, true);
            Assert.False(string.IsNullOrWhiteSpace(title));
            Assert.False(string.IsNullOrWhiteSpace(msg));
        }
        Assert.EndsWith("?", X.AlertText(0x01, true).Message);
        Assert.EndsWith(".", X.AlertText(0x01, false).Message);
    }

    [Fact]
    public void Training_basic_messages()
    {
        Assert.Equal((byte)0x01, X.ParseTrainingCapability(H("B1 01 00 01")));
        Assert.Equal(true, X.ParseTrainingStatus(H("B5 01 00")));
        Assert.Equal(false, X.ParseTrainingParam(H("B9 01 00 00")));
        Assert.Equal(true, X.ParseTrainingParam(H("B7 01 00 01")));
        Assert.Equal("B8010001", Hex(X.SetTrainingMode(true)));
        Assert.Equal("BC0101", Hex(X.TrainingReset()));
        Assert.Equal("BC012016" + "00", Hex(X.SetTrainingEq(0x16)));
        Assert.Equal("BA0110", Hex(X.GetTrainingEx(0x10)));
    }

    [Fact]
    public void Training_ex_parses_each_layout()
    {
        var nc = X.ParseTrainingEx(H("BD 01 10 11 02 02 01 00 00"))!.Value;
        Assert.Equal(0x10, nc.ExType);
        Assert.Equal(X.TmNc, X.TrainingNcAsmValue(nc.NcAsm!));

        var asm = X.ParseTrainingEx(H("BB 01 12 01 01 01 0A"))!.Value;
        Assert.Equal(X.TmAmbientVoice, X.TrainingNcAsmValue(asm.NcAsm!));

        var eq = X.ParseTrainingEx(H("BB 01 20 16 05 0A 0A 0A 0A 0A"))!.Value;
        Assert.Equal((byte)0x16, eq.EqPreset);

        var shortNc = X.ParseTrainingEx(H("BB 01 10 11 02"))!.Value;
        Assert.Null(shortNc.NcAsm);
        Assert.Null(X.ParseTrainingEx(H("BB 02 10")));
    }

    [Fact]
    public void Training_ncasm_set_builds_expected_bytes()
    {
        var cur = new X.TrainingNcAsm(0x11, 0x02, 0x00, 0x01, 0x00, 0x0C);
        Assert.Equal("BC0110110202010000", Hex(X.SetTrainingNcAsm(true, cur, X.TmNc, 10)));
        Assert.Equal("BC011011020001010C", Hex(X.SetTrainingNcAsm(true, cur, X.TmAmbientVoice, 10)));
        Assert.Equal("BC011000020001000C", Hex(X.SetTrainingNcAsm(true, cur, X.TmOff, 10)));
        var asmOnly = new X.TrainingNcAsm(0x01, 0, 0, 0x00, 0x00, 0x00);
        Assert.Equal("BC0112010000" + "01", Hex(X.SetTrainingNcAsm(false, asmOnly, X.TmAmbient, 10)));
        var zeroLevel = cur with { AsmLevel = 0 };
        Assert.Equal("BC011011020001000A", Hex(X.SetTrainingNcAsm(true, zeroLevel, X.TmAmbient, 10)));
    }

    [Fact]
    public void Peripheral_device_list_parses()
    {
        byte[] p =
        [
            0x37, 0x01, 0x02,
            .. Addr("AA:BB:CC:DD:EE:01"), 0x01, 0x05, .. Encoding.UTF8.GetBytes("Phone"),
            .. Addr("AA:BB:CC:DD:EE:02"), 0x00, 0x02, .. Encoding.UTF8.GetBytes("PC"),
            0x01,
        ];
        var list = X.ParsePeripheralDeviceList(p)!;
        Assert.Equal(2, list.Count);
        Assert.Equal(new PeerDevice("AA:BB:CC:DD:EE:01", "Phone", true, true), list[0]);
        Assert.Equal(new PeerDevice("AA:BB:CC:DD:EE:02", "PC", false, false), list[1]);
    }

    [Fact]
    public void Peripheral_device_list_rejects_truncation()
    {
        byte[] p = [0x39, 0x01, 0x01, .. Addr("AA:BB:CC:DD:EE:01"), 0x01, 0x09, (byte)'x'];
        Assert.Null(X.ParsePeripheralDeviceList(p));
        Assert.Null(X.ParsePeripheralDeviceList(H("39 01")));
        Assert.Empty(X.ParsePeripheralDeviceList(H("39 01 00 00"))!);
    }

    [Fact]
    public void Peripheral_manage_and_results()
    {
        var b = X.ManagePeer("aa:bb:cc:dd:ee:ff", PeerAction.Unpair);
        Assert.Equal(21, b.Length);
        Assert.Equal("3C010002", Hex(b[..4]));
        Assert.Equal("AA:BB:CC:DD:EE:FF", Encoding.ASCII.GetString(b, 4, 17));
        Assert.Throws<ArgumentException>(() => X.ManagePeer("nope", PeerAction.Connect));

        byte[] ntfy = [0x3D, 0x01, 0x00, 0x10, .. Addr("AA:BB:CC:DD:EE:FF")];
        var r = X.ParsePeripheralResult(ntfy)!.Value;
        Assert.Equal((byte)0x10, r.Result);
        Assert.Equal("AA:BB:CC:DD:EE:FF", r.Address);
        Assert.True(X.PeripheralResultIsSuccess(0x20));
        Assert.False(X.PeripheralResultIsSuccess(0x11));
        Assert.Equal("Unpair failed", X.PeripheralResultText(0x21));
        Assert.Equal(((int)4, (int)2), X.ParsePeripheralCapability(H("31 01 04 02 00")));
    }

    [Fact]
    public void Voice_guidance_language()
    {
        Assert.Equal(new byte[] { 0x01, 0x0B }, X.ParseVoiceGuidanceLanguages(H("41 01 01 01 02 01 0B")));
        Assert.Null(X.ParseVoiceGuidanceLanguages(H("41 01 01 00")));
        Assert.Equal((byte)0x0B, X.ParseVoiceGuidanceLanguage(H("47 01 02 0B")));
        Assert.Null(X.ParseVoiceGuidanceLanguage(H("47 01 01 01")));
        Assert.Equal("Japanese", X.LanguageName(0x0B));
        Assert.Equal("Language 0x77", X.LanguageName(0x77));
    }

    private static (V1Headset Headset, Func<MdrMessage, bool> Handle) CreateHeadset()
    {
        var hs = new V1Headset(new MdrSession(new MemoryStream()));
        var mi = typeof(V1Headset).GetMethod("HandleExtrasMessage", BindingFlags.Instance | BindingFlags.NonPublic)!;
        return (hs, m => (bool)mi.Invoke(hs, [m])!);
    }

    [Fact]
    public void Hooks_have_the_contracted_signatures()
    {
        var t = typeof(V1Headset);
        var init = t.GetMethod("InitExtrasAsync", BindingFlags.Instance | BindingFlags.NonPublic)!;
        Assert.Equal(typeof(Task), init.ReturnType);
        Assert.Equal(new[] { typeof(CancellationToken) }, init.GetParameters().Select(p => p.ParameterType));
        var handle = t.GetMethod("HandleExtrasMessage", BindingFlags.Instance | BindingFlags.NonPublic)!;
        Assert.Equal(typeof(bool), handle.ReturnType);
        Assert.Equal(new[] { typeof(MdrMessage) }, handle.GetParameters().Select(p => p.ParameterType));
    }

    [Fact]
    public void Handler_updates_infos_and_raises_alert_prompts()
    {
        var (hs, handle) = CreateHeadset();
        Assert.True(handle(new MdrMessage(DataType.DataMdr, H("17 00 00 01"))));
        Assert.Equal("DSEE HX: Active", hs.Infos.Single(i => i.Key == "v1x:upscaling").Text);
        Assert.True(handle(new MdrMessage(DataType.DataMdr, H("27 01 00 01"))));
        Assert.Contains("Right: connected", hs.Infos.Single(i => i.Key == "v1x:lr").Text);
        Assert.True(handle(new MdrMessage(DataType.DataMdr, H("89 01 01 01 01 08"))));
        Assert.Contains("0.8 atm", hs.Infos.Single(i => i.Key == "v1x:opt:result").Text);

        HeadsetPrompt? prompt = null;
        hs.PromptRequested += p => prompt = p;
        Assert.True(handle(new MdrMessage(DataType.DataMdr, H("99 01 06 01"))));
        Assert.NotNull(prompt);
        Assert.True(prompt!.AskYesNo);
        Assert.NotNull(prompt.Respond);
        Assert.True(handle(new MdrMessage(DataType.DataMdr, H("99 01 04 00"))));
        Assert.False(prompt.AskYesNo);
        Assert.NotNull(prompt.Respond);
    }

    [Fact]
    public void Handler_tolerates_short_and_foreign_messages()
    {
        var (hs, handle) = CreateHeadset();
        foreach (var hex in new[] { "17", "17 00", "27 01", "85 01", "89 01 01", "99 01", "B9 01", "BD 01", "45 01", "49 01" })
            handle(new MdrMessage(DataType.DataMdr, H(hex)));
        Assert.False(handle(new MdrMessage(DataType.DataMdr, H("13 00 50 00"))));
        Assert.False(handle(new MdrMessage(DataType.DataMdrNo2, H("49 01 01 01"))));
        Assert.Empty(hs.Infos);
    }

    [Fact]
    public void Handler_applies_paired_device_notification()
    {
        var (hs, handle) = CreateHeadset();
        byte[] p = [0x39, 0x01, 0x01, .. Addr("AA:BB:CC:DD:EE:01"), 0x01, 0x05, .. Encoding.UTF8.GetBytes("Phone"), 0x01];
        Assert.True(handle(new MdrMessage(DataType.DataMdrNo2, p)));
        Assert.Equal("Phone", Assert.Single(hs.PairedDevices).Name);
    }
}
