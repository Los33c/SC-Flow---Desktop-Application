using System.Text;
using SCFlow.Protocol.Device;
using SCFlow.Protocol.Device.V2;
using C = SCFlow.Protocol.Device.V2.V2Table2Codec;
using SIT = SCFlow.Protocol.Generated.V2.Table2.System.SystemInquiredType;

namespace SCFlow.Protocol.Tests;

public class V2Table2Tests
{
    private const string A1 = "AA:BB:CC:DD:EE:01", A2 = "aa:bb:cc:dd:ee:02";
    private static byte[] Ascii(string s) => Encoding.ASCII.GetBytes(s);
    private static byte[] Utf8(string s) => Encoding.UTF8.GetBytes(s);

    [Fact]
    public void Peri_capability_parses_max_counts()
    {
        var c = C.ParsePeriCapability([0x31, 0x02, 0x08, 0x02, 0x00])!;
        Assert.Equal(8, c.MaxPaired);
        Assert.Equal(2, c.MaxConnected);
        Assert.True(c.FileTransferInMultiConnection);
        Assert.Null(C.ParsePeriCapability([0x31, 0x01, 0x08, 0x02, 0x00]));
        Assert.Null(C.ParsePeriCapability([0x31, 0x00, 0x08]));
    }

    [Fact]
    public void Device_list_type0_parses_and_marks_playback_source()
    {
        byte[] p = [0x37, 0x00, 0x02,
            .. Ascii(A1), 0x01, 0x05, .. Utf8("Phone"),
            .. Ascii(A2), 0x00, 0x02, .. Utf8("PC"),
            0x01];
        var list = C.ParseDeviceList(p)!;
        Assert.Equal(2, list.Count);
        Assert.Equal(new PeerDevice(A1, "Phone", true, true, null), list[0]);
        Assert.Equal(new PeerDevice(A2, "PC", false, false, null), list[1]);
    }

    [Fact]
    public void Device_list_type2_reads_class_of_device()
    {
        byte[] p = [0x39, 0x02, 0x01, .. Ascii(A1), 0x02, 0x5A, 0x02, 0x0C, 0x03, .. Utf8("Tel"), 0x01];
        var d = Assert.Single(C.ParseDeviceList(p)!);
        Assert.Equal(0x5A020Cu, d.ClassOfDevice);
        Assert.True(d.Connected);
        Assert.False(d.IsPlaybackSource);
        Assert.Equal("Tel", d.Name);
    }

    [Theory]
    [InlineData(new byte[] { 0x37, 0x00, 0x01, 0x41 })]
    [InlineData(new byte[] { 0x37, 0x01, 0x00, 0x00 })]
    [InlineData(new byte[] { 0x39, 0x00 })]
    public void Device_list_rejects_malformed_payloads(byte[] p) => Assert.Null(C.ParseDeviceList(p));

    [Fact]
    public void Device_list_rejects_invalid_address_and_overlong_name()
    {
        Assert.Null(C.ParseDeviceList([0x37, 0x00, 0x01, .. Ascii("AA-BB-CC-DD-EE-01"), 0x01, 0x01, 0x41, 0x00]));
        Assert.Null(C.ParseDeviceList([0x37, 0x00, 0x01, .. Ascii(A1), 0x01, 0x09, 0x41, 0x00]));
    }

    [Fact]
    public void Manage_peer_and_source_switch_builders()
    {
        Assert.Equal([0x3C, 0x02, 0x01, .. Ascii(A1)], C.ManagePeer(0x02, PeerAction.Connect, A1));
        Assert.Equal([0x3C, 0x00, 0x02, .. Ascii(A1)], C.ManagePeer(0x00, PeerAction.Unpair, A1));
        Assert.Equal(20, C.ManagePeer(0x00, PeerAction.Disconnect, A1)!.Length);
        Assert.Equal([0x3C, 0x01, .. Ascii(A2)], C.SourceSwitch(A2));
        Assert.Null(C.SourceSwitch("not an address"));
        Assert.Null(C.ManagePeer(0x00, PeerAction.Connect, "AA:BB:CC:DD:EE:0G"));
    }

