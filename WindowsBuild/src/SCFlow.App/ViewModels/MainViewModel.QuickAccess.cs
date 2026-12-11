using System.Collections.ObjectModel;
using Microsoft.Win32;
using SCFlow.App.Services;
using SCFlow.Protocol.Device;

namespace SCFlow.App.ViewModels;

public sealed partial class MainViewModel
{
    private const string QuickAccessKeyPrefix = "plat:qa:";

    public ObservableCollection<QuickAccessSlotViewModel> QuickAccessSlots { get; } = new();
    public bool HasQuickAccess => QuickAccessSlots.Count > 0;
    public bool NoQuickAccess => !HasQuickAccess;

    public event Action? ShowWindowRequested;

    private static readonly string[] NoDesktopQuickAccessModels = ["WH-1000XM4"];

    private bool QuickAccessUnusableOnPc =>
        NoDesktopQuickAccessModels.Any(m => ModelName.StartsWith(m, StringComparison.OrdinalIgnoreCase));

    private void BuildQuickAccessSlots()
    {
        QuickAccessSlots.Clear();
        if (QuickAccessUnusableOnPc)
        {
            OnPropertyChanged(nameof(HasQuickAccess));
            OnPropertyChanged(nameof(NoQuickAccess));
            return;
        }
        var choices = _settingItems.OfType<ChoiceViewModel>()
            .Where(c => c.Setting.Key.StartsWith(QuickAccessKeyPrefix, StringComparison.Ordinal) &&
                        int.TryParse(c.Setting.Key.AsSpan(QuickAccessKeyPrefix.Length), out _))
            .OrderBy(c => int.Parse(c.Setting.Key.AsSpan(QuickAccessKeyPrefix.Length)));
        foreach (var c in choices)
        {
            string title = c.Setting.Title;
            string gesture = title.StartsWith("Quick Access: ", StringComparison.Ordinal) ? title["Quick Access: ".Length..] : title;
            var shortcut = Settings.QuickAccessShortcuts.Find(s => string.Equals(s.Gesture, gesture, StringComparison.OrdinalIgnoreCase))
                ?? LegacyShortcut(gesture);
            if (shortcut == null)
            {
                shortcut = new QuickAccessShortcut { Gesture = gesture };
                Settings.QuickAccessShortcuts.Add(shortcut);
            }
            QuickAccessSlots.Add(new QuickAccessSlotViewModel(this, c, shortcut));
        }
        foreach (var q in QuickAccessSlots) q.Refresh();
        if (QuickAccessSlots.Count > 0) QuickAccessSlots[0].IsFirst = true;
        OnPropertyChanged(nameof(HasQuickAccess));
        OnPropertyChanged(nameof(NoQuickAccess));
    }

    private IEnumerable<ISettingItem> SettingsForDisplay()
    {
        if (QuickAccessUnusableOnPc)
            return _settingItems.Where(i => i.Category != QuickAccessSlotViewModel.CategoryName &&
                                            !(i is ChoiceViewModel c && c.Setting.Key.StartsWith(QuickAccessKeyPrefix, StringComparison.Ordinal)));
        if (QuickAccessSlots.Count == 0) return _settingItems;
        var slotChoices = QuickAccessSlots.Select(q => q.HeadsetFunction).ToHashSet();
        return _settingItems
            .Where(i => i.Category != QuickAccessSlotViewModel.CategoryName && !(i is ChoiceViewModel c && slotChoices.Contains(c)))
            .Concat(QuickAccessSlots);
    }

    private static QuickAccessShortcut? LegacyShortcut(string gesture)
    {
        int colon = gesture.IndexOf(": ", StringComparison.Ordinal);
        if (colon < 0) return null;
        string action = gesture[(colon + 2)..].Replace("press", "tap");
        var old = Settings.QuickAccessShortcuts.Find(s => !s.Gesture.Contains(": ") && string.Equals(s.Gesture, action, StringComparison.OrdinalIgnoreCase));
        if (old != null) { old.Gesture = gesture; Settings.Save(); }
        return old;
    }

    private void ClearQuickAccessSlots()
    {
        QuickAccessSlots.Clear();
        OnPropertyChanged(nameof(HasQuickAccess));
        OnPropertyChanged(nameof(NoQuickAccess));
    }

    internal static void SaveQuickAccess() => Settings.Save();

    private void OnQuickAccessTriggered(QuickAccessTrigger trigger)
    {
        var slots = QuickAccessSlots.Where(s => s.HeadsetFunction.Setting.Value == trigger.Function).ToList();
        if (slots.Count == 0)
        {
            AddLog("ℹ", $"Quick Access function 0x{trigger.Function:X2} fired, but no gesture shows it here");
            return;
        }
        if (slots.Count > 1)
            AddLog("ℹ", $"Quick Access: {string.Join(" and ", slots.Select(s => s.Gesture))} share a headset function; running the {slots[0].Gesture} action");
        _ = App.Run(() => slots[0].RunAsync(fromHeadset: true));
    }

    internal Task RunDesktopActionAsync(QuickAccessShortcut s)
    {
        switch (s.Kind)
        {
            case DesktopActionKind.None:
                break;
            case DesktopActionKind.Open:
                DesktopActions.Open(s.Target, s.Arguments);
                break;
            case DesktopActionKind.CycleNoiseControl:
                CycleNoiseControl();
                break;
            case DesktopActionKind.ShowSCFlow:
                ShowWindowRequested?.Invoke();
                break;
            default:
                DesktopActions.PressKey(s.Kind);
                break;
        }
        return Task.CompletedTask;
    }

