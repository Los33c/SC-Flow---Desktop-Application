using System.Windows;
using System.Windows.Threading;
using SCFlow.Protocol.Device;

namespace SCFlow.App.ViewModels;

public sealed class ToggleViewModel(Headset headset, ToggleSetting setting) : Observable, ISettingItem
{
    public ToggleSetting Setting { get; } = setting;
    public string Title => SCFlow.App.Services.SettingHelp.Title(Setting.Title);
    public string Description => SCFlow.App.Services.SettingHelp.Text(Setting.Title);
    public bool HasDescription => Description.Length > 0;
    public string Category => Setting.Category;
    public bool IsEnabled => Setting.Enabled;
    public string Note => headset.RestrictionFor(Setting.Key) ?? "";
    public bool HasNote => Note.Length > 0;

    public bool Value
    {
        get => Setting.Value;
        set
        {
            if (Setting.Value == value) return;
            Setting.Value = value;
            OnPropertyChanged();
            _ = App.Run(() => headset.SetToggleAsync(Setting, value));
        }
    }

    public void Refresh()
    {
        OnPropertyChanged(nameof(Value)); OnPropertyChanged(nameof(IsEnabled));
        OnPropertyChanged(nameof(Note)); OnPropertyChanged(nameof(HasNote));
    }
}

public sealed class ChoiceViewModel(Headset headset, ChoiceSetting setting) : Observable, ISettingItem
{
    public ChoiceSetting Setting { get; } = setting;
    public string Title => SCFlow.App.Services.SettingHelp.Title(Setting.Title);
    public string Description => SCFlow.App.Services.SettingHelp.Text(Setting.Title);
    public bool HasDescription => Description.Length > 0;
    public string Category => Setting.Category;
    public IReadOnlyList<Choice> Options => Setting.Options;
    public bool IsEnabled => Setting.Enabled;
    public string Note => headset.RestrictionFor(Setting.Key) ?? "";
    public bool HasNote => Note.Length > 0;

    public Choice? Selected
    {
        get => Options.FirstOrDefault(o => o.Value == Setting.Value);
        set
        {
            if (value == null || value.Value == Setting.Value) return;
            Setting.Value = value.Value;
            OnPropertyChanged();
            _ = App.Run(() => headset.SetChoiceAsync(Setting, value.Value));
        }
    }

    public void Refresh()
    {
        OnPropertyChanged(nameof(Selected)); OnPropertyChanged(nameof(IsEnabled));
        OnPropertyChanged(nameof(Note)); OnPropertyChanged(nameof(HasNote));
    }
}

public sealed class GeneralSettingViewModel(Headset headset, GeneralSetting setting) : Observable, ISettingItem
{
    private GeneralSetting _setting = setting;

    public byte Type => _setting.InquiredType;
    public string Category => _setting.Title == Labels.MultipointTitle ? "Connections" : "Headset menu settings";
    public void Refresh() { }
    public string Title => string.IsNullOrWhiteSpace(_setting.Title) ? $"Setting {Type - 0xD0}" : _setting.Title;
    public string Summary => _setting.Summary;
    public bool IsBoolean => _setting.Kind == GeneralSettingKind.Boolean;
    public bool IsList => !IsBoolean;
    public bool IsEnabled => _setting.Enabled;
    public IReadOnlyList<string> Items => _setting.Items.Select(i => i.Name).ToList();

    public bool BoolValue
    {
        get => _setting.Value != 0;
        set => Apply(value ? 1 : 0);
    }

    public int SelectedIndex
    {
        get => _setting.Value;
        set => Apply(value);
    }

    private void Apply(int value)
    {
        if (value < 0 || value == _setting.Value) return;
        _setting = _setting with { Value = value };
        OnPropertyChanged(nameof(BoolValue));
        OnPropertyChanged(nameof(SelectedIndex));
        _ = App.Run(() => headset.SetGeneralSettingAsync(_setting, value));
    }

    public void Update(GeneralSetting s)
    {
        _setting = s;
        OnPropertyChanged(nameof(BoolValue));
        OnPropertyChanged(nameof(SelectedIndex));
        OnPropertyChanged(nameof(IsEnabled));
    }
}

public sealed class EqBandViewModel(int index, string label, int min, int max, Action<int, int> changed) : Observable
{
    private int _value;
    public int Index { get; } = index;
    public string Label { get; } = label;
    public int Min { get; } = min;
    public int Max { get; } = max;

    public int Value
    {
        get => _value;
        set { if (Set(ref _value, value)) { OnPropertyChanged(nameof(Display)); changed(Index, value); } }
    }

    public string Display => _value > 0 ? $"+{_value}" : _value.ToString();

    public void Load(int v) { _value = v; OnPropertyChanged(nameof(Value)); OnPropertyChanged(nameof(Display)); }
}

public sealed record FunctionRow(string Table, string Code, string Name);

public sealed record LogRow(DateTime Time, string Direction, string Text)
{
    public string TimeText => Time.ToString("HH:mm:ss.fff");
}

public interface ISettingItem
{
    string Category { get; }
    void Refresh();
}

public sealed record SettingGroup(string Name, IReadOnlyList<ISettingItem> Items);

public sealed class SliderViewModel : Observable, ISettingItem
{
    private readonly Headset _headset;
    private readonly DispatcherTimer _debounce;
    private int _value;