    [Fact]
    public void Peri_ext_notify_parses_both_forms()
    {
        var r = C.ParsePeriExtNotify([0x3D, 0x00, 0x01, 0x10, .. Ascii(A1)])!;
        Assert.Equal(PeerAction.Connect, r.Action);
        Assert.True(r.Success);
        Assert.Equal(A1, r.Address);
        Assert.False(C.ParsePeriExtNotify([0x3D, 0x02, 0x02, 0x21, .. Ascii(A1)])!.Success);

        var s = C.ParsePeriExtNotify([0x3D, 0x01, 0x02, .. Ascii(A2)])!;
        Assert.Null(s.Action);
        Assert.False(s.Success);
        Assert.Equal("Cannot switch during a call", C.SourceSwitchResultText(s.Result));
        Assert.True(C.ParsePeriExtNotify([0x3D, 0x01, 0x00, .. Ascii(A2)])!.Success);
        Assert.Null(C.ParsePeriExtNotify([0x3D, 0x00, 0x01]));
    }

    [Fact]
    public void Power_status_texts()
    {
        Assert.Equal("Water detected in the USB port", C.UsbSubmersionText(0x00));
        Assert.Equal("USB connector is overheating", C.UsbOverheatText(0x00));
        Assert.Equal("Normal temperature", C.UsbOverheatText(0x01));
    }

    [Fact]
    public void Vg_language_capability_type2_and_type1()
    {
        var ls = C.ParseVgLanguageCapability([0x41, 0x02, 0x01, 0x03, 0x01, 0x02, 0x0B])!.Value;
        Assert.True(ls.SupportsSwitch);
        Assert.Equal(new byte[] { 0x01, 0x02, 0x0B }, ls.Languages);

        var mtk = C.ParseVgLanguageCapability([0x41, 0x01, 0x00, 0x00, 0x00, 0x00, 0x00, 0x02, 0x01, 0x03])!.Value;
        Assert.False(mtk.SupportsSwitch);
        Assert.Equal(new byte[] { 0x01, 0x03 }, mtk.Languages);

        Assert.Null(C.ParseVgLanguageCapability([0x41, 0x02, 0x01, 0x05, 0x01]));
        Assert.Null(C.ParseVgLanguageCapability([0x41, 0x03, 0x00]));
    }

    [Fact]
    public void Vg_language_set_and_param()
    {
        Assert.Equal(new byte[] { 0x48, 0x02, 0x00, 0x0B }, C.SetVgLanguage(true, 0x0B));
        Assert.Equal(new byte[] { 0x48, 0x02, 0x01, 0x01 }, C.SetVgLanguage(false, 0x01));
        var p = C.ParseVgParam([0x47, 0x02, 0x00, 0x03])!.Value;
        Assert.True(p.On);
        Assert.Equal((byte)0x03, p.Language);
        Assert.Null(C.ParseVgParam([0x49, 0x01, 0x01])!.Value.Language);
        Assert.Equal("German", C.LanguageName(0x03));
    }

    private static readonly byte[] Entry12 = [0x00, 0x00, 0x00, 0x01, 0x00, 0x00, 0x02, 0x1E, 0x00, 0x00, 0x30, 0x39];

    [Fact]
    public void Safe_listening_hbs_ret_status_parses_entry()
    {
        var s = C.ParseSafeListeningStatus([0x53, 0x00, 0x02, .. Entry12])!;
        Assert.Equal((byte)0x02, s.StatusLeftOrSingle);
        Assert.Null(s.StatusRight);
        var e = Assert.Single(s.Entries);
        Assert.Equal(256u, e.Timestamp);
        Assert.Equal((ushort)2, e.RtcResetCounter);
        Assert.Equal((byte)30, e.AccumulatedViewTime);
        Assert.Equal(12345u, e.AccumulatedSoundPressure);
        Assert.Null(e.AmbientTime);
    }

