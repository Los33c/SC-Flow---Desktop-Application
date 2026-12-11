using System.Text;
using SCFlow.Protocol.Device.V2;
using SCFlow.Protocol.Transport;

namespace SCFlow.Protocol.Tests;

public partial class V2PlatformFlowTests
{
    [Fact]
    public async Task Table2_lea_reads_compatibility_and_party_speaker_status()
    {
        var ids = Encoding.ASCII.GetBytes("11:22:33:44:55:66AA:BB:CC:DD:EE:FF");
        await using var rig = Start(new()
        {
            ["6001"] = [0x61, 0x01, 0x02],
            ["6004"] = [0x61, 0x04, .. ids],
            ["6204"] = [0x63, 0x04, 0x00, 0x03],
            ["6604"] = [0x67, 0x04, 0x01],
        });
        Support2(rig.H, 0x61, 0x64);
        await rig.Call("T2xInitLeaAsync", rig.Cts.Token);
        Assert.Equal("Version 2", rig.Info("t2x:lea:compat"));
        Assert.Equal("AA:BB:CC:DD:EE:FF", rig.Info("t2x:lea:pas:addr"));
        Assert.Equal("Streaming via LE Audio", rig.Info("t2x:lea:pas:stream"));
        Assert.Equal("Paired over Classic Bluetooth only", rig.Info("t2x:lea:pas:history"));

        Assert.True(Handle2(rig, 0x65, 0x04, 0x01, 0x02));
        Assert.Equal("LE Audio unavailable", rig.Info("t2x:lea:pas:stream"));
        Assert.DoesNotContain(rig.Received, p => p.Length >= 2 && p[0] == 0x66 && p[1] == 0x03);
    }
}
