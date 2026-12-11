using System.Collections.ObjectModel;
using System.Windows.Threading;
using SCFlow.App.Services;

namespace SCFlow.App.ViewModels;

public sealed record TriggerOption(RuleTrigger Trigger, string Name, string Label, string Hint);

public sealed partial class MainViewModel
{
    private DispatcherTimer? _automationTimer;
    private AutomationRule? _activeRule, _candidate;
    private string _lastOtherApp = "";

    public static IReadOnlyList<TriggerOption> TriggerOptions { get; } =
    [
        new(RuleTrigger.AppInFront, "I'm using an app", "App", "e.g. Teams or spotify.exe"),
        new(RuleTrigger.AppRunning, "An app is open", "App", "e.g. Zoom or obs64.exe"),
        new(RuleTrigger.MicInUse, "I'm on a call or recording", "", ""),
        new(RuleTrigger.TimeOfDay, "It's a certain time", "Hours", "e.g. 08:00-17:30 or 22:00-06:00"),
        new(RuleTrigger.WifiNetwork, "I'm on a Wi-Fi network", "Wi-Fi", "e.g. Office-5G"),
        new(RuleTrigger.HeadphonesConnect, "The headphones connect", "", ""),
    ];

    public ObservableCollection<RuleRowViewModel> Rules => _rules ??= new(Settings.Rules.Select(r => new RuleRowViewModel(r, this)));
    private ObservableCollection<RuleRowViewModel>? _rules;

    public bool AutomationEnabled
    {
        get => Settings.AutomationEnabled;
        set { Settings.AutomationEnabled = value; Settings.Save(); _activeRule = _candidate = null; OnPropertyChanged(); OnPropertyChanged(nameof(ActiveRuleText)); }
    }

    public IReadOnlyList<string> ProfileNames => ["", .. Profiles.Select(p => p.Name)];

    public string FallbackProfile
    {
        get => Settings.FallbackProfile;
        set { Settings.FallbackProfile = value ?? ""; Settings.Save(); OnPropertyChanged(); }
    }

    private string _newRuleName = "", _newRuleParameter = "", _newRuleProfile = "", _newRuleTarget = "";
    private TriggerOption _newRuleTrigger = TriggerOptions[0];
    private DesktopActionOption _newRuleAction = DesktopActions.Options[0];
    public string NewRuleName { get => _newRuleName; set => Set(ref _newRuleName, value); }
    public string NewRuleParameter { get => _newRuleParameter; set => Set(ref _newRuleParameter, value); }
    public string NewRuleProfile { get => _newRuleProfile; set => Set(ref _newRuleProfile, value ?? ""); }
    public string NewRuleTarget { get => _newRuleTarget; set => Set(ref _newRuleTarget, value); }
    public TriggerOption NewRuleTrigger
    {
        get => _newRuleTrigger;
        set { if (value != null && Set(ref _newRuleTrigger, value)) { OnPropertyChanged(nameof(NewRuleNeedsParameter)); OnPropertyChanged(nameof(NewRuleCanFill)); } }
    }
    public DesktopActionOption NewRuleAction
    {
        get => _newRuleAction;
        set { if (value != null && Set(ref _newRuleAction, value)) OnPropertyChanged(nameof(NewRuleNeedsTarget)); }
    }
    public IReadOnlyList<DesktopActionOption> RuleActionOptions { get; } =
        DesktopActions.Options.Where(o => o.Kind != DesktopActionKind.CycleNoiseControl).ToList();
    public bool NewRuleNeedsParameter => _newRuleTrigger.Trigger is not (RuleTrigger.MicInUse or RuleTrigger.HeadphonesConnect);
    public bool NewRuleNeedsTarget => _newRuleAction.Kind == DesktopActionKind.Open;
    public bool NewRuleCanFill => _newRuleTrigger.Trigger is RuleTrigger.AppInFront or RuleTrigger.AppRunning or RuleTrigger.WifiNetwork;

