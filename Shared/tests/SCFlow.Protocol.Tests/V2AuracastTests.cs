using System.Text;
using SCFlow.Protocol.Device.V2;
using SCFlow.Protocol.Transport;
using AC = SCFlow.Protocol.Device.V2.V2AuracastCodec;

namespace SCFlow.Protocol.Tests;

public class V2AuracastCodecTests
{
    private static readonly byte[] Id = Enumerable.Range(1, 15).Select(i => (byte)i).ToArray();

    private static byte[] Source(byte cmd, byte type, byte? receiving, byte pw, string name, string prog)
    {
        var n = Encoding.UTF8.GetBytes(name); var g = Encoding.UTF8.GetBytes(prog);
        var head = receiving is { } r ? new byte[] { cmd, type, r } : [cmd, type];
        return [.. head, .. Id, pw, (byte)n.Length, .. n, (byte)g.Length, .. g];
    }

    [Fact]
    public void Builds_scan_and_reception_requests()
    {
        Assert.Equal("780700", Convert.ToHexString(AC.Scan(true)));
        Assert.Equal("780701", Convert.ToHexString(AC.Scan(false)));
        Assert.Equal("780800" + Convert.ToHexString(Id) + "00", Convert.ToHexString(AC.Receive(true, Id)));
        Assert.Equal("780800" + Convert.ToHexString(Id) + "03616263", Convert.ToHexString(AC.Receive(true, Id, "abc")));
        Assert.Equal("780801" + Convert.ToHexString(Id) + "00", Convert.ToHexString(AC.Receive(false, Id, "abc")));
        Assert.Throws<ArgumentException>(() => AC.Receive(true, new byte[14]));
    }

    [Fact]
    public void Parses_status_with_exact_length()
    {
        Assert.Equal(new AC.ReceiverStatus(true, 0), AC.ParseStatus([0x73, 0x06, 0x00, 0x00]));
        Assert.Equal(new AC.ReceiverStatus(false, 1), AC.ParseStatus([0x75, 0x06, 0x01, 0x01]));
        Assert.NotNull(AC.ParseStatus([0x73, 0x09, 0x00, 0x00]));
        Assert.Null(AC.ParseStatus([0x73, 0x06, 0x00]));
        Assert.Null(AC.ParseStatus([0x73, 0x02, 0x00, 0x00]));
    }

    [Fact]
    public void Parses_found_source_and_receiver_param()
    {
        var found = AC.ParseFoundSource(Source(0x7D, 0x07, null, 0x02, "Gate 12", "Announcements"));
        Assert.NotNull(found);
        Assert.Equal("Gate 12", found.Name);
        Assert.Equal("Announcements", found.Program);
        Assert.True(found.NeedsPassword);
        Assert.Equal(Id, found.Id);

        var rp = AC.ParseReceiverParam(Source(0x79, 0x06, 0x01, 0x01, "TV", ""));
        Assert.NotNull(rp);
        Assert.True(rp.Receiving);
        Assert.Equal("TV", rp.Source.Name);

        Assert.Null(AC.ParseFoundSource([.. Source(0x7D, 0x07, null, 0x01, "A", "B"), 0x00]));
        Assert.Null(AC.ParseFoundSource(Source(0x7D, 0x07, null, 0x01, "A", "B")[..^1]));
    }

    [Fact]
    public void Parses_scan_status_and_reception_result()
    {
        Assert.Equal(AC.ScanTimedOut, AC.ParseScanStatus([0x79, 0x07, 0x02]));
        Assert.Null(AC.ParseScanStatus([0x79, 0x07]));
        var r = AC.ParseReceptionResult([0x79, 0x08, 0x02, .. Id]);
        Assert.NotNull(r);
        Assert.Equal(AC.ResultWrongPassword, r.Result);
        Assert.Null(AC.ParseReceptionResult([0x79, 0x08, 0x02, .. Id, 0x00]));
    }
}

public partial class V2PlatformFlowTests
{
    private static void Support2(V2Headset h, params byte[] functions)
    {
        var set = (HashSet<byte>)typeof(V2Headset).GetField("_fn2", Priv)!.GetValue(h)!;
        foreach (var f in functions) set.Add(f);
    }

    private static bool Handle2(Rig rig, params byte[] p) =>
        (bool)typeof(V2Headset).GetMethod("HandleTable2ExtrasMessage", Priv)!.Invoke(rig.H, [new MdrMessage(DataType.DataMdrNo2, p)])!;

    [Fact]
    public async Task Auracast_scan_lists_sources_and_joins_with_password()
    {
        var id = Enumerable.Range(0x10, 15).Select(i => (byte)i).ToArray();
        await using var rig = Start(new()
        {
            ["7206"] = [0x73, 0x06, 0x00, 0x00],
            ["7606"] = [0x77, 0x06, 0x00, .. new byte[15], 0x00, 0x00, 0x00],
        });
        Support2(rig.H, 0x76);
        await rig.Call("InitAuracastAsync", rig.Cts.Token);
        Assert.Equal("Available", rig.Info("aur:status"));
        Assert.Equal("Not receiving a broadcast", rig.Info("aur:now"));

        await rig.H.RunActionAsync(rig.H.Actions.Single(a => a.Key == "aur:scan:start"));
        await rig.Expect("780700");
        int rev = rig.H.LayoutRevision;

        var name = Encoding.UTF8.GetBytes("Cafe");
        Assert.True(Handle2(rig, [0x7D, 0x07, .. id, 0x02, (byte)name.Length, .. name, 0x00]));
        Assert.True(rig.H.LayoutRevision > rev);
        var listen = rig.H.Actions.Single(a => a.Key == "aur:src:" + Convert.ToHexString(id));
        Assert.Equal("Cafe", listen.Title);
        Assert.NotNull(listen.InputPrompt);

        listen.Input = "pw";
        await rig.H.RunActionAsync(listen);
        await rig.Expect("780800" + Convert.ToHexString(id) + "027077");

        Assert.True(Handle2(rig, [0x79, 0x08, 0x02, .. id]));
        Assert.Contains("Wrong password", rig.Info("aur:result"));
        Assert.Contains("Wrong password", (await rig.PromptAt(0)).Message);

        Assert.True(Handle2(rig, [0x79, 0x06, 0x01, .. id, 0x02, (byte)name.Length, .. name, 0x00]));
        Assert.Equal("Receiving \"Cafe\"", rig.Info("aur:now"));
        await rig.H.RunActionAsync(rig.H.Actions.Single(a => a.Key == "aur:stop"));
        await rig.Expect("780801" + Convert.ToHexString(id) + "00");

        Assert.True(Handle2(rig, [0x75, 0x06, 0x01, 0x01]));
        Assert.All(rig.H.Actions.Where(a => a.Key.StartsWith("aur:")), a => Assert.False(a.Enabled));
    }

    [Fact]
    public async Task Auracast_classic_only_variant_reports_availability_only()
    {
        await using var rig = Start(new() { ["7209"] = [0x73, 0x09, 0x01, 0x00] });
        Support2(rig.H, 0x77);
        await rig.Call("InitAuracastAsync", rig.Cts.Token);
        Assert.Contains("Classic-Bluetooth-only", rig.Info("aur:classic"));
        Assert.DoesNotContain(rig.H.Actions, a => a.Key.StartsWith("aur:"));
        Assert.DoesNotContain(rig.Received, p => p[0] == 0x76);
    }
}
