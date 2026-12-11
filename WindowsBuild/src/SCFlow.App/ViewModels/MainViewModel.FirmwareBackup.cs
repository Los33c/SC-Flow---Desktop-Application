using System.IO;
using System.Text;
using System.Windows;
using Microsoft.Win32;
using SCFlow.Protocol.Update;
using SCFlow.Protocol.Update.Airoha;

namespace SCFlow.App.ViewModels;

public sealed partial class MainViewModel
{
    private bool _fwBackingUp, _fwIsBackup;
    private string _fwBackupProgress = "";
    private int _fwBackupPercent;
    private RelayCommand? _fwBackup, _fwBackupCancel;

    public bool FirmwareBackingUp => _fwBackingUp;

    public string FirmwareBackupNote =>
        !IsConnected || _headset is not { } h ? "Connect your headphones to copy the firmware that is on them to a file."
        : h.FirmwareBackupUnsupportedReason is { } why ? $"Not available: {why}."
        : "Copies the headset's memory to a file, without changing anything on it. Some headsets refuse. The copy is for safekeeping: " +
          "it can't be installed from this tab. It can contain Bluetooth pairing keys, so don't share it.";

    public int FirmwareBackupPercent { get => _fwBackupPercent; private set => Set(ref _fwBackupPercent, value); }

    public string FirmwareBackupProgress
    {
        get => _fwBackupProgress;
        private set { if (Set(ref _fwBackupProgress, value)) OnPropertyChanged(nameof(HasFirmwareBackupProgress)); }
    }
    public bool HasFirmwareBackupProgress => _fwBackupProgress.Length > 0;

    public RelayCommand CancelFirmwareBackupCommand => _fwBackupCancel ??= new RelayCommand(() =>
    {
        _headset?.CancelFirmwareTransfer();
        return Task.CompletedTask;
    }, () => _fwBackingUp);

    public RelayCommand BackupFirmwareCommand => _fwBackup ??= new RelayCommand(async () =>
    {
        if (_headset is not { } h) return;
        string model = h.Info?.ModelName ?? "headset", version = h.Info?.FirmwareVersion ?? "";
        string name = $"{model} {version} backup {DateTime.Now:yyyy-MM-dd}".Replace("  ", " ");
        foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
        var dialog = new SaveFileDialog
        {
            Title = "Save the firmware backup", FileName = name + ".flash", DefaultExt = ".flash",
            Filter = "Firmware backup (*.flash)|*.flash|All files|*.*",
        };
        if (dialog.ShowDialog() != true) return;

        _fwBackingUp = true;
        FirmwareBackupPercent = 0;
        FirmwareBackupProgress = "Opening the headset's update channel…";
        RaiseFirmwareState();
        Services.DiagnosticLog.Write("fw", $"Backup started: {model} {version}");
        try
        {
            var progress = new Progress<(string Text, int Percent)>(p =>
            {
                if (!_fwBackingUp) return;
                FirmwareBackupPercent = p.Percent;
                FirmwareBackupProgress = $"{p.Text} ({p.Percent}%)";
            });
            var backup = await h.BackupFirmwareAsync((text, percent) => ((IProgress<(string, int)>)progress).Report((text, percent)));
            var hashes = LocalFirmware.Hash(backup.Data);
            string partial = dialog.FileName + ".partial";
            await File.WriteAllBytesAsync(partial, backup.Data);
            File.Move(partial, dialog.FileName, overwrite: true);
            await File.WriteAllTextAsync(dialog.FileName + ".txt", Describe(model, version, backup, hashes));
            _fwBackingUp = false;
            FirmwareBackupProgress = $"Saved {hashes.Size / 1024:N0} KB to {dialog.FileName}" +
                (backup.Unreadable.Count == 0 ? "" : $". Incomplete: the headset refused {backup.Unreadable.Count * 4:N0} KB of it (listed in the .txt file).");
            Services.DiagnosticLog.Write("fw", $"Backup finished: {hashes.Size} bytes, {backup.Partitions.Count} partitions, {backup.Unreadable.Count} blocks refused, storage {backup.Storage}, start 0x{backup.Start:X8}");
        }
        catch (OperationCanceledException)
        {
            _fwBackingUp = false;
            FirmwareBackupProgress = "Cancelled. No file was saved.";
        }
        catch (Exception ex)
        {
            _fwBackingUp = false;
            Services.DiagnosticLog.Error("Firmware backup failed", ex);
            FirmwareBackupProgress = "Backup failed: " + ex.Message;
        }
        finally
        {
            _fwBackingUp = false;
            RaiseFirmwareState();
        }
    }, () => IsConnected && !_fwBackingUp && !_fwInstalling && _headset is { FirmwareBackupUnsupportedReason: null, FirmwareBusy: false });

    private static string Describe(string model, string version, FlashBackup backup, FirmwareHashes hashes)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"Flash memory backup of {model}, firmware {version}, made {DateTime.Now:yyyy-MM-dd HH:mm}");
        sb.AppendLine("This is a raw copy of the headset's memory, not an update file. It can contain Bluetooth pairing keys: keep it private.");
        sb.AppendLine("On a left/right pair it covers only the earbud that answered.");
        sb.AppendLine();
        sb.AppendLine($"Size:          {hashes.Size:N0} bytes");
        sb.AppendLine($"SHA-256:       {hashes.Sha256}");
        sb.AppendLine($"Storage type:  {backup.Storage}");
        sb.AppendLine($"Start address: 0x{backup.Start:X8} (offset 0 of the file)");
        sb.AppendLine();
        sb.AppendLine(backup.Partitions.Count > 0 ? "Partitions (address, length, type):" : "No known partition table was found, so this is the whole memory.");
        foreach (var p in backup.Partitions) sb.AppendLine($"  0x{p.Address:X8}  0x{p.Length:X8}  {p.Type}");
        if (backup.Unreadable.Count > 0)
        {
            sb.AppendLine().AppendLine("Refused by the headset and filled with FF (from this address to the end of its 4 KB block):");
            foreach (uint a in backup.Unreadable) sb.AppendLine($"  0x{a:X8}");
        }
        return sb.ToString();
    }
}
