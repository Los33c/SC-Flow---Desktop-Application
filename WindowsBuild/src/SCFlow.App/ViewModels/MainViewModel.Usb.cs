using System.Collections.ObjectModel;
using SCFlow.Protocol.Device;

namespace SCFlow.App.ViewModels;

public sealed partial class MainViewModel
{
    public bool HasUsbBrowser => _headset?.HasUsbBrowser == true;
    public string UsbStatus => _headset?.UsbStatus is { Length: > 0 } s ? s : "";
    public ObservableCollection<UsbItem> UsbFolders { get; } = new();
    public ObservableCollection<UsbItem> UsbFiles { get; } = new();

    private UsbItem? _usbFolder;
    public UsbItem? SelectedUsbFolder
    {
        get => _usbFolder;
        set { if (Set(ref _usbFolder, value) && value != null) _ = App.Run(() => LoadUsbFilesAsync(value)); }
    }

    public UsbItem? SelectedUsbFile { get; set; }

    public RelayCommand UsbRefreshCommand => _usbRefresh ??= new RelayCommand(LoadUsbFoldersAsync, () => IsConnected && HasUsbBrowser);
    private RelayCommand? _usbRefresh;

    public RelayCommand UsbPlayCommand => _usbPlay ??= new RelayCommand(
        p => _headset!.PlayUsbItemAsync((UsbItem)(p ?? SelectedUsbFile!)), p => IsConnected && (p ?? SelectedUsbFile) != null);
    private RelayCommand? _usbPlay;

    private async Task LoadUsbFoldersAsync()
    {
        var list = await _headset!.BrowseUsbFoldersAsync();
        UsbFolders.Clear(); UsbFiles.Clear();
        foreach (var f in list) UsbFolders.Add(f);
        Status = list.Count == 0 ? "The USB drive has no folders." : $"{list.Count} {(list.Count == 1 ? "folder" : "folders")} on the USB drive";
    }

    private async Task LoadUsbFilesAsync(UsbItem folder)
    {
        var list = await _headset!.BrowseUsbFilesAsync(folder);
        UsbFiles.Clear();
        foreach (var f in list) UsbFiles.Add(f);
    }
}