    internal void NoteQuickAccessSaved(string gesture, string what) => Status = $"Saved: {gesture} → {what}";

    internal void ReportQuickAccess(string gesture, string what, bool fromHeadset)
    {
        AddLog("ℹ", $"Quick Access {gesture}: {what}");
        if (fromHeadset) Status = $"{gesture}: {what}";
    }
}

public sealed class QuickAccessSlotViewModel : Observable, ISettingItem
{
    public const string CategoryName = "Quick Access";
    public string Category => CategoryName;
    public bool IsFirst { get; set; }

    private readonly MainViewModel _owner;
    private readonly QuickAccessShortcut _shortcut;

    public QuickAccessSlotViewModel(MainViewModel owner, ChoiceViewModel headsetFunction, QuickAccessShortcut shortcut)
    {
        _owner = owner;
        _shortcut = shortcut;
        HeadsetFunction = headsetFunction;
        HeadsetFunction.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ChoiceViewModel.Selected))
                foreach (var q in _owner.QuickAccessSlots) q.Refresh();
        };
        BrowseCommand = new RelayCommand(Browse);
        TestCommand = new RelayCommand(() => RunAsync(fromHeadset: false), () => Kind != DesktopActionKind.None);
    }

    public string Gesture => _shortcut.Gesture;
    public ChoiceViewModel HeadsetFunction { get; }

    public IReadOnlyList<DesktopActionOption> ActionOptions => DesktopActions.Options;
    public DesktopActionKind Kind => _shortcut.Kind;

    public DesktopActionOption? SelectedAction
    {
        get => ActionOptions.FirstOrDefault(o => o.Kind == _shortcut.Kind);
        set
        {
            if (value == null || value.Kind == _shortcut.Kind) return;
            _shortcut.Kind = value.Kind;
            MainViewModel.SaveQuickAccess();
            _owner.NoteQuickAccessSaved(Gesture, value.Name);
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsOpen));
            Refresh();
        }
    }

    public bool IsOpen => _shortcut.Kind == DesktopActionKind.Open;

    public string SavedText
    {
        get
        {
            if (_shortcut.Kind == DesktopActionKind.None) return "";
            if (!IsOpen) return $"Saved: {SelectedAction?.Name}";
            if (_shortcut.Target.Length == 0) return "Saved: choose what to open";
            string name = System.IO.Path.GetFileName(_shortcut.Target.TrimEnd('\\', '/'));
            return $"Saved: opens {(name.Length > 0 ? name : _shortcut.Target)}";
        }
    }

    public string Target
    {
        get => _shortcut.Target;
        set
        {
            if (_shortcut.Target == value) return;
            _shortcut.Target = value;
            MainViewModel.SaveQuickAccess();
            _owner.NoteQuickAccessSaved(Gesture, value.Length > 0 ? $"open {value}" : "nothing to open yet");
            OnPropertyChanged();
            Refresh();
        }
    }

    public string Arguments
    {
        get => _shortcut.Arguments;
        set { if (_shortcut.Arguments == value) return; _shortcut.Arguments = value; MainViewModel.SaveQuickAccess(); OnPropertyChanged(); }
    }

    public RelayCommand BrowseCommand { get; }
    public RelayCommand TestCommand { get; }

    private string _hint = "";
    public string Hint { get => _hint; private set => Set(ref _hint, value); }
    public bool HasHint => Hint.Length > 0;

    public void Refresh()
    {
        byte fn = HeadsetFunction.Setting.Value;
        var twin = _owner.QuickAccessSlots.FirstOrDefault(q => q != this && q.HeadsetFunction.Setting.Value == fn);
        Hint = _shortcut.Kind == DesktopActionKind.None ? ""
            : !HeadsetFunction.IsEnabled ? "The headphones have Quick Access turned off right now."
            : fn == 0x00 ? "Pick a headset function (any app) for this gesture: gestures set to Off aren't reported to the PC."
            : twin != null ? $"{twin.Gesture} uses the same headset function, so the PC can't tell them apart. Pick a different one for each."
            : IsOpen && string.IsNullOrWhiteSpace(_shortcut.Target) ? "Choose what to open."
            : "";
        OnPropertyChanged(nameof(HasHint));
        OnPropertyChanged(nameof(SavedText));
    }

    private Task Browse()
    {
        var dialog = new OpenFileDialog
        {
            Title = $"Open with {Gesture}",
            Filter = "Programs and shortcuts|*.exe;*.lnk;*.url;*.bat;*.cmd;*.ps1|All files|*.*",
            DereferenceLinks = false,
        };
        if (dialog.ShowDialog() == true) Target = dialog.FileName;
        return Task.CompletedTask;
    }

    public async Task RunAsync(bool fromHeadset)
    {
        if (_shortcut.Kind == DesktopActionKind.None)
        {
            if (fromHeadset) _owner.ReportQuickAccess(Gesture, "no action set on this PC", true);
            return;
        }
        await _owner.RunDesktopActionAsync(_shortcut);
        string what = IsOpen ? $"opened {_shortcut.Target}" : SelectedAction?.Name ?? _shortcut.Kind.ToString();
        _owner.ReportQuickAccess(Gesture, what, fromHeadset);
    }
}
