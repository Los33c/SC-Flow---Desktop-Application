namespace SCFlow.App.Services;

public static class SettingHelp
{
    private static readonly Dictionary<string, (string? Title, string? Text)> ByTitle = new(StringComparer.Ordinal)
    {
        ["Bluetooth connection quality"] = ("Connection quality", "Better sound or a steadier connection."),
        ["Surround effect (VPT)"] = ("Surround effect", "Makes music sound like it plays in a bigger space."),
        ["Sound position"] = (null, "Moves where the sound seems to come from."),
        ["Background music (BGM) effect"] = ("Background music effect", "Makes music sound like it plays in another room."),
        ["Listening mode upmix"] = ("Listening mode", "Spreads stereo sound out wider."),
        ["Cinema upmix"] = (null, "Wider sound for films."),
        ["Voice contents (speech enhancement)"] = ("Clearer speech", "Makes voices in videos easier to follow."),
        ["Sound leakage reduction"] = (null, "Less sound escapes for people nearby to hear."),
        ["Automatic volume adjustment"] = ("Auto volume", "Adjusts the volume for you."),
        ["Auto volume (with limitation)"] = ("Auto volume", "Evens out loud and quiet parts."),
        ["Auto volume optimizer"] = (null, "Keeps volume steady between songs and apps."),
        ["L/R balance correction"] = ("Left/right balance", "Evens out the volume between your ears."),
        ["Customizable sound effect"] = ("Custom sound effect", "Your own tweak of the sound effect."),
        ["ULT mode"] = (null, "Extra-deep bass."),
        ["TV Sound Booster"] = (null, "Makes TV speech easier to hear."),
        ["TV Sound Booster audio sync"] = ("TV audio sync", "Lines up TV sound with the picture."),
        ["Play mode (USB / storage playback)"] = ("Play mode", "Shuffle and repeat for stored music."),
        ["Call volume"] = (null, "How loud the other person sounds."),

        ["Adaptive Sound Control (headset side)"] = ("Adaptive Sound Control", "Changes noise settings to match what you're doing."),
        ["Speak-to-Chat (pause music when you talk)"] = ("Speak-to-Chat", "Pauses music when you start talking."),
        ["Speak-to-Chat voice detection sensitivity"] = ("Voice detection", "How easily your voice starts Speak-to-Chat."),
        ["Speak-to-Chat: resume music after"] = ("Resume music after", "How long after you stop talking music comes back."),
        ["Speak-to-Chat: voice focus"] = ("Voice focus", "Makes voices clearer during Speak-to-Chat."),
        ["Training mode"] = (null, "Separate sound settings for workouts."),
        ["Noise cancelling / ambient sound during training"] = ("Noise control in training", "Noise setting used in training mode."),
        ["Equalizer during training"] = ("Equalizer in training", "Equalizer used in training mode."),

        ["Pause music when headphones are taken off"] = ("Auto pause", "Pauses music when you take them off."),
        ["Head gestures (nod / shake to answer calls)"] = ("Head gestures", "Nod or shake your head to answer or decline calls."),
        ["Activate voice assistant with your voice (wake word)"] = ("Wake word", "Start the voice assistant by speaking to it."),
        ["Voice assistant"] = (null, "Which assistant the headphones use."),
        ["Sony Voice Assistant"] = (null, "Control the headphones with voice commands."),
        ["NC/AMBIENT button cycles through"] = ("NC/Ambient button", "Which modes the button switches between."),
        ["Vibration"] = (null, "Vibrate for alerts."),
        ["Turn off touch panel backlight automatically"] = ("Auto backlight off", "Turns the touch panel light off when idle."),
        ["Mute microphone with a headphone operation"] = ("Mic mute control", "Mute your mic from the headphones."),
        ["Mute microphone with the touch sensor"] = ("Mic mute control", "Mute your mic with the touch sensor."),
        ["Mute microphone with a button"] = ("Mic mute control", "Mute your mic with a button."),
        ["Mute microphone by tapping your face"] = ("Mic mute control", "Mute your mic by tapping near your cheek."),
        ["Sound when the microphone is muted"] = ("Mute sound", "Plays a tone when the mic is muted."),
        ["Input (function)"] = ("Input", "What the input control does."),

        ["Call settings"] = (null, "Use your own call audio settings."),
        ["Call settings adjustment mode"] = ("Adjust call settings", "Turn on to try settings with the test sound."),

        ["Voice guidance (spoken notifications)"] = ("Voice guidance", "Spoken alerts for battery, connection and modes."),
        ["Voice guidance volume"] = (null, "Volume of spoken alerts."),
        ["Voice guidance language"] = (null, "Language of spoken alerts."),
        ["Announce battery level"] = (null, "Speaks the battery level."),
        ["Power on/off sound"] = (null, "Plays a tone when turning on or off."),
        ["ULT button beep"] = (null, "Beeps when you press the ULT button."),

        ["Connection mode (Classic / LE Audio)"] = ("Connection mode", "Classic Bluetooth or LE Audio."),
        ["LE Audio connection mode"] = ("LE Audio mode", "How the headphones connect over LE Audio."),
        ["Bluetooth connection standby mode"] = ("Bluetooth standby", "Stays ready to connect. Uses more battery."),
        ["Bluetooth standby"] = (null, "Stays ready to connect. Uses more battery."),
        ["Switch audio source automatically"] = ("Auto switch source", "Plays from whichever device starts audio."),
        ["Music hand-over between devices"] = ("Music hand-over", "Moves playback to the device you're using."),
        ["Link auto switch"] = (null, "Switches between linked devices by itself."),
        ["Allow apps to connect over Bluetooth LE (GATT)"] = ("Bluetooth LE for apps", "Lets apps connect over Bluetooth LE."),

        ["Safe volume control (limit volume after high weekly exposure)"] = ("Safe volume control", "Lowers the volume after a week of loud listening."),
        ["WHO safe listening standard"] = ("Safe listening standard", "Which WHO limit to measure against."),
        ["Limit maximum volume"] = ("Volume limit", "Caps how loud the headphones get."),
        ["Maximum volume level"] = ("Volume limit level", "Highest volume allowed."),

        ["Automatic power off"] = ("Auto power off", "Turns the headphones off when not in use."),
        ["Power saving mode"] = (null, "Uses less power for longer battery life."),
        ["Stamina mode"] = (null, "Saves battery for longer playback."),
        ["Auto standby"] = (null, "Saves power when not in use."),
        ["Battery safe mode"] = ("Battery care", "Limits charging to help the battery last."),
        ["Battery care (caring charge)"] = ("Battery care", "Limits charging to help the battery last."),
        ["Battery care (limit charge)"] = ("Battery care", "Limits charging to help the battery last."),
        ["Earbud tips in use"] = ("Earbud tips", "The tip size you have fitted."),

        ["DJ effect"] = (null, "Adds a DJ effect to the music."),
        ["Illumination"] = ("Lights", "Light pattern."),
        ["Default lighting colour"] = ("Light colour", null),
        ["Karaoke voice changer"] = ("Voice changer", "Changes how your mic voice sounds."),
        ["Karaoke echo"] = ("Echo", "Echo on your mic voice."),
        ["Karaoke key control"] = ("Key", "Raises or lowers the song's key."),
        ["Live karaoke"] = (null, "Sing along through the microphone."),
        ["Custom colour: red"] = ("Red", null),
        ["Custom colour: green"] = ("Green", null),
        ["Custom colour: blue"] = ("Blue", null),

        ["Quick Access easy setup: app"] = ("App", "The app to assign."),
        ["Quick Access easy setup: gesture"] = ("Gesture", "The gesture that opens it."),
        ["Quick Access easy setup: key"] = ("Key", "The button or panel to use."),
        ["Quick Access easy setup: allow Bluetooth LE (GATT) connection"] = ("Allow Bluetooth LE", "Needed by some Quick Access apps."),
    };

