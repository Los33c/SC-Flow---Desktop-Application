using SCFlow.Protocol.Transport;
using SCFlow.Protocol.Update;

namespace SCFlow.Protocol.Device;

public abstract class Headset : IAsyncDisposable
{
    protected Headset(MdrSession session)
    {
        Session = session;
        Session.MessageReceived += OnMessageSafe;
    }

    public MdrSession Session { get; }
    public abstract ProtocolGeneration Generation { get; }

    public DeviceInfo? Info { get; protected set; }
    public List<(int Table, byte Function, string Name)> SupportedFunctions { get; } = new();

    public BatteryState? Battery { get; protected set; }
    public NcAsmCapability? NcAsmCapability { get; protected set; }
    public NcAsmState? NcAsm { get; protected set; }
    public EqCapability? EqCapability { get; protected set; }
    public EqState? Eq { get; protected set; }
    public List<GeneralSetting> GeneralSettings { get; } = new();
    public List<ToggleSetting> Toggles { get; } = new();
    public List<ChoiceSetting> Choices { get; } = new();
    public List<SliderSetting> Sliders { get; } = new();
    public List<ActionSetting> Actions { get; } = new();
    public List<InfoItem> Infos { get; } = new();
    public List<PeerDevice> PairedDevices { get; } = new();
    public VolumeInfo? Volume { get; protected set; }
    public PlaybackInfo? Playback { get; protected set; }
    public bool CanPowerOff { get; protected set; }

    public IFirmwareSource FirmwareSource { get; set; } = new HttpFirmwareSource();

    public Func<Guid, CancellationToken, Task<Stream>>? AuxChannelFactory { get; set; }

    public Func<bool, CancellationToken, Task<IReadOnlyList<Stream>>>? AuxLeChannelsFactory { get; set; }
    public bool ControlLinkIsLe { get; set; }

    public Action<string, string>? UserNotice { get; set; }

    public bool CanManageDevices { get; protected set; }
    public int MaxPairedDevices { get; protected set; }
    public int MaxConnectedDevices { get; protected set; }

    public event Action<HeadsetPrompt>? PromptRequested;

    public int LayoutRevision { get; private set; }
    protected void BumpLayout() => LayoutRevision++;
    protected void RaisePrompt(HeadsetPrompt prompt) => PromptRequested?.Invoke(prompt);

    public event Action<QuickAccessTrigger>? QuickAccessTriggered;
    protected void RaiseQuickAccess(QuickAccessTrigger trigger) => QuickAccessTriggered?.Invoke(trigger);

    private readonly Dictionary<string, string> _restrictions = new();

    public string? RestrictionFor(string key)
    {
        lock (_restrictions)
            foreach (var (pattern, note) in _restrictions)
                if (pattern.EndsWith(':') ? key.StartsWith(pattern, StringComparison.Ordinal) : key == pattern) return note;
        return null;
    }

    protected void SetRestriction(IEnumerable<string> patterns, string? note)
    {
        lock (_restrictions)
            foreach (var p in patterns)
                if (note == null) _restrictions.Remove(p); else _restrictions[p] = note;
        RaiseChanged("restrictions");
    }

    protected void SetInfo(string key, string title, string category, string text)
    {
        lock (Infos)
        {
            var item = Infos.Find(i => i.Key == key);
            if (item == null) Infos.Add(item = new InfoItem(key, title, category));
            item.Text = text;
        }
        RaiseChanged("info");
    }

    public virtual FirmwareTarget? FirmwareTarget => null;

    public virtual bool FirmwareBusy => false;

    public virtual Task InstallFirmwareFileAsync(byte[] image, string fileName, string version,
        FirmwareDigest digest = FirmwareDigest.Sha1, CancellationToken ct = default) =>
        throw new NotSupportedException("This headset does not support firmware updates from SC Flow.");

    public virtual void CancelFirmwareTransfer() { }

    public virtual string? FirmwareBackupUnsupportedReason => "this headset has no channel SC Flow can read its firmware through";

    public virtual Task<Update.Airoha.FlashBackup> BackupFirmwareAsync(Action<string, int>? progress = null, CancellationToken ct = default) =>
        throw new NotSupportedException("SC Flow can't read the firmware of this headset.");