    public RelayCommand FillRuleParameterCommand => _fillRule ??= new RelayCommand(() =>
    {
        NewRuleParameter = _newRuleTrigger.Trigger == RuleTrigger.WifiNetwork ? SystemProbe.WifiName() ?? "" : _lastOtherApp;
        if (NewRuleParameter.Length == 0)
            Status = _newRuleTrigger.Trigger == RuleTrigger.WifiNetwork
                ? "Couldn't read the Wi-Fi name. Turn on location access in Windows settings and try again."
                : "Open the app once, then come back and try again.";
        return Task.CompletedTask;
    });
    private RelayCommand? _fillRule;

    public RelayCommand AddRuleCommand => _addRule ??= new RelayCommand(() =>
    {
        var t = _newRuleTrigger.Trigger;
        string parameter = NewRuleNeedsParameter ? NewRuleParameter.Trim() : "";
        if (NewRuleNeedsParameter && parameter.Length == 0) throw new InvalidOperationException($"Fill in the {_newRuleTrigger.Label.ToLowerInvariant()} ({_newRuleTrigger.Hint}).");
        if (t == RuleTrigger.TimeOfDay && SystemProbe.ParseTimeRange(parameter) == null)
            throw new InvalidOperationException("Write the hours like 08:00-17:30.");
        if (t is RuleTrigger.AppInFront or RuleTrigger.AppRunning) parameter = SystemProbe.NormalizeProcess(parameter);
        if (NewRuleProfile.Length == 0 && _newRuleAction.Kind == DesktopActionKind.None)
            throw new InvalidOperationException("Pick a profile, a PC action, or both.");
        if (NewRuleNeedsTarget && NewRuleTarget.Trim().Length == 0) throw new InvalidOperationException("Choose what to open.");

        var rule = new AutomationRule
        {
            Name = NewRuleName.Trim(), Trigger = t, Parameter = parameter, ProfileName = NewRuleProfile,
            Action = _newRuleAction.Kind, Target = NewRuleNeedsTarget ? NewRuleTarget.Trim() : "",
        };
        Rules.Add(new RuleRowViewModel(rule, this));
        SaveRules();
        NewRuleName = NewRuleParameter = NewRuleTarget = "";
        return Task.CompletedTask;
    });
    private RelayCommand? _addRule;

    public RelayCommand DeleteRuleCommand => _deleteRule ??= new RelayCommand(p =>
    {
        Rules.Remove((RuleRowViewModel)p!);
        SaveRules();
        return Task.CompletedTask;
    });
    private RelayCommand? _deleteRule;

    public RelayCommand MoveRuleUpCommand => _moveRuleUp ??= new RelayCommand(p =>
    {
        int i = Rules.IndexOf((RuleRowViewModel)p!);
        if (i > 0) { Rules.Move(i, i - 1); SaveRules(); }
        return Task.CompletedTask;
    });
    private RelayCommand? _moveRuleUp;

    internal void SaveRules()
    {
        Settings.Rules = Rules.Select(r => r.Rule).ToList();
        Settings.Save();
        _activeRule = _candidate = null;
    }

    private string _automationNow = "";
    public string AutomationNow { get => _automationNow; private set => Set(ref _automationNow, value); }

    public string ActiveRuleText => !Settings.AutomationEnabled ? "Automation is off."
        : !IsConnected ? "Rules work while your headphones are connected."
        : _activeRule is { } r ? $"Now active: {RuleRowViewModel.Describe(r)}"
        : "No rule matches right now.";

    private static bool Matches(AutomationRule r, string? front, bool mic, string? wifi) => r.Trigger switch
    {
        RuleTrigger.AppInFront => front != null && string.Equals(front, r.Parameter, StringComparison.OrdinalIgnoreCase),
        RuleTrigger.AppRunning => SystemProbe.IsProcessRunning(r.Parameter),
        RuleTrigger.MicInUse => mic,
        RuleTrigger.TimeOfDay => SystemProbe.InTimeRange(r.Parameter, DateTime.Now),
        RuleTrigger.WifiNetwork => wifi != null && string.Equals(wifi, r.Parameter, StringComparison.OrdinalIgnoreCase),
        _ => false,
    };

