using System.Text.Json;
using System.Text.Json.Serialization;

namespace SCFlow.App.Services;

public sealed class WidgetState
{
    public List<WidgetDevice> Devices { get; set; } = [];
    public WidgetLive? Live { get; set; }

    public string ToJson() => JsonSerializer.Serialize(this, WidgetJson.Default.WidgetState);

    public static WidgetState? Parse(string text)
    {
        if (!text.StartsWith('{')) return null;
        try { return JsonSerializer.Deserialize(text, WidgetJson.Default.WidgetState); }
        catch (JsonException) { return null; }
    }
}

public sealed class WidgetDevice
{
    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public bool Connected { get; set; }
    public bool Connecting { get; set; }
    public bool Failed { get; set; }
}

public sealed class WidgetLive
{
    public string Battery { get; set; } = "";
    public bool BatteryLow { get; set; }
    public List<WidgetMode> Modes { get; set; } = [];
    public WidgetRange? Ambient { get; set; }
    public WidgetRange? Volume { get; set; }
    public bool HasPlayback { get; set; }
    public bool Playing { get; set; }
    public string Track { get; set; } = "";
    public string Artist { get; set; } = "";
    public string? Equalizer { get; set; }
    public List<string> Profiles { get; set; } = [];
}

public sealed record WidgetMode(string Id, string Name, bool On);

public sealed record WidgetRange(int Value, int Min, int Max);

[JsonSerializable(typeof(WidgetState))]
internal sealed partial class WidgetJson : JsonSerializerContext;