    protected static FirmwareOffer LocalOffer(byte[] image, string fileName, string version, FirmwareDigest digest)
    {
        if (image.Length == 0) throw new InvalidDataException("The firmware file is empty.");
        if (digest == FirmwareDigest.None) digest = FirmwareDigest.Sha1;
        string mac = Convert.ToHexString(digest == FirmwareDigest.Md5
            ? System.Security.Cryptography.MD5.HashData(image) : System.Security.Cryptography.SHA1.HashData(image)).ToLowerInvariant();
        string name = fileName.Split('/', '\\')[^1];
        return new FirmwareOffer(version, [new FirmwareFile("https://local.invalid/" + name, mac, image.Length)], digest, "");
    }

    public virtual bool HasUsbBrowser => false;
    public virtual Task<IReadOnlyList<UsbItem>> BrowseUsbFoldersAsync(CancellationToken ct = default) =>
        throw new NotSupportedException("This device has no USB music browser.");
    public virtual Task<IReadOnlyList<UsbItem>> BrowseUsbFilesAsync(UsbItem folder, CancellationToken ct = default) =>
        throw new NotSupportedException("This device has no USB music browser.");
    public virtual Task PlayUsbItemAsync(UsbItem file, CancellationToken ct = default) =>
        throw new NotSupportedException("This device has no USB music browser.");
    public string UsbStatus { get; protected set; } = "";

    public virtual Task RefreshPairedDevicesAsync(CancellationToken ct = default) => Task.CompletedTask;
    public virtual Task ManagePeerAsync(PeerDevice device, PeerAction action, CancellationToken ct = default) =>
        throw new NotSupportedException("This headset cannot manage its paired devices remotely.");

    public event Action<string>? Changed;
    public event Action<string>? Log;

    protected void RaiseChanged(string what) => Changed?.Invoke(what);
    protected void Trace(string message) => Log?.Invoke(message);

    public abstract Task InitializeAsync(CancellationToken ct = default);
    public abstract Task RefreshAsync(CancellationToken ct = default);

    public abstract Task SetNcAsmAsync(NcAsmState state, bool committed = true, CancellationToken ct = default);
    public abstract Task SetEqPresetAsync(byte presetId, CancellationToken ct = default);
    public abstract Task SetEqBandsAsync(IReadOnlyList<int> levels, CancellationToken ct = default);
    public abstract Task SetClearBassAsync(int level, CancellationToken ct = default);
    public abstract Task SetGeneralSettingAsync(GeneralSetting setting, int value, CancellationToken ct = default);
    public abstract Task SetVolumeAsync(int volume, CancellationToken ct = default);
    public abstract Task SendPlaybackAsync(PlaybackCommand command, CancellationToken ct = default);
    public abstract Task PowerOffAsync(CancellationToken ct = default);

    public virtual bool CanEnterPairingMode => false;
    public virtual Task EnterPairingModeAsync(CancellationToken ct = default) =>
        throw new NotSupportedException("This headset cannot be put into pairing mode remotely.");

    public Task SetToggleAsync(ToggleSetting t, bool on, CancellationToken ct = default) => t.Apply(on, ct);
    public Task SetChoiceAsync(ChoiceSetting c, byte value, CancellationToken ct = default) => c.Apply(value, ct);
    public Task SetSliderAsync(SliderSetting s, int value, CancellationToken ct = default) => s.Apply(value, ct);
    public Task RunActionAsync(ActionSetting a, CancellationToken ct = default) => a.Run(ct);

    public Task SendRawAsync(int table, byte[] payload, CancellationToken ct = default) =>
        Session.SendAsync(table == 2 ? DataType.DataMdrNo2 : DataType.DataMdr, payload, ct);

    private void OnMessageSafe(MdrMessage msg)
    {
        try { OnMessage(msg); }
        catch (Exception ex) { Trace($"Could not decode {msg}: {ex.Message}"); }
    }

    protected abstract void OnMessage(MdrMessage msg);