    private void EvaluateRules()
    {
        string? front = SystemProbe.ForegroundProcess();
        if (front != null && !front.Equals("SCFlow", StringComparison.OrdinalIgnoreCase)) _lastOtherApp = front;
        var rules = Settings.Rules;
        bool needMic = rules.Any(r => r.Trigger == RuleTrigger.MicInUse), needWifi = rules.Any(r => r.Trigger == RuleTrigger.WifiNetwork);
        bool mic = (needMic || AutomationTabOpen) && SystemProbe.MicrophoneInUse();
        string? wifi = needWifi || AutomationTabOpen ? SystemProbe.WifiName() : null;
        if (AutomationTabOpen)
            AutomationNow = $"Now: using {(_lastOtherApp.Length > 0 ? _lastOtherApp : "—")} · mic {(mic ? "in use" : "off")} · " +
                            $"Wi-Fi {wifi ?? "—"} · {DateTime.Now:HH:mm}";

        if (!Settings.AutomationEnabled || !IsConnected || IsBusy || rules.Count == 0)
        {
            if (_activeRule != null) { _activeRule = _candidate = null; OnPropertyChanged(nameof(ActiveRuleText)); }
            return;
        }
        var match = rules.FirstOrDefault(r => r.Enabled && r.Trigger != RuleTrigger.HeadphonesConnect && Matches(r, front, mic, wifi));
        if (ReferenceEquals(match, _activeRule)) { _candidate = match; return; }

        if (!ReferenceEquals(match, _candidate)) { _candidate = match; return; }

        var previous = _activeRule;
        _activeRule = match;
        OnPropertyChanged(nameof(ActiveRuleText));
        if (match != null) RunRule(match);
        else if (previous != null && Profiles.FirstOrDefault(p => p.Name == Settings.FallbackProfile) is { } fallback)
            _ = App.Run(() => ApplyProfileAsync(fallback));
    }

    public bool AutomationTabOpen { get; set; }

    private void RunRule(AutomationRule rule)
    {
        AddLog("ℹ", $"Automation: {RuleRowViewModel.Describe(rule)}");
        if (rule.ProfileName.Length > 0 && Profiles.FirstOrDefault(p => p.Name == rule.ProfileName) is { } profile)
            _ = App.Run(() => ApplyProfileAsync(profile));
        if (rule.Action != DesktopActionKind.None)
            _ = App.Run(() => RunDesktopActionAsync(new QuickAccessShortcut { Kind = rule.Action, Target = rule.Target }));
    }

    private void RunConnectRules()
    {
        _activeRule = _candidate = null;
        if (!Settings.AutomationEnabled) return;
        foreach (var rule in Settings.Rules.Where(r => r.Enabled && r.Trigger == RuleTrigger.HeadphonesConnect)) RunRule(rule);
    }
}

public sealed class RuleRowViewModel(AutomationRule rule, MainViewModel owner) : Observable
{
    public AutomationRule Rule { get; } = rule;
    public string Title => Rule.Name.Length > 0 ? Rule.Name : Describe(Rule);
    public string Summary => Describe(Rule);
    public bool HasName => Rule.Name.Length > 0;
    public bool Enabled
    {
        get => Rule.Enabled;
        set { if (Rule.Enabled == value) return; Rule.Enabled = value; owner.SaveRules(); OnPropertyChanged(); }
    }

    public static string Describe(AutomationRule r)
    {
        string when = r.Trigger switch
        {
            RuleTrigger.AppInFront => $"Using {r.Parameter}",
            RuleTrigger.AppRunning => $"While {r.Parameter} is open",
            RuleTrigger.MicInUse => "On a call or recording",
            RuleTrigger.TimeOfDay => $"From {r.Parameter.Replace("-", " to ")}",
            RuleTrigger.WifiNetwork => $"On Wi-Fi {r.Parameter}",
            _ => "When the headphones connect",
        };
        var then = new List<string>();
        if (r.ProfileName.Length > 0) then.Add($"use {r.ProfileName}");
        if (r.Action == DesktopActionKind.Open) then.Add($"open {r.Target}");
        else if (r.Action != DesktopActionKind.None) then.Add(DesktopActions.Options.First(o => o.Kind == r.Action).Name is var a ? char.ToLowerInvariant(a[0]) + a[1..] : "");
        return $"{when} → {string.Join(" and ", then)}";
    }
}