    public SliderViewModel(Headset headset, SliderSetting setting)
    {
        _headset = headset;
        Setting = setting;
        _value = setting.Value;
        _debounce = new DispatcherTimer(TimeSpan.FromMilliseconds(150), DispatcherPriority.Normal, (_, _) => Flush(),
            Application.Current.Dispatcher) { IsEnabled = false };
    }

    public SliderSetting Setting { get; }
    public string Title => SCFlow.App.Services.SettingHelp.Title(Setting.Title);
    public string Description => SCFlow.App.Services.SettingHelp.Text(Setting.Title);
    public bool HasDescription => Description.Length > 0;
    public string Category => Setting.Category;
    public int Min => Setting.Min;
    public int Max => Setting.Max;
    public bool IsEnabled => Setting.Enabled;
    public string Note => _headset.RestrictionFor(Setting.Key) ?? "";
    public bool HasNote => Note.Length > 0;
    public string Display => Setting.Format?.Invoke(_value) ?? _value.ToString();

    public int Value
    {
        get => _value;
        set
        {
            if (!Set(ref _value, value)) return;
            OnPropertyChanged(nameof(Display));
            _debounce.Stop(); _debounce.Start();
        }
    }

    private void Flush()
    {
        _debounce.Stop();
        if (Setting.Value == _value) return;
        Setting.Value = _value;
        int v = _value;
        _ = App.Run(() => _headset.SetSliderAsync(Setting, v));
    }

    public void Refresh()
    {
        if (_debounce.IsEnabled) return;
        _value = Setting.Value;
        OnPropertyChanged(nameof(Value)); OnPropertyChanged(nameof(Display)); OnPropertyChanged(nameof(IsEnabled));
        OnPropertyChanged(nameof(Note)); OnPropertyChanged(nameof(HasNote));
    }
}

public sealed class ActionViewModel : Observable, ISettingItem
{
    private readonly Headset _headset;

    public ActionViewModel(Headset headset, ActionSetting setting)
    {
        _headset = headset;
        Setting = setting;
        Command = new RelayCommand(async () =>
        {
            if (setting.ConfirmText is { } q &&
                MessageBox.Show(q, setting.Title, MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
            if (setting.InputPrompt is { } prompt)
            {
                if (InputDialog.Ask(setting.Title, prompt, setting.InputIsSecret) is not { } text) return;
                setting.Input = text;
            }
            else setting.Input = "";
            await headset.RunActionAsync(setting);
        }, () => Setting.Enabled);
    }

    public ActionSetting Setting { get; }
    public string Title => Setting.Title;
    public string Category => Setting.Category;
    public string ButtonText => Setting.ButtonText;
    public string Description => Setting.Description;
    public bool HasDescription => Setting.Description.Length > 0;
    public string Note => _headset.RestrictionFor(Setting.Key) ?? "";
    public bool HasNote => Note.Length > 0;
    public RelayCommand Command { get; }
    public void Refresh()
    {
        System.Windows.Input.CommandManager.InvalidateRequerySuggested();
        OnPropertyChanged(nameof(Note)); OnPropertyChanged(nameof(HasNote));
    }
}

public sealed class InfoViewModel(InfoItem item) : Observable, ISettingItem
{
    public string Note => "";
    public bool HasNote => false;
    public InfoItem Item { get; } = item;
    public string Title => Item.Title;
    public string Category => Item.Category;
    public string Text => Item.Text;
    public void Refresh() => OnPropertyChanged(nameof(Text));
}

public sealed class PeerViewModel
{
    public PeerViewModel(Headset headset, PeerDevice device)
    {
        Device = device;
        ConnectCommand = new RelayCommand(() => headset.ManagePeerAsync(device, PeerAction.Connect), () => !device.Connected);
        DisconnectCommand = new RelayCommand(() => headset.ManagePeerAsync(device, PeerAction.Disconnect), () => device.Connected);
        CanSwitchSource = headset is SCFlow.Protocol.Device.V2.V2Headset { CanSwitchSource: true };
        SwitchSourceCommand = new RelayCommand(
            () => ((SCFlow.Protocol.Device.V2.V2Headset)headset).SwitchSourceAsync(device, CancellationToken.None),
            () => CanSwitchSource && device.Connected && !device.IsPlaybackSource);
        UnpairCommand = new RelayCommand(async () =>
        {
            if (MessageBox.Show($"Remove {device.Name} from the headphones' pairing list? It will have to pair again to reconnect.",
                    "Unpair device", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return;
            await headset.ManagePeerAsync(device, PeerAction.Unpair);
        });
    }

    public PeerDevice Device { get; }
    public string Name => string.IsNullOrWhiteSpace(Device.Name) ? Device.Address : Device.Name;
    public string Address => Device.Address;
    public string StateText => Device.Connected ? (Device.IsPlaybackSource ? "Connected · playing audio" : "Connected") : "Not connected";
    public bool Connected => Device.Connected;
    public RelayCommand ConnectCommand { get; }
    public RelayCommand DisconnectCommand { get; }
    public RelayCommand UnpairCommand { get; }
    public bool CanSwitchSource { get; }
    public RelayCommand SwitchSourceCommand { get; }
}