    [Fact]
    public void Safe_listening_tws2_and_notify_list_forms()
    {
        byte[] l = [0x01, .. Entry12.Skip(1), 0x07], r = [0x02, .. Entry12.Skip(1), 0x08];
        var s = C.ParseSafeListeningStatus([0x53, 0x03, 0x02, 0x01, .. l, .. r])!;
        Assert.Equal((byte)0x01, s.StatusRight);
        Assert.Equal(2, s.Entries.Count);
        Assert.Equal((byte)0x08, s.Entries[1].AmbientTime);

        var n = C.ParseSafeListeningStatus([0x55, 0x00, 0x01, 0x02, .. Entry12, .. Entry12])!;
        Assert.Equal(2, n.Entries.Count);
        Assert.Null(C.ParseSafeListeningStatus([0x55, 0x00, 0x01, 0x02, .. Entry12]));
        Assert.Null(C.ParseSafeListeningStatus([0x53, 0x04, 0x00]));
    }

    [Fact]
    public void Safe_listening_current_level_and_texts()
    {
        var lv = C.ParseCurrentLevel([0x5B, 0x00, 0x48, 0xFF])!.Value;
        Assert.Equal("72 dB", C.CurrentLevelText(lv.Db, lv.Cause));
        var nl = C.ParseCurrentLevel([0x5B, 0x01, 0xFF, 0x01])!.Value;
        Assert.Null(nl.Db);
        Assert.Equal("In a call", C.CurrentLevelText(nl.Db, nl.Cause));
    }

    [Fact]
    public void Safe_volume_and_max_volume_builders()
    {
        Assert.Equal(new byte[] { 0x58, 0x04, 0x01, 0x00 }, C.SetSafeVolumeControl(false, true));
        Assert.Equal(new byte[] { 0x58, 0x04, 0x01, 0x01 }, C.SetSafeVolumeControl(false, false));
        Assert.Equal(new byte[] { 0x54, 0x04, 0x01 }, C.SetWhoStandardLevel(0x01));
        Assert.Equal(new byte[] { 0x54, 0x05, 0x00 }, C.SetMaxVolumeLimitOnOff(true));
        Assert.Equal(new byte[] { 0x58, 0x05, 0x04 }, C.SetMaxVolumeLevel(9));
        Assert.Equal(((byte)0x01, (byte)0x03), C.ParseMaxVolumeCapability([0x51, 0x05, 0x01, 0x03]));
        var n = C.ParseSafeVolumeNotify([0x59, 0x04, 0x00, 0x00])!.Value;
        Assert.True(n.LimitingActive && n.Enabled);
    }

    [Fact]
    public void Lea_modes_capability()
    {
        Assert.Equal(new byte[] { 0x00, 0x01, 0x02 }, C.ParseLeaModes([0x61, 0x02, 0x03, 0x00, 0x01, 0x02]));
        Assert.Null(C.ParseLeaModes([0x61, 0x02, 0x03, 0x00]));
        Assert.Equal("Low latency", C.LeaModeName(0x01));
    }

    [Fact]
    public void Dj_capability_and_param_round_trip()
    {
        Assert.Equal(new byte[] { 0x00, 0x01, 0x02 }, C.ParseDjCapability([0x71, 0x00, 0x03, 0x00, 0x01, 0x02, 0x05, 0x0A]));
        Assert.Null(C.ParseDjCapability([0x71, 0x00, 0x03, 0x00, 0x01, 0x02, 0x05]));

        var dj = C.ParseDjParam([0x77, 0x03, 0x02, 0x02, 0x10, 0x20])!.Value;
        Assert.Equal((byte)0x02, dj.Effect);
        Assert.Equal(new byte[] { 0x10, 0x20 }, dj.Params);
        Assert.Equal(new byte[] { 0x78, 0x03, 0x01, 0x02, 0x10, 0x20 }, C.SetDjParam(0x03, 0x01, dj.Params));
        Assert.Null(C.ParseDjParam([0x77, 0x00, 0x02, 0x00]));
    }

    [Fact]
    public void Illumination_capability_and_set()
    {
        Assert.Equal(new byte[] { 0x01, 0x02 }, C.ParseIlluminationCapability([0x71, 0x01, 0x02, 0x01, 0x00, 0x00, 0x02, 0x00, 0x01]));
        Assert.Equal(new byte[] { 0x78, 0x01, 0x02 }, C.SetIllumination(0x02));
    }

