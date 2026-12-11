using System.Text;
using SCFlow.Protocol.Device.V2;
using AC = SCFlow.Protocol.Device.V2.V2AuracastCodec;
using C = SCFlow.Protocol.Device.V2.V2Table2Codec;
using static SCFlow.Protocol.Device.V2.V2SoundCodec;

namespace SCFlow.Protocol.Tests;

public class V2SoundConnect1340CodecTests
{
    private const string A1 = "AA:BB:CC:DD:EE:01";

    [Fact]
    public void Ult_type_b_is_preferred_and_carries_the_ult_byte()
    {
        Assert.Equal((byte)0x5C, V2Codec.EqFunctionMap[0].Function);
        Assert.Equal(V2Codec.EqPresetUltB, V2Codec.EqFunctionMap[0].Inquired);

        var set = V2Codec.SetEqPreset(V2Codec.EqPresetUltB, 0xA0, [10, 12, 8], ult: 0x01);
        Assert.Equal(new byte[] { 0x58, 0x05, 0xA0, 0x01, 0x03, 10, 12, 8 }, set);
        var (preset, levels) = V2Codec.ParseEqPresetParam(set)!.Value;
        Assert.Equal((byte)0xA0, preset);
        Assert.Equal(new[] { 10, 12, 8 }, levels);

        var u = ParsePresetUltParam([0x59, 0x05, 0x10, 0x01, 0x02, 3, 4])!.Value;
        Assert.Equal(((byte)0x10, (byte)0x01), (u.Preset, u.Ult));
        Assert.Equal(new byte[] { 0x58, 0x05, 0x10, 0x00, 0x02, 3, 4 }, SetPresetUlt(0x10, 0x00, [3, 4], V2Codec.EqPresetUltB));
    }

    [Fact]
    public void Ult_type_b_capability_has_no_ult2_step_byte()
    {
        var (bands, steps, presets) = V2Codec.ParseEqPresetCapability([0x51, 0x05, 0x05, 0x15, 0x01, 0x10, 0x00]);
        Assert.Equal((5, 21), (bands, steps));
        Assert.Equal((byte)0x10, Assert.Single(presets).Id);
    }

    [Fact]
    public void Ult_type_b_band_info_types_are_labelled_like_hz_and_khz()
    {
        byte[] p = [0x5B, 0x05, 2, 0x21, 0x01, 0x90, 0x22, 0x00, 0x10];
        Assert.Equal(["400", "16k"], V2Codec.ParseEqExtendedInfo(p).Select(b => b.Label));
    }

    [Fact]
    public void Peri_type4_uses_the_class_of_device_layouts()
    {
        Assert.Equal(8, C.ParsePeriCapability([0x31, 0x04, 0x08, 0x02, 0x00])!.MaxPaired);
        byte[] list = [0x37, 0x04, 0x01, .. Encoding.ASCII.GetBytes(A1), 0x01, 0x5A, 0x02, 0x0C, 0x02, (byte)'P', (byte)'C', 0x01];
        var d = Assert.Single(C.ParseDeviceList(list)!);
        Assert.Equal((0x5A020Cu, "PC", true), (d.ClassOfDevice, d.Name, d.IsPlaybackSource));
        var r = C.ParsePeriExtNotify([0x3D, 0x04, 0x01, 0x10, .. Encoding.ASCII.GetBytes(A1)])!;
        Assert.True(r.Success);
    }

