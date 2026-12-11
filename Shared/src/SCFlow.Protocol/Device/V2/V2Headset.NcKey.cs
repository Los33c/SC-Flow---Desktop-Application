using SCFlow.Protocol.Transport;
using FT1 = SCFlow.Protocol.Generated.V2.FunctionTypeTable1;

namespace SCFlow.Protocol.Device.V2;

public sealed partial class V2Headset
{
    private const byte NcKeyType = 0x30;

    public static readonly Choice[] NcKeyOptions =
    [
        new(0x01, "Noise cancelling → Ambient sound → Off"),
        new(0x02, "Noise cancelling ↔ Ambient sound"),
        new(0x03, "Noise cancelling ↔ Off"),
        new(0x04, "Ambient sound ↔ Off"),
    ];

    private async Task InitNcKeyAsync(CancellationToken ct)
    {
        if (!Has1(FT1.AmbientSoundControlModeSelect)) return;
        var choice = new ChoiceSetting("nckey", "NC/AMBIENT button cycles through", "Touch & button customization", NcKeyOptions,
            (v, c) => Session.SendAsync(DataType.DataMdr, [0x68, NcKeyType, v], c));
        if (await Q1([0x66, NcKeyType], 0x67, ct) is { Length: >= 3 } p) choice.Value = p[2];
        Choices.Add(choice);
    }

    private bool HandleNcKeyMessage(MdrMessage msg)
    {
        var p = msg.Payload;
        if (msg.Type is not (DataType.DataMdr or DataType.ShotMdr) || p.Length < 3 || p[0] != 0x69 || p[1] != NcKeyType) return false;
        if (Choices.Find(c => c.Key == "nckey") is { } ch) { ch.Value = p[2]; RaiseChanged("nckey"); }
        return true;
    }
}