    [Fact]
    public void Karaoke_capability_param_and_set()
    {
        var cap = C.ParseKaraokeCapability([0x71, 0x02, 0x04, 0x00, 0x02, 0x04, 0x05, 0x02, 0x00, 0x03])!.Value;
        Assert.Equal(new byte[] { 0x00, 0x02, 0x04, 0x05 }, cap.Items);
        Assert.Equal(new byte[] { 0x00, 0x03 }, cap.Samplers);
        Assert.Equal(new byte[] { 0x00, 0x02 }, C.KaraokeValueItems(cap.Items));

        var kp = C.ParseKaraokeParam([0x77, 0x02, 0x02, 0x01, 0x02, 0xFF])!.Value;
        Assert.Equal(new byte[] { 0x01, 0x02 }, kp.Values);
        Assert.Null(kp.Score);
        Assert.Equal(87, C.ParseKaraokeParam([0x79, 0x04, 0x00, 0x57])!.Value.Score);
        Assert.Equal(new byte[] { 0x78, 0x04, 0x02, 0x01, 0x00 }, C.SetKaraokeParam(0x04, [0x01, 0x00]));
        Assert.Equal(new byte[] { 0x74, 0x02, 0x01 }, C.SetScoring(0x02, true));
        Assert.Equal(new byte[] { 0x7C, 0x04, 0x03 }, C.PlaySampler(0x04, 0x03));
    }

    [Fact]
    public void Karaoke_status_both_forms()
    {
        var a = C.ParseKaraokeStatus([0x73, 0x02, 0x00, 0x00, 0x01])!;
        Assert.Equal((byte)0x00, a.Enabled);
        Assert.Equal((byte)0x01, a.Scoring);
        var b = C.ParseKaraokeStatus([0x75, 0x04, 0x02, 0x01, 0x00, 0x01, 0x00])!;
        Assert.Equal(new byte[] { 0x00 }, b.DisableReasons);
        Assert.Null(C.ParseKaraokeStatus([0x75, 0x04, 0x02, 0x01, 0x00, 0x02, 0x00]));
    }

    [Fact]
    public void System_lists_and_lighting()
    {
        Assert.Equal(new byte[] { 0x00, 0x02 }, C.ParseSystemList([0xF1, 0x0B, 0x02, 0x00, 0x02], 0x0B));
        Assert.Equal(new byte[] { 0x00, 0x01, 0x02 }, C.ParseSystemList([0xF1, 0x0E, 0x03, 0x00, 0x01, 0x02, 0x01, 0x00], 0x0E));
        Assert.Null(C.ParseSystemList([0xF1, 0x0E, 0x03, 0x00, 0x01, 0x02], 0x0E));
        Assert.Equal(new byte[] { 0x01 }, C.ParseSystemList([0xF1, 0x10, 0x01, 0x01], 0x10));
        Assert.Equal(new byte[] { 0xF8, 0x11, 0x00, 0x10, 0x20, 0x30 }, C.SetCustomColor(0x10, 0x20, 0x30));
        Assert.Equal(((byte)1, (byte)2, (byte)3), C.ParseCustomColor([0xF7, 0x11, 0x01, 0x02, 0x03]));
        Assert.Null(C.ParseCustomColor([0xF8, 0x11, 0x00, 0x01, 0x02, 0x03]));
    }

    [Fact]
    public void Mic_on_off_layout_is_two_on_off_bytes()
    {
        Assert.Equal(new byte[] { 0xF8, 0x0B, 0x00, 0x01 }, C.SetMicOnOff(true, false));
        var m = C.ParseMicOnOff([0xF9, 0x0B, 0x01, 0x00])!.Value;
        Assert.False(m.MicControl);
        Assert.True(m.MicOffSound);
        Assert.Null(C.ParseMicOnOff([0xF7, 0x0B, 0x02]));
    }

