using System.Collections.ObjectModel;
using System.IO;
using System.Text;
using System.Windows;
using Microsoft.Win32;
using SCFlow.Protocol.Update;
using SCFlow.Protocol.Update.Airoha;

namespace SCFlow.App.ViewModels;

public sealed record FirmwareRow(string Label, string Value);

public sealed partial class MainViewModel
{
    private enum FwVerdict { None, Match, Unknown, Wrong }

    private string _fwPath = "", _fwVersion = "", _fwVerdictTitle = "", _fwVerdictText = "", _fwProgress = "", _fwCatalogNote = "";
    private byte[]? _fwData, _fwCatalogData;
    private string _fwCatalogSource = "";
    private FirmwareHashes? _fwHashes;
    private FirmwareCatalogCheck? _fwCheck;
    private FwVerdict _fwVerdict;
    private (string Version, string Before)? _fwAwaiting;
    private bool _fwAcknowledged, _fwInstalling;
    private RelayCommand? _fwBrowse, _fwBrowseCatalog, _fwOnline, _fwInstall, _fwCancel, _fwCopy, _fwClear;

    public ObservableCollection<FirmwareRow> FirmwareTargetRows { get; } = new();
    public ObservableCollection<FirmwareRow> FirmwareFileRows { get; } = new();
    public ObservableCollection<FirmwareRow> FirmwareCatalogRows { get; } = new();

    private FirmwareTarget? FwTarget => IsConnected ? _headset?.FirmwareTarget : null;

    public string FirmwareTargetNote =>
        !IsConnected ? "Connect your headphones to compare. You can already pick a file and check it against a catalog."
        : FwTarget == null ? "These headphones don't report firmware update support, so SC Flow can't install a file on them."
        : FwTarget.CannotInstallReason is { } why ? $"SC Flow can't install firmware on this headset: {why}."
        : "";
    public bool HasFirmwareTargetNote => FirmwareTargetNote.Length > 0;

    public string FirmwareFilePath => _fwPath.Length > 0 ? _fwPath : "No file chosen";
    public bool HasFirmwareFile => _fwData != null;
    public string FirmwareCatalogNote { get => _fwCatalogNote; private set { if (Set(ref _fwCatalogNote, value)) OnPropertyChanged(nameof(HasFirmwareCatalogNote)); } }
    public bool HasFirmwareCatalogNote => _fwCatalogNote.Length > 0;

    public string FirmwareVerdictTitle { get => _fwVerdictTitle; private set => Set(ref _fwVerdictTitle, value); }
    public string FirmwareVerdictText { get => _fwVerdictText; private set => Set(ref _fwVerdictText, value); }
    public bool FirmwareIsMatch => _fwVerdict == FwVerdict.Match;
    public bool FirmwareIsUnknown => _fwVerdict == FwVerdict.Unknown;
    public bool FirmwareIsWrong => _fwVerdict == FwVerdict.Wrong;
    public bool HasFirmwareVerdict => _fwVerdict != FwVerdict.None;

    public string FirmwareFileVersion
    {
        get => _fwVersion;
        set { if (Set(ref _fwVersion, value.Trim())) { OnPropertyChanged(nameof(FirmwareDirection)); } }
    }
    public bool FirmwareVersionEditable => HasFirmwareFile && !FirmwareIsMatch && !_fwInstalling;

    public string FirmwareDirection
    {
        get
        {
            if (FwTarget is not { } t || _fwVersion.Length == 0) return "";
            return LocalFirmware.Compare(_fwVersion, t.FirmwareVersion) switch
            {
                -1 => $"Downgrade: {t.FirmwareVersion} → {_fwVersion}",
                0 => $"Same version as installed ({t.FirmwareVersion}): this reinstalls it",
                1 => $"Upgrade: {t.FirmwareVersion} → {_fwVersion}",
                _ => $"Installed: {t.FirmwareVersion}. The two versions can't be compared.",
            };
        }
    }

    public bool FirmwareAcknowledged { get => _fwAcknowledged; set => Set(ref _fwAcknowledged, value); }
    public string FirmwareAcknowledgeText => FwTarget is { } t
        ? $"I have checked myself that this file is firmware for {t.Model} (category {t.CategoryId}, service ID {t.ServiceId})"
        : "I have checked myself that this file is firmware for the connected headset";

    public string FirmwareProgress
    {
        get => _fwProgress;
        private set
        {
            if (!Set(ref _fwProgress, value)) return;
            OnPropertyChanged(nameof(HasFirmwareProgress));
            if (value.Length > 0) Services.DiagnosticLog.Write("fw", value);
        }
    }
    public bool HasFirmwareProgress => _fwProgress.Length > 0;

