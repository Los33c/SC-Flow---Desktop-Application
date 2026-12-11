using SCFlow.Protocol.Device.V1;
using SCFlow.Protocol.Device.V2;
using SCFlow.Protocol.Transport;

namespace SCFlow.Protocol.Device;

public static class HeadsetFactory
{
    public static Headset Create(ProtocolGeneration generation, MdrSession session) => generation switch
    {
        ProtocolGeneration.V2 => new V2Headset(session),
        _ => new V1Headset(session),
    };
}