    [Fact]
    public void Auto_volume_limit_and_link_switch()
    {
        var a = C.ParseAutoVolumeLimit([0xF7, 0x04, 0x00, 0x01, 0x00])!.Value;
        Assert.True(a.On);
        Assert.True(a.LimitedBySafeVolume);
        Assert.False(C.ParseAutoVolumeLimit([0xF9, 0x04, 0x01, 0x00])!.Value.LimitedBySafeVolume);

        var lh = C.ParseLinkHeadsets([0xF7, 0x0A, 0x00, 0x12, 0x34, .. Ascii(A1)])!.Value;
        Assert.True(lh.On);
        Assert.Equal((ushort)0x1234, lh.Value);
        Assert.Equal(A1, lh.Address);
        Assert.Equal(new byte[] { 0xF8, 0x0A, 0x01, 0x12, 0x34 }, C.SetLinkHeadsets(false, 0x1234));

        Assert.Equal(new[] { A1, A2 }, C.ParseLinkSpeakerList([0xF9, 0x09, 0x02, .. Ascii(A1), .. Ascii(A2)]));
        Assert.Empty(C.ParseLinkSpeakerList([0xF7, 0x09, 0x00])!);
    }

    [Fact]
    public void Sva_languages_and_wearing_position()
    {
        Assert.Equal(new byte[] { 0x01, 0x0B }, C.ParseSvaLanguages([0xF1, 0x05, 0x00, 0x00, 0x00, 0x00, 0x02, 0x01, 0x0B]));

        byte[] p = [0xF9, 0x08, 0x00, 0x01, 0x02, 0x00, 0x03, 0x01, 0, 1, 0, 2, 0, 3, 0, 4, 0, 5, 0, 6];
        var r = C.ParseWearingPosition(p)!;
        Assert.True(r.Success);
        Assert.Equal((byte)0x02, r.First[0].Code);
        Assert.True(r.First[0].Ok);
        Assert.False(r.Second[0].Ok);
        Assert.Contains("needs adjusting", C.FormatWearingPosition(r));
        Assert.Null(C.ParseWearingPosition(p[..^1]));
    }

    [Fact]
    public void System_inquired_types_match_the_generated_enum()
    {
        Assert.Equal((byte)SIT.QuickAccessEasySetting, C.SysQuickAccessEasy);
        Assert.Equal((byte)SIT.FunctionChange, C.SysFunctionChange);
        Assert.Equal((byte)SIT.UsbBrowser, C.SysUsbBrowser);
        Assert.Equal((byte)SIT.LightingMode, C.SysLightingMode);
        Assert.Equal(0x0D, C.SysUsbBrowser);
    }

    [Fact]
    public void Quick_access_easy_setting_layout()
    {
        Assert.Equal(new byte[] { 0xF8, 0x02, 0x01, 0x02, 0x00, 0x35, 0x02, 0x01, 0x00 },
            C.QuickAccessEasySetting(false, [0x00, 0x35], [0x01, 0x00]));
        Assert.Equal(new byte[] { 0xF8, 0x02, 0x00, 0x00, 0x02, 0x00, 0x01 }, C.QuickAccessEasySetting(true, [], [0x00, 0x01]));
        Assert.Equal((byte)0x00, C.ParseQuickAccessEasyResult([0xF9, 0x02, 0x00]));
        Assert.Equal((byte)0x01, C.ParseQuickAccessEasyResult([0xF9, 0x02, 0x01]));
        Assert.Null(C.ParseQuickAccessEasyResult([0xF9, 0x02]));
        Assert.Null(C.ParseQuickAccessEasyResult([0xF7, 0x02, 0x00]));
        Assert.Equal("Cancelled on the headset", C.QuickAccessEasyResultText(0x01));
    }

    [Fact]
    public void Quick_access_easy_setting_picks_preset_and_slot()
    {
        Assert.Equal((byte)0x35, C.PickQuickAccessPreset([0x00, 0x31, 0x35, 0x36], 0x00));
        Assert.Equal((byte)0x36, C.PickQuickAccessPreset([0x00, 0x36], 0x00));
        Assert.Equal((byte)0x36, C.PickQuickAccessPreset([0x35, 0x36], 0x36));
        Assert.Null(C.PickQuickAccessPreset([0x00, 0x31, 0x32], 0x00));

        Assert.Equal(1, C.PickQuickAccessSlot([0x07, 0x01], 0x01));
        Assert.Equal(1, C.PickQuickAccessSlot([0x07, 0x00], 0x01));
        Assert.Equal(0, C.PickQuickAccessSlot([0x07, 0x04], 0x01));
        Assert.Equal(0, C.PickQuickAccessSlot([], 0x01));
    }