    private bool FwCanInstall => IsConnected && !_fwInstalling && _fwData != null && FwTarget is { CannotInstallReason: null }
                                 && _fwVerdict is FwVerdict.Match or FwVerdict.Unknown && _fwVersion.Length > 0
                                 && (_fwVerdict == FwVerdict.Match || _fwAcknowledged) && _headset?.FirmwareBusy != true && !_fwBackingUp;

    public RelayCommand BrowseFirmwareFileCommand => _fwBrowse ??= new RelayCommand(() =>
    {
        var dialog = new OpenFileDialog { Title = "Choose a firmware file", Filter = "Firmware files (*.bin;*.fw;*.dat)|*.bin;*.fw;*.dat|All files|*.*" };
        if (dialog.ShowDialog() == true) LoadFirmwareFile(dialog.FileName);
        return Task.CompletedTask;
    }, () => !_fwInstalling);

    public RelayCommand BrowseFirmwareCatalogCommand => _fwBrowseCatalog ??= new RelayCommand(() =>
    {
        var dialog = new OpenFileDialog { Title = "Choose the catalog file (info.xml) that came with the firmware", Filter = "Sony catalog file (info.xml)|*.xml|All files|*.*" };
        if (dialog.ShowDialog() != true) return Task.CompletedTask;
        _fwCatalogData = File.ReadAllBytes(dialog.FileName);
        _fwCatalogSource = dialog.FileName;
        EvaluateFirmware();
        return Task.CompletedTask;
    }, () => HasFirmwareFile && !_fwInstalling);

    public RelayCommand CheckFirmwareOnlineCommand => _fwOnline ??= new RelayCommand(async () =>
    {
        if (FwTarget is not { } t || _headset is not { } h) return;
        FirmwareCatalogNote = "Asking Sony's update server…";
        try
        {
            _fwCatalogData = await h.FirmwareSource.GetInfoFileAsync(t.CategoryId, t.ServiceId, CancellationToken.None);
            _fwCatalogSource = $"Sony's update server, {DateTime.Now:g}";
        }
        catch (Exception ex)
        {
            FirmwareCatalogNote = "Sony's update server could not be reached: " + ex.Message;
            return;
        }
        EvaluateFirmware();
    }, () => HasFirmwareFile && FwTarget != null && !_fwInstalling);

    public RelayCommand ClearFirmwareFileCommand => _fwClear ??= new RelayCommand(() =>
    {
        _fwData = _fwCatalogData = null;
        _fwIsBackup = false;
        _fwHashes = null;
        _fwPath = _fwCatalogSource = "";
        FirmwareFileVersion = "";
        FirmwareAcknowledged = false;
        EvaluateFirmware();
        return Task.CompletedTask;
    }, () => HasFirmwareFile && !_fwInstalling);

    public RelayCommand CopyFirmwareDetailsCommand => _fwCopy ??= new RelayCommand(() =>
    {
        var sb = new StringBuilder();
        void Section(string title, IEnumerable<FirmwareRow> rows)
        {
            sb.AppendLine(title);
            foreach (var r in rows) sb.AppendLine($"  {r.Label}: {r.Value}");
        }
        Section("Connected headset", FirmwareTargetRows);
        Section("Firmware file", FirmwareFileRows);
        Section("Catalog", FirmwareCatalogRows);
        if (HasFirmwareVerdict) sb.AppendLine($"{FirmwareVerdictTitle}\n  {FirmwareVerdictText}");
        Clipboard.SetText(sb.ToString());
        return Task.CompletedTask;
    }, () => HasFirmwareFile || FirmwareTargetRows.Count > 0);

    public RelayCommand CancelFirmwareFileCommand => _fwCancel ??= new RelayCommand(() =>
    {
        _headset?.CancelFirmwareTransfer();
        return Task.CompletedTask;
    }, () => _fwInstalling);