    protected async Task<byte[]?> QueryAsync(DataType table, byte[] request, byte replyCommand, bool matchType = true,
        CancellationToken ct = default, TimeSpan? timeout = null)
    {
        try
        {
            var msg = await Session.RequestAsync(table, request,
                m => m.Type == table && m.Payload.Length > 0 && m.Payload[0] == replyCommand &&
                     (!matchType || request.Length < 2 || (m.Payload.Length > 1 && m.Payload[1] == request[1])),
                timeout ?? TimeSpan.FromSeconds(3), ct).ConfigureAwait(false);
            return msg.Payload;
        }
        catch (TimeoutException)
        {
            Trace($"No reply to {Convert.ToHexString(request)}");
            return null;
        }
    }

    protected Task<byte[]?> Q1(byte[] request, byte reply, CancellationToken ct, bool matchType = true) =>
        QueryAsync(DataType.DataMdr, request, reply, matchType, ct);

    protected Task<byte[]?> Q2(byte[] request, byte reply, CancellationToken ct, bool matchType = true) =>
        QueryAsync(DataType.DataMdrNo2, request, reply, matchType, ct);

    public async ValueTask DisposeAsync()
    {
        Session.MessageReceived -= OnMessageSafe;
        await Session.DisposeAsync().ConfigureAwait(false);
        GC.SuppressFinalize(this);
    }
}

public enum PlaybackCommand : byte { Pause = 0x01, Next = 0x02, Previous = 0x03, Play = 0x07 }

public sealed record VolumeInfo(int Value, int Max);
public sealed record PlaybackInfo(string Status, string Track, string Album, string Artist);

public sealed class ToggleSetting(string key, string title, string category, Func<bool, CancellationToken, Task> apply)
{
    public string Key { get; } = key;
    public string Title { get; } = title;
    public string Category { get; } = category;
    public bool Value { get; set; }
    public bool Enabled { get; set; } = true;
    internal Task Apply(bool on, CancellationToken ct) => apply(on, ct);
}

public sealed class ChoiceSetting(string key, string title, string category, IReadOnlyList<Choice> options,
    Func<byte, CancellationToken, Task> apply)
{
    public string Key { get; } = key;
    public string Title { get; } = title;
    public string Category { get; } = category;
    public IReadOnlyList<Choice> Options { get; } = options;
    public byte Value { get; set; }
    public bool Enabled { get; set; } = true;
    internal Task Apply(byte value, CancellationToken ct) => apply(value, ct);
}

public sealed class SliderSetting(string key, string title, string category, int min, int max,
    Func<int, CancellationToken, Task> apply)
{
    public string Key { get; } = key;
    public string Title { get; } = title;
    public string Category { get; } = category;
    public int Min { get; } = min;
    public int Max { get; } = max;
    public Func<int, string>? Format { get; init; }
    public int Value { get; set; }
    public bool Enabled { get; set; } = true;
    internal Task Apply(int value, CancellationToken ct) => apply(value, ct);
}

public sealed class ActionSetting(string key, string title, string category, string buttonText,
    Func<CancellationToken, Task> run)
{
    public string Key { get; } = key;
    public string Title { get; } = title;
    public string Category { get; } = category;
    public string ButtonText { get; } = buttonText;
    public string Description { get; init; } = "";
    public string? ConfirmText { get; init; }
    public string? InputPrompt { get; init; }
    public bool InputIsSecret { get; init; }
    public string Input { get; set; } = "";
    public bool Enabled { get; set; } = true;
    internal Task Run(CancellationToken ct) => run(ct);
}

public sealed class InfoItem(string key, string title, string category)
{
    public string Key { get; } = key;
    public string Title { get; } = title;
    public string Category { get; } = category;
    public string Text { get; set; } = "";
}

public enum PeerAction : byte { Disconnect = 0x00, Connect = 0x01, Unpair = 0x02 }

public sealed record PeerDevice(string Address, string Name, bool Connected, bool IsPlaybackSource, uint? ClassOfDevice = null);

public sealed record QuickAccessTrigger(byte Function, string? SongTitle, string? ArtistName);

public sealed record HeadsetPrompt(string Title, string Message, bool AskYesNo, Func<bool, CancellationToken, Task>? Respond);

public sealed record UsbItem(int Index, int Folder, string Name, bool IsFolder);