    [Theory]
    [InlineData(C.KaraokeKey, -6, 0xFA)]
    [InlineData(C.KaraokeKey, 0, 0x00)]
    [InlineData(C.KaraokeKey, 6, 0x06)]
    [InlineData(C.KaraokeEcho, 0, 0x00)]
    [InlineData(C.KaraokeEcho, 3, 0x03)]
    [InlineData(C.KaraokeBass, -5, 0x00)]
    [InlineData(C.KaraokeBass, 0, 0x05)]
    [InlineData(C.KaraokeHigh, 5, 0x0A)]
    public void Karaoke_slider_steps_round_trip(byte item, int value, byte raw)
    {
        Assert.Equal(raw, C.KaraokeSliderToRaw(item, value));
        Assert.Equal(value, C.KaraokeSliderFromRaw(item, raw));
    }

    [Fact]
    public void Karaoke_slider_ranges_clamp_and_labels()
    {
        Assert.Equal((-6, 6), C.KaraokeSliderRange(C.KaraokeKey));
        Assert.Equal((0, 3), C.KaraokeSliderRange(C.KaraokeEcho));
        Assert.Equal((-5, 5), C.KaraokeSliderRange(C.KaraokeHigh));
        Assert.Equal((byte)0x06, C.KaraokeSliderToRaw(C.KaraokeKey, 9));
        Assert.Equal((byte)0x03, C.KaraokeSliderToRaw(C.KaraokeEcho, 7));
        Assert.Null(C.KaraokeSliderFromRaw(C.KaraokeKey, 0x07));
        Assert.Null(C.KaraokeSliderFromRaw(C.KaraokeBass, 0x0B));
        Assert.Null(C.KaraokeSliderFromRaw(C.KaraokeEcho, 0x04));
        Assert.Null(C.KaraokeSliderFromRaw(C.KaraokeVocal, 0x00));
        Assert.Equal("-3 key steps", C.KaraokeSliderLabel(C.KaraokeKey, -3));
        Assert.Equal("+2 key steps", C.KaraokeSliderLabel(C.KaraokeKey, 2));
        Assert.Equal("Original key", C.KaraokeSliderLabel(C.KaraokeKey, 0));
        Assert.Equal("+4", C.KaraokeSliderLabel(C.KaraokeBass, 4));
        Assert.Equal("2 of 3", C.KaraokeSliderLabel(C.KaraokeEcho, 2));
    }

    [Fact]
    public void Karaoke_param_values_follow_capability_order()
    {
        var cap = C.ParseKaraokeCapability([0x71, 0x04, 0x07, 0x00, 0x01, 0x02, 0x04, 0x05, 0x06, 0x07, 0x01, 0x00])!.Value;
        var items = C.KaraokeValueItems(cap.Items);
        Assert.Equal(new byte[] { 0x00, 0x01, 0x02, 0x06, 0x07 }, items);
        var kp = C.ParseKaraokeParam([0x79, 0x04, 0x05, 0x02, 0xFD, 0x01, 0x08, 0x05, 0xFF])!.Value;
        Assert.Equal(2, C.KaraokeSliderFromRaw(items[0], kp.Values[0]));
        Assert.Equal(-3, C.KaraokeSliderFromRaw(items[1], kp.Values[1]));
        Assert.Equal(3, C.KaraokeSliderFromRaw(items[3], kp.Values[3]));
        Assert.Equal(0, C.KaraokeSliderFromRaw(items[4], kp.Values[4]));
    }