    public static string Title(string title)
    {
        if (ByTitle.TryGetValue(title, out var h) && h.Title is { } t) return t;
        if (title.EndsWith(" (upscaling)", StringComparison.Ordinal)) return title[..^" (upscaling)".Length];
        return title;
    }

    public static string Text(string title)
    {
        if (ByTitle.TryGetValue(title, out var h)) return h.Text ?? "";
        if (title.EndsWith(" (upscaling)", StringComparison.Ordinal)) return "Restores detail lost in compressed music.";
        if (title.EndsWith(" function", StringComparison.Ordinal)) return "What this button or touch panel does.";
        if (title.StartsWith("Listening mode button includes ", StringComparison.Ordinal)) return "Include this mode when you press the button.";
        if (title.StartsWith("ULT button cycles through ", StringComparison.Ordinal)) return "Include this effect when you press the button.";
        return "";
    }

    private static readonly Dictionary<string, string> Categories = new(StringComparer.Ordinal)
    {
        ["Touch & button customization"] = "Buttons & touch",
        ["Headset menu settings"] = "More headset settings",
        ["Adaptive Sound Control"] = "Adaptive sound",
        ["Safe listening"] = "Hearing protection",
    };

    public static string Category(string category) => Categories.GetValueOrDefault(category, category);
}
