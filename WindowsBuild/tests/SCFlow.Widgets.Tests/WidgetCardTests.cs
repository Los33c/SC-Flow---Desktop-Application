using System.Text.Json.Nodes;
using SCFlow.App.Services;
using SCFlow.Widgets;

namespace SCFlow.Widgets.Tests;

public class WidgetCardTests
{
    private static WidgetState Connected() => new()
    {
        Devices = [new() { Id = "a", Name = "WH-1000XM5", Connected = true }, new() { Id = "b", Name = "WF-1000XM5" }],
        Live = new()
        {
            Battery = "80%",
            Modes = [new("on", "Noise cancelling", false), new("wind", "Wind", false), new("ambient", "Ambient", true), new("off", "Off", false)],
            Ambient = new(12, 0, 20),
            Volume = new(15, 0, 30),
            HasPlayback = true, Playing = true, Track = "Song", Artist = "Artist",
            Equalizer = "Bright",
            Profiles = ["Office", "Commute"],
        },
    };

    private static string Card(WidgetState? state, string id = "a", CardSize size = CardSize.Large, bool running = true, string message = "") =>
        WidgetCards.Build(new CardInput(id, "Saved name", size, state, running, message));

    private static List<string> Verbs(string card)
    {
        var verbs = new List<string>();
        Walk(JsonNode.Parse(card));
        return verbs;
        void Walk(JsonNode? n)
        {
            if (n is JsonArray a) foreach (var x in a) Walk(x);
            if (n is not JsonObject o) return;
            if (o["selectAction"]?["verb"] is { } v) verbs.Add((string)v!);
            foreach (var p in o) Walk(p.Value);
        }
    }

    [Fact]
    public void Large_card_has_every_control() =>
        Assert.Equal(["nc:on", "nc:wind", "nc:ambient", "nc:off", "ambient:-1", "ambient:1", "volume:-2", "volume:2",
            "previous", "pause", "next", "eq:-1", "eq:1", "profile:Office", "profile:Commute", "open", "disconnect"], Verbs(Card(Connected())));

    [Fact]
    public void Small_card_has_only_the_main_modes() =>
        Assert.Equal(["nc:on", "nc:ambient", "nc:off"], Verbs(Card(Connected(), size: CardSize.Small)));

    [Fact]
    public void Another_headset_only_offers_to_connect()
    {
        string card = Card(Connected(), id: "b");
        Assert.Equal(["connect"], Verbs(card));
        Assert.Contains("using WH-1000XM5", card);
    }

    [Fact]
    public void Connecting_has_no_buttons()
    {
        var state = Connected();
        state.Devices[1].Connecting = true;
        Assert.Empty(Verbs(Card(state, id: "b")));
    }

    [Fact]
    public void Without_SCFlow_it_keeps_the_name_and_offers_to_open_it()
    {
        string card = Card(null, running: false);
        Assert.Contains("Saved name", card);
        Assert.Equal(["open"], Verbs(card));
    }

    [Fact]
    public void Outside_text_cannot_become_a_template_or_markdown()
    {
        var state = Connected();
        state.Live!.Track = "${evil} *bold*";
        string text = JsonNode.Parse(Card(state))!.ToJsonString(new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
        Assert.DoesNotContain("${", text);
        Assert.Contains(@"\\*bold\\*", text);
    }

    [Fact]
    public void Picker_lists_the_headsets() =>
        Assert.Equal(["pick:a", "pick:b", "done"], Verbs(WidgetCards.BuildPicker(Connected(), "a")));

    [Fact]
    public void State_survives_the_pipe_and_other_answers_are_refused()
    {
        var back = WidgetState.Parse(Connected().ToJson());
        Assert.Equal("Ambient", back!.Live!.Modes.Single(m => m.On).Name);
        Assert.Equal(30, back.Live.Volume!.Max);
        Assert.Null(WidgetState.Parse("error: not connected to any headphones"));
    }

    [Fact]
    public void Write_samples()
    {
        if (Environment.GetEnvironmentVariable("SCFLOW_CARDS") is not { Length: > 0 } folder) return;
        Directory.CreateDirectory(folder);
        foreach (var size in Enum.GetValues<CardSize>()) File.WriteAllText(Path.Combine(folder, $"{size}.json"), Card(Connected(), size: size));
        File.WriteAllText(Path.Combine(folder, "Other.json"), Card(Connected(), id: "b", size: CardSize.Medium));
        File.WriteAllText(Path.Combine(folder, "Closed.json"), Card(null, running: false, size: CardSize.Medium));
        File.WriteAllText(Path.Combine(folder, "Picker.json"), WidgetCards.BuildPicker(Connected(), "a"));
    }
}