    [Fact]
    public void Usb_commands_bytes()
    {
        Assert.Equal(new byte[] { 0xF8, 0x0D, 0x00 }, C.UsbBrowseDirectories());
        Assert.Equal(new byte[] { 0xF8, 0x0D, 0x01, 0x01, 0x02 }, C.UsbBrowseFiles(0x0102));
        Assert.Equal(new byte[] { 0xF8, 0x0D, 0x02, 0x00, 0x07 }, C.UsbPlayItem(7));
        Assert.Equal(new byte[] { 0xFA, 0x0D, 0x00 }, C.UsbGetInfo(C.UsbInfoSize));
        Assert.Equal(new byte[] { 0xFA, 0x0D, 0x04 }, C.UsbGetInfo(C.UsbInfoCurrentDirectoryStatus));
        Assert.Equal(new byte[] { 0xFC, 0x0D, 0x00, 0x0A }, C.UsbRequestItems(10));
    }

    [Fact]
    public void Usb_replies_parse()
    {
        Assert.Equal(5, C.ParseUsbItemsPerRequest([0xF1, 0x0D, 0x00, 0x05]));
        Assert.Null(C.ParseUsbItemsPerRequest([0xF1, 0x0D, 0x05]));

        Assert.Equal(new C.UsbCommandResult(0x00, true, null), C.ParseUsbCommandResult([0xF9, 0x0D, 0x00, 0x00]));
        Assert.Equal(new C.UsbCommandResult(0x01, false, 3), C.ParseUsbCommandResult([0xF9, 0x0D, 0x01, 0x01, 0x00, 0x03]));
        Assert.Equal(new C.UsbCommandResult(0x02, true, 0x0102), C.ParseUsbCommandResult([0xF9, 0x0D, 0x02, 0x00, 0x01, 0x02]));
        Assert.Null(C.ParseUsbCommandResult([0xF9, 0x0D, 0x01, 0x00]));
        Assert.Null(C.ParseUsbCommandResult([0xF9, 0x0D, 0x00, 0x00, 0x00, 0x01]));
        Assert.Null(C.ParseUsbCommandResult([0xF9, 0x0D, 0x00, 0x02]));

        Assert.Equal(300, C.ParseUsbSize([0xFB, 0x0D, 0x00, 0x01, 0x2C]));
        Assert.Null(C.ParseUsbSize([0xFB, 0x0D, 0x00, 0x01]));

        Assert.Equal(new C.UsbLayerState(0x03, 0x01, 2, null), C.ParseUsbLayerState([0xFB, 0x0D, 0x03, 0x01, 0x00, 0x02]));
        Assert.Equal(new C.UsbLayerState(0x04, 0x00, 2, 9), C.ParseUsbLayerState([0xFD, 0x0D, 0x04, 0x00, 0x00, 0x02, 0x00, 0x09]));
        Assert.Null(C.ParseUsbLayerState([0xFD, 0x0D, 0x04, 0x03, 0x00, 0x02, 0x00, 0x09]));
        Assert.Null(C.ParseUsbLayerState([0xFD, 0x0D, 0x03, 0x00, 0x00, 0x02, 0x00]));
    }

    [Fact]
    public void Usb_item_lists_parse()
    {
        var dirs = C.ParseUsbItemList([0xFD, 0x0D, 0x01, 0x00, 0x02, 0x00, 0x00, 0x03, .. Utf8("Pop"), 0x00, 0x01, 0x04, .. Utf8("Rock")])!;
        Assert.False(dirs.IsFiles);
        Assert.True(dirs.Accepted);
        Assert.Equal(new[] { new UsbItem(0, 0, "Pop", true), new UsbItem(1, 1, "Rock", true) }, dirs.Items);

        var files = C.ParseUsbItemList([0xFD, 0x0D, 0x02, 0x00, 0x01, 0x00, 0x01, 0x00, 0x05, 0x05, .. Utf8("a.mp3")])!;
        Assert.True(files.IsFiles);
        Assert.Equal(new UsbItem(5, 1, "a.mp3", false), Assert.Single(files.Items));

        Assert.False(C.ParseUsbItemList([0xFD, 0x0D, 0x01, 0x01, 0x00])!.Accepted);
        Assert.Null(C.ParseUsbItemList([0xFD, 0x0D, 0x01, 0x00, 0x01, 0x00, 0x00, 0x05, 0x41]));
        Assert.Null(C.ParseUsbItemList([0xFD, 0x0D, 0x02, 0x00, 0x01, 0x00, 0x01, 0x00]));
        Assert.Null(C.ParseUsbItemList([0xFD, 0x0D, 0x03, 0x00, 0x00]));
        Assert.Null(C.ParseUsbItemList([0xFB, 0x0D, 0x01, 0x00, 0x00]));
    }