    [Fact]
    public void Peri_status_reads_the_disable_reason_for_type4_only()
    {
        var s = C.ParsePeriStatus([0x35, 0x04, 0x00, 0x01, 0x07])!;
        Assert.Equal((false, false, (byte?)0x07), (s.InquiryScan, s.Enabled, s.DisableReason));
        Assert.Equal("Unavailable while receiving an Auracast broadcast", C.PeriStatusText(s));

        Assert.Equal("Pairing mode: waiting for a new device", C.PeriStatusText(C.ParsePeriStatus([0x33, 0x04, 0x01, 0x00, 0x00])!));
        Assert.Equal("Available", C.PeriStatusText(C.ParsePeriStatus([0x33, 0x02, 0x00, 0x00])!));
        Assert.Null(C.ParsePeriStatus([0x33, 0x02, 0x00, 0x00])!.DisableReason);

        Assert.Null(C.ParsePeriStatus([0x35, 0x04, 0x00, 0x01]));
        Assert.Null(C.ParsePeriStatus([0x35, 0x01, 0x00, 0x00]));
        Assert.Equal(new byte[] { 0x34, 0x04, 0x01, 0x00 }, C.SetPeriPairingMode(0x04, true));
        Assert.Equal(new byte[] { 0x34, 0x00, 0x00, 0x00 }, C.SetPeriPairingMode(0x00, false));
    }

    [Fact]
    public void Auracast_new_scan_statuses_have_text()
    {
        Assert.Equal(AC.ScanStoppedExclusive, AC.ParseScanStatus([0x79, 0x07, 0x04]));
        Assert.StartsWith("Search stopped: another headset function", AC.ScanStatusText(AC.ScanStoppedExclusive));
        Assert.StartsWith("Search stopped for now", AC.ScanStatusText(AC.ScanStoppedTemporary));
        Assert.Equal("Search status 0x06", AC.ScanStatusText(0x06));
    }
}

public partial class V2SoundHeadsetTests
{
    [Fact]
    public async Task Ult_type_b_offers_off_and_ult_and_reads_its_error_status()
    {
        var (h, sets, cts) = await StartAs("WH-ULT", new()
        {
            ["5605"] = [0x57, 0x05, 0x10, 0x01, 0x03, 10, 11, 12],
            ["5205"] = [0x53, 0x05, 0x01, 0x01, 0x02],
        }, 0x5C, 0x53);
        try
        {
            var ult = h.Choices.Single(c => c.Key == "snd:eq:ult");
            Assert.Equal(new byte[] { 0x00, 0x01 }, ult.Options.Select(o => o.Value));
            Assert.Equal((byte)0x01, ult.Value);
            Assert.Equal(ReasonsText(false, [0x02], EqDisableReason), h.Infos.Single(i => i.Key == "snd:eq:err").Text);

            await h.SetChoiceAsync(ult, 0x00);
            for (int i = 0; i < 200 && sets.IsEmpty; i++) await Task.Delay(25);
            Assert.Equal("5805000000", Convert.ToHexString(Assert.Single(sets)));

            Assert.False(Handle(h, 0x59, 0x05, 0x10, 0x01, 0x03, 1, 2, 3));
            Assert.Equal((byte)0x01, ult.Value);
            Assert.True(Handle(h, 0x55, 0x05, 0x00, 0x00));
            Assert.Equal(ReasonsText(true, [], EqDisableReason), h.Infos.Single(i => i.Key == "snd:eq:err").Text);
        }
        finally { cts.Cancel(); await h.DisposeAsync(); }
    }
}

public partial class V2PlatformFlowTests
{
    [Fact]
    public async Task Peri_type4_shows_why_adding_devices_is_blocked_and_pairs_with_type4()
    {
        await using var rig = Start(new()
        {
            ["3004"] = [0x31, 0x04, 0x08, 0x02, 0x00],
            ["3204"] = [0x33, 0x04, 0x00, 0x01, 0x03],
            ["3604"] = [0x37, 0x04, 0x00],
        });
        Support2(rig.H, 0x33, 0x35);
        await rig.Call("T2xInitPeriAsync", rig.Cts.Token);
        Assert.Equal("Unavailable while Party Connect is in use", rig.Info("t2x:peri:status"));
        Assert.Equal(8, rig.H.MaxPairedDevices);

        Assert.True(Handle2(rig, 0x35, 0x04, 0x00, 0x00, 0x00));
        Assert.Equal("Available", rig.Info("t2x:peri:status"));

        await rig.H.EnterPairingModeAsync();
        await rig.Expect("34040100");
    }
}