    public RelayCommand InstallFirmwareFileCommand => _fwInstall ??= new RelayCommand(async () =>
    {
        if (!FwCanInstall || _headset is not { } h || FwTarget is not { } t || _fwData is not { } data || _fwHashes is not { } hashes) return;
        int? direction = LocalFirmware.Compare(_fwVersion, t.FirmwareVersion);
        string question =
            $"Install this firmware file on the headset?\n\n" +
            $"Headset:  {t.Model}, firmware {t.FirmwareVersion}\n" +
            $"Category / service ID:  {t.CategoryId} / {t.ServiceId}\n" +
            $"File:  {Path.GetFileName(_fwPath)}  ({hashes.Size:N0} bytes)\n" +
            $"SHA-1:  {hashes.Sha1}\n" +
            $"File version:  {_fwVersion}{(direction == -1 ? "  (older than installed: a downgrade)" : direction == 0 ? "  (same as installed)" : "")}\n" +
            $"Identification:  {FirmwareVerdictTitle}\n\n" +
            (_fwVerdict == FwVerdict.Match ? ""
                : "SC Flow could NOT confirm that this file belongs to this headset. The headset only checks that a file is intact, " +
                  "not that it is the right one: firmware for another model can leave the headset unusable.\n\n") +
            (direction == -1
                ? "Sony's app never installs an older version. The headset may refuse it, may reset its settings, or may not work " +
                  "correctly with settings made by newer firmware. SC Flow has not tried a downgrade on any headset.\n\n"
                : "") +
            (t.BatteryThreshold > 0 ? $"The battery must be at least {t.BatteryThreshold}%. " : "") +
            "Keep the headset on and near this PC and do not disconnect it: an interrupted installation can leave it unusable. " +
            "SC Flow's installers have only been run against simulated headsets, never on real hardware.";
        if (MessageBox.Show(question, "Install firmware from a file", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;

        _fwInstalling = true;
        RaiseFirmwareState();
        Services.DiagnosticLog.Write("fw", $"Install from file started: {_fwPath} ({hashes.Size} bytes, SHA-1 {hashes.Sha1}), version {_fwVersion}, " +
                                          $"headset {t.Model} {t.FirmwareVersion} ({t.CategoryId}/{t.ServiceId}), method {t.Method}, verdict {_fwVerdict}");
        try
        {
            await h.InstallFirmwareFileAsync(data, _fwPath, _fwVersion, _fwCheck?.Entry != null ? _fwCheck.Digest : FirmwareDigest.Sha1);
            Services.DiagnosticLog.Write("fw", "Install from file: installer returned");
            if (h.Infos.Find(i => i.Key == "fw:progress") is { } last) FirmwareProgress = last.Text;
            if (h.Infos.Find(i => i.Key == "fw:status") is { Text: var status } && status.Contains("reconnect to confirm", StringComparison.Ordinal))
            {
                _fwAwaiting = (_fwVersion, t.FirmwareVersion);
            }
        }
        catch (Exception ex)
        {
            Services.DiagnosticLog.Error("Install from file failed", ex);
            FirmwareProgress = "Not started: " + ex.Message;
        }
        finally
        {
            _fwInstalling = false;
            if (!ReferenceEquals(_headset, h)) ConfirmInstalledFirmware();
            RaiseFirmwareState();
        }
    }, () => FwCanInstall);

    public void LoadFirmwareFile(string path)
    {
        var info = new FileInfo(path);
        if (info.Length == 0) throw new InvalidDataException("That file is empty.");
        if (info.Length > 256 * 1024 * 1024) throw new InvalidDataException("That file is larger than 256 MB, which is not a headset firmware file.");
        _fwData = File.ReadAllBytes(path);
        _fwHashes = LocalFirmware.Hash(_fwData);
        _fwIsBackup = FlashBackup.IsBackup(_fwData);
        _fwPath = info.FullName;
        _fwCatalogData = null;
        _fwCatalogSource = "";
        if (LocalFirmware.CatalogNear(path) is { } near)
        {
            _fwCatalogData = File.ReadAllBytes(near);
            _fwCatalogSource = near;
        }
        _fwVersion = "";
        FirmwareAcknowledged = false;
        FirmwareProgress = "";
        EvaluateFirmware();
    }

    private void RefreshFirmwareTab()
    {
        FirmwareTargetRows.Clear();
        if (FwTarget is { } t)
        {
            FirmwareTargetRows.Add(new("Model", t.Model));
            FirmwareTargetRows.Add(new("Installed firmware", t.FirmwareVersion));
            FirmwareTargetRows.Add(new("Category ID", t.CategoryId));
            FirmwareTargetRows.Add(new("Service ID", t.ServiceId));
            if (t.Nation.Length > 0) FirmwareTargetRows.Add(new("Region code", t.Nation));
            if (t.SerialNumber.Length > 0) FirmwareTargetRows.Add(new("Serial number", t.SerialNumber));
            FirmwareTargetRows.Add(new("Update method", t.Method));
            if (t.BatteryThreshold > 0) FirmwareTargetRows.Add(new("Battery needed", $"{t.BatteryThreshold}% or more"));
            FirmwareTargetRows.Add(new("Catalog address", FirmwareCatalog.InfoUri(t.CategoryId, t.ServiceId).ToString()));
        }
        if (!IsConnected) _fwInstalling = false;
        ConfirmInstalledFirmware();
        EvaluateFirmware();
    }

    private void ConfirmInstalledFirmware()
    {
        if (_fwAwaiting is not { } a || _fwInstalling) return;
        if (FwTarget is not { } t)
        {
            if (!IsConnected) FirmwareProgress = $"The headset is restarting to install {a.Version}. Keep it switched on; SC Flow checks the version when it reconnects.";
            return;
        }
        _fwAwaiting = null;
        FirmwareProgress = LocalFirmware.Compare(t.FirmwareVersion, a.Version) == 0
            ? $"Finished: the headset now reports firmware {t.FirmwareVersion}."
            : t.FirmwareVersion == a.Before
                ? $"The headset reconnected but still reports firmware {t.FirmwareVersion}, not {a.Version}. It may still be installing: " +
                  "wait a few minutes and reconnect, or it may have refused the file."
                : $"The headset reconnected and reports firmware {t.FirmwareVersion} (expected {a.Version}).";
        Services.DiagnosticLog.Write("fw", $"Install from file: after reconnect the headset reports {t.FirmwareVersion} (installed {a.Version}, was {a.Before})");
    }

    private void OnFirmwareInfoChanged()
    {
        if (_fwInstalling && _headset?.Infos.Find(i => i.Key == "fw:progress") is { } p) FirmwareProgress = p.Text;
    }

    private void EvaluateFirmware()
    {
        var target = FwTarget;
        FirmwareFileRows.Clear();
        FirmwareCatalogRows.Clear();
        _fwCheck = null;
        string catalogNote = "";
        var pathIds = _fwPath.Length > 0 ? LocalFirmware.IdsFromPath(_fwPath) : null;

        if (_fwHashes is { } h)
        {
            FirmwareFileRows.Add(new("File name", Path.GetFileName(_fwPath)));
            FirmwareFileRows.Add(new("Folder", Path.GetDirectoryName(_fwPath) ?? ""));
            FirmwareFileRows.Add(new("Size", $"{h.Size:N0} bytes"));
            FirmwareFileRows.Add(new("MD5", h.Md5));
            FirmwareFileRows.Add(new("SHA-1", h.Sha1));
            FirmwareFileRows.Add(new("SHA-256", h.Sha256));
            if (pathIds is { } ids) FirmwareFileRows.Add(new("Folder layout says", $"category {ids.Category}, service ID {ids.Service}"));

            if (_fwCatalogData is { } catalog)
            {
                var candidates = new List<(string, string)>();
                if (target != null) candidates.Add((target.CategoryId, target.ServiceId));
                if (pathIds is { } p) candidates.Add(p);
                try
                {
                    if (candidates.Count == 0)
                        throw new InvalidDataException("A catalog file can only be verified against a category and service ID. Connect the headset, " +
                                                       "or keep the file in Sony's folder layout (category/service/contents/…).");
                    var check = _fwCheck = LocalFirmware.Check(catalog, _fwCatalogSource, h, [.. candidates]);
                    FirmwareCatalogRows.Add(new("Catalog", check.Source));
                    FirmwareCatalogRows.Add(new("Verified for", $"category {check.CategoryId}, service ID {check.ServiceId}" +
                                                                (check.IdsProven ? "" : " (not proven: this catalog carries no digest)")));
                    FirmwareCatalogRows.Add(new("Versions it lists", check.Versions.Count > 0 ? string.Join(", ", check.Versions) : "none"));
                    if (check.Entry is { } e)
                    {
                        FirmwareCatalogRows.Add(new("This file is", $"version {e.Version}, published as {e.FileName}"));
                        FirmwareCatalogRows.Add(new("Checksum match", $"{(check.Digest == FirmwareDigest.Md5 ? "MD5" : "SHA-1")} {e.Mac.ToLowerInvariant()}"));
                        FirmwareCatalogRows.Add(new("Applies to", e.Rules.Length > 0 ? e.Rules : "any model"));
                    }
                    else FirmwareCatalogRows.Add(new("This file is", "not listed in this catalog"));
                }
                catch (InvalidDataException ex)
                {
                    FirmwareCatalogRows.Add(new("Catalog", _fwCatalogSource));
                    catalogNote = target != null
                        ? $"This catalog file does not verify for category {target.CategoryId}, service ID {target.ServiceId}: it belongs to another device, or it is damaged. ({ex.Message})"
                        : ex.Message;
                }
            }
        }
        FirmwareCatalogNote = catalogNote;

        (_fwVerdict, string title, string text) = Verdict(target, pathIds, catalogNote.Length > 0);
        FirmwareVerdictTitle = title;
        FirmwareVerdictText = text;
        if (_fwCheck?.Entry is { Version.Length: > 0 } entry) _fwVersion = entry.Version;
        RaiseFirmwareState();
    }

    private (FwVerdict, string, string) Verdict(FirmwareTarget? target, (string Category, string Service)? pathIds, bool catalogFailed)
    {
        if (_fwHashes == null) return (FwVerdict.None, "", "");
        if (_fwIsBackup)
            return (FwVerdict.Wrong, "This is a backup, not an update file",
                "The file is a copy of a headset's whole memory. A headset can't install it through its update channel. Installing is blocked.");
        const string oldFiles = "Sony's catalog usually lists only the newest firmware, so an older file can be genuine without being listed. ";

        if (_fwCheck is { Entry: { } e } check)
        {
            string where = $"category {check.CategoryId}, service ID {check.ServiceId}";
            if (target == null)
                return (FwVerdict.Unknown, $"Sony firmware {e.Version} for {where}",
                    "The catalog lists exactly this file. Connect the headset to compare its category and service ID with these.");
            bool sameIds = check.CategoryId == target.CategoryId && check.ServiceId == target.ServiceId;
            if (!sameIds)
                return (FwVerdict.Wrong, "This file is for a different device",
                    $"The catalog that lists this file verifies for {where}. The connected {target.Model} is category {target.CategoryId}, " +
                    $"service ID {target.ServiceId}. Installing is blocked.");
            if (!e.AcceptsModel(target.Model))
                return (FwVerdict.Wrong, "This file is for a different model",
                    $"The catalog lists this file with the rule \"{e.Rules}\", which does not accept the connected {target.Model}. Installing is blocked.");
            if (!check.IdsProven)
                return (FwVerdict.Unknown, "Listed, but the catalog proves nothing",
                    "This catalog file carries no digest, so nothing ties it to the headset's service ID. Treat the file as unidentified.");
            return (FwVerdict.Match, $"Confirmed: Sony firmware {e.Version} for {target.Model}",
                $"A catalog that verifies for this headset's own category and service ID ({target.CategoryId} / {target.ServiceId}) lists a file " +
                "with exactly this checksum and size, and its model rule accepts this headset.");
        }

        if (target == null)
            return (FwVerdict.Unknown, "Not identified yet",
                "Connect the headset, and add the catalog file (info.xml) that came with the firmware if you have it.");

        if (_fwCheck is { } listed)
        {
            bool sameIds = listed.CategoryId == target.CategoryId && listed.ServiceId == target.ServiceId;
            return (FwVerdict.Unknown, "Not identified",
                (sameIds
                    ? $"The catalog verifies for this headset's service ID but does not list this file (it lists: {string.Join(", ", listed.Versions)}). "
                    : $"The catalog is for category {listed.CategoryId}, service ID {listed.ServiceId}, not this headset's, and does not list this file. ") +
                oldFiles + "SC Flow cannot tell which headset this file is for.");
        }

        string hint = pathIds is { } p
            ? p.Category == target.CategoryId && p.Service == target.ServiceId
                ? "The folder it is in follows Sony's layout for this headset's category and service ID, which is a good sign but only a folder name. "
                : $"The folder it is in is named for category {p.Category}, service ID {p.Service}, which is NOT this headset's ({target.CategoryId} / {target.ServiceId}). "
            : "";
        return (FwVerdict.Unknown, "Not identified",
            hint + (catalogFailed ? "" : "No catalog file was checked. ") + oldFiles +
            "A firmware file does not say which model it is for in a form SC Flow can read, so only a catalog file (info.xml) saved with it, " +
            "or Sony's server, can confirm it. Compare the checksums above with the source you got the file from.");
    }

    private void RaiseFirmwareState()
    {
        foreach (string name in new[]
                 {
                     nameof(FirmwareBackupNote), nameof(FirmwareBackingUp),
                     nameof(FirmwareTargetNote), nameof(HasFirmwareTargetNote), nameof(FirmwareFilePath), nameof(HasFirmwareFile),
                     nameof(FirmwareIsMatch), nameof(FirmwareIsUnknown), nameof(FirmwareIsWrong), nameof(HasFirmwareVerdict),
                     nameof(FirmwareFileVersion), nameof(FirmwareVersionEditable), nameof(FirmwareDirection), nameof(FirmwareAcknowledgeText),
                 })
            OnPropertyChanged(name);
        System.Windows.Input.CommandManager.InvalidateRequerySuggested();
    }
}