    private static C.UsbItemList Dirs(params (int Index, string Name)[] items) =>
        new(false, true, items.Select(i => new UsbItem(i.Index, i.Index, i.Name, true)).ToList());

    [Fact]
    public void Usb_collector_requests_batches_until_size_reached()
    {
        var c = new C.UsbListCollector(false, -1, 5, 2);
        Assert.Equal(0, c.NextRequest());
        Assert.Equal((0, 1), c.Pending);
        Assert.False(c.Accept(Dirs((0, "A"))));
        Assert.True(c.Accept(Dirs((1, "B"))));
        Assert.Equal(2, c.NextRequest());
        Assert.True(c.Accept(Dirs((2, "C"), (3, "D"))));
        Assert.Equal(4, c.NextRequest());
        Assert.Equal((4, 4), c.Pending);
        Assert.True(c.Accept(Dirs((4, "E"))));
        Assert.True(c.IsComplete);
        Assert.Null(c.NextRequest());
        Assert.Equal(new[] { "A", "B", "C", "D", "E" }, c.Items.Select(i => i.Name));
    }

    [Fact]
    public void Usb_collector_handles_gaps_duplicates_and_out_of_order_items()
    {
        var c = new C.UsbListCollector(false, -1, 4, 4);
        Assert.Equal(0, c.NextRequest());
        Assert.False(c.Accept(Dirs((2, "C"), (0, "A"), (0, "A again"))));
        Assert.Equal(1, c.NextRequest());
        Assert.True(c.Accept(Dirs((1, "B"), (3, "D"))));
        Assert.True(c.IsComplete);
        Assert.Equal("A", c.Items[0].Name);
    }

    [Fact]
    public void Usb_collector_filters_folder_and_counts_unnamed_items()
    {
        var c = new C.UsbListCollector(true, 2, 2, 5);
        Assert.Equal(0, c.NextRequest());
        var chunk = new C.UsbItemList(true, true, [new UsbItem(0, 7, "other folder", false), new UsbItem(0, 2, "", false), new UsbItem(1, 2, "b", false)]);
        Assert.True(c.Accept(chunk));
        Assert.True(c.IsComplete);
        Assert.Equal(new UsbItem(1, 2, "b", false), Assert.Single(c.Items));
        Assert.False(c.Accept(Dirs((0, "folder list is ignored"))));
    }

    [Fact]
    public void Usb_collector_fails_on_decline_or_too_many_items()
    {
        var declined = new C.UsbListCollector(false, -1, 3, 1);
        declined.NextRequest();
        Assert.True(declined.Accept(new C.UsbItemList(false, false, [])));
        Assert.True(declined.Failed);
        Assert.Null(declined.NextRequest());

        var overflow = new C.UsbListCollector(false, -1, 1, 1);
        overflow.NextRequest();
        Assert.True(overflow.Accept(Dirs((0, "A"), (1, "B"))));
        Assert.True(overflow.Failed);
        Assert.False(overflow.IsComplete);

        var empty = new C.UsbListCollector(false, -1, 0, 1);
        Assert.True(empty.IsComplete);
        Assert.Null(empty.NextRequest());
    }

    [Fact]
    public void Address_validation()
    {
        Assert.True(C.IsValidAddress(A1));
        Assert.True(C.IsValidAddress(A2));
        Assert.False(C.IsValidAddress("AA:BB:CC:DD:EE"));
        Assert.False(C.IsValidAddress("AA:BB:CC:DD:EE:0Z"));
        Assert.Null(C.ReadAddress([0x00, 0x01], 0));
    }
}
