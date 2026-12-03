using System.Collections.ObjectModel;
using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using XemuXManager.Logging;

namespace XemuXManager.BigScreen.ViewModels;

public sealed partial class BigScreenFileBrowserEntry : ObservableObject
{
    public string Name { get; }
    public string FullPath { get; }
    public bool IsDirectory { get; }

    [ObservableProperty] private bool _isSelected;

    public BigScreenFileBrowserEntry(string name, string fullPath, bool isDirectory)
    {
        Name = name;
        FullPath = fullPath;
        IsDirectory = isDirectory;
    }
}

public partial class BigScreenFileBrowserViewModel : ObservableObject
{
    private readonly string _settingName;
    private readonly bool _selectFolder;
    private int _loadVersion;

    public ObservableCollection<BigScreenFileBrowserEntry> Entries { get; } = new ObservableCollection<BigScreenFileBrowserEntry>();

    [ObservableProperty] private string _currentPath = string.Empty;
    [ObservableProperty] private string _statusMessage = string.Empty;
    [ObservableProperty] private bool _isLoading;
    [ObservableProperty] private BigScreenFileBrowserEntry? _selectedEntry;

    public string CurrentPathLabel
    {
        get
        {
            return string.IsNullOrEmpty(CurrentPath) ? "This PC" : CurrentPath;
        }
    }

    public string SettingName
    {
        get
        {
            return _settingName;
        }
    }

    public bool HasStatusMessage
    {
        get
        {
            return !string.IsNullOrWhiteSpace(StatusMessage);
        }
    }

    public bool IsSelectFolderVisible
    {
        get
        {
            return _selectFolder && !IsLoading && !string.IsNullOrWhiteSpace(CurrentPath);
        }
    }

    public event Action<string>? PathSelected;
    public event Action? CancelRequested;

    public BigScreenFileBrowserViewModel(string settingName, string? initialPath, bool selectFolder)
    {
        _settingName = settingName;
        _selectFolder = selectFolder;
        _currentPath = initialPath ?? string.Empty;
    }

    public async Task InitializeAsync()
    {
        string path = CurrentPath;
        try
        {
            if (string.IsNullOrWhiteSpace(path))
            {
                await LoadDrivesAsync();
                return;
            }

            path = Path.GetFullPath(path);
            if (File.Exists(path))
            {
                string? parent = Path.GetDirectoryName(path);
                if (!string.IsNullOrWhiteSpace(parent))
                {
                    await LoadDirectoryAsync(parent, path);
                    return;
                }
            }

            if (Directory.Exists(path))
            {
                await LoadDirectoryAsync(path);
                return;
            }

            string? existingParent = Path.GetDirectoryName(path);
            if (!string.IsNullOrWhiteSpace(existingParent) && Directory.Exists(existingParent))
            {
                StatusMessage = "The saved path does not exist. Choose a replacement.";
                await LoadDirectoryAsync(existingParent);
                return;
            }

            StatusMessage = "The saved path does not exist. Choose a replacement.";
            await LoadDrivesAsync();
        }
        catch (Exception ex) when (IsFileSystemException(ex))
        {
            Logger.Error<BigScreenFileBrowserViewModel>("Could not open the saved Xemu setting path.");
            Logger.LogExceptionDetails<BigScreenFileBrowserViewModel>(ex);
            StatusMessage = "Could not open the saved path. Choose another location.";
            await LoadDrivesAsync();
        }
    }

    public void MoveSelectionByDirection(int horizontal, int vertical)
    {
        if (Entries.Count == 0 || (horizontal == 0 && vertical == 0))
        {
            return;
        }

        int direction = vertical != 0 ? vertical : horizontal;
        int currentIndex = SelectedEntry is BigScreenFileBrowserEntry entry
            ? Entries.IndexOf(entry)
            : 0;
        int nextIndex = Math.Clamp(currentIndex + direction, 0, Entries.Count - 1);
        SelectEntry(Entries[nextIndex]);
    }

    public void ActivateSelectedEntry()
    {
        if (IsLoading || SelectedEntry is not BigScreenFileBrowserEntry entry)
        {
            return;
        }

        if (entry.IsDirectory)
        {
            _ = LoadDirectoryAsync(entry.FullPath);
        }
        else if (!_selectFolder)
        {
            PathSelected?.Invoke(entry.FullPath);
        }
    }

    public void SelectCurrentFolder()
    {
        if (IsSelectFolderVisible)
        {
            PathSelected?.Invoke(CurrentPath);
        }
    }

    public void SetSelectedEntry(BigScreenFileBrowserEntry entry)
    {
        if (Entries.Contains(entry))
        {
            SelectEntry(entry);
        }
    }

    public void Cancel() => CancelRequested?.Invoke();

    public bool NavigateBack()
    {
        if (IsLoading)
        {
            return true;
        }

        if (string.IsNullOrWhiteSpace(CurrentPath))
        {
            CancelRequested?.Invoke();
            return true;
        }

        string? parent = Directory.GetParent(CurrentPath)?.FullName;
        if (string.IsNullOrWhiteSpace(parent) || string.Equals(parent, CurrentPath, StringComparison.OrdinalIgnoreCase))
        {
            _ = LoadDrivesAsync();
        }
        else
        {
            _ = LoadDirectoryAsync(parent);
        }

        return true;
    }

    private async Task LoadDirectoryAsync(string path, string? preferredSelection = null)
    {
        int version = Interlocked.Increment(ref _loadVersion);
        IsLoading = true;
        StatusMessage = string.Empty;
        CurrentPath = path;
        Entries.Clear();
        SelectedEntry = null;
        try
        {
            List<BigScreenFileBrowserEntry> entries = await Task.Run(() =>
            {
                List<BigScreenFileBrowserEntry> result = new List<BigScreenFileBrowserEntry>();
                result.AddRange(Directory.GetDirectories(path)
                    .Select(directory => new BigScreenFileBrowserEntry(
                        Path.GetFileName(Path.TrimEndingDirectorySeparator(directory)),
                        directory,
                        true))
                    .OrderBy(item => item.Name, StringComparer.OrdinalIgnoreCase));
                result.AddRange(Directory.GetFiles(path)
                    .Select(file => new BigScreenFileBrowserEntry(
                        Path.GetFileName(file),
                        file,
                        false))
                    .OrderBy(item => item.Name, StringComparer.OrdinalIgnoreCase));
                return result;
            });

            if (version != Volatile.Read(ref _loadVersion))
            {
                return;
            }

            foreach (BigScreenFileBrowserEntry entry in entries)
            {
                Entries.Add(entry);
            }

            BigScreenFileBrowserEntry? initial = preferredSelection is null
                ? null
                : Entries.FirstOrDefault(entry => string.Equals(
                    entry.FullPath,
                    preferredSelection,
                    StringComparison.OrdinalIgnoreCase));
            SelectEntry(initial ?? Entries.FirstOrDefault());
        }
        catch (Exception ex) when (IsFileSystemException(ex))
        {
            Logger.Error<BigScreenFileBrowserViewModel>($"Could not browse the path for {_settingName}.");
            Logger.LogExceptionDetails<BigScreenFileBrowserViewModel>(ex);
            StatusMessage = "This location cannot be accessed.";
        }
        finally
        {
            if (version == Volatile.Read(ref _loadVersion))
            {
                IsLoading = false;
                OnPropertyChanged(nameof(IsSelectFolderVisible));
            }
        }
    }

    private async Task LoadDrivesAsync()
    {
        int version = Interlocked.Increment(ref _loadVersion);
        IsLoading = true;
        CurrentPath = string.Empty;
        Entries.Clear();
        SelectedEntry = null;
        StatusMessage = string.Empty;
        try
        {
            List<BigScreenFileBrowserEntry> drives = await Task.Run(() =>
                DriveInfo.GetDrives()
                    .Select(drive => new BigScreenFileBrowserEntry(drive.Name, drive.Name, true))
                    .OrderBy(drive => drive.Name, StringComparer.OrdinalIgnoreCase)
                    .ToList());

            if (version != Volatile.Read(ref _loadVersion))
            {
                return;
            }

            foreach (BigScreenFileBrowserEntry drive in drives)
            {
                Entries.Add(drive);
            }

            SelectEntry(Entries.FirstOrDefault());
        }
        catch (Exception ex) when (IsFileSystemException(ex))
        {
            Logger.Error<BigScreenFileBrowserViewModel>("Could not enumerate filesystem drives.");
            Logger.LogExceptionDetails<BigScreenFileBrowserViewModel>(ex);
            StatusMessage = "Could not list available drives.";
        }
        finally
        {
            if (version == Volatile.Read(ref _loadVersion))
            {
                IsLoading = false;
            }
        }
    }

    private void SelectEntry(BigScreenFileBrowserEntry? entry)
    {
        if (SelectedEntry is BigScreenFileBrowserEntry previous)
        {
            previous.IsSelected = false;
        }

        SelectedEntry = entry;
        if (entry != null)
        {
            entry.IsSelected = true;
        }
    }

    private static bool IsFileSystemException(Exception ex)
        => ex is IOException or UnauthorizedAccessException or ArgumentException or
            NotSupportedException or System.Security.SecurityException;

    partial void OnCurrentPathChanged(string value)
    {
        OnPropertyChanged(nameof(CurrentPathLabel));
        OnPropertyChanged(nameof(IsSelectFolderVisible));
    }

    partial void OnStatusMessageChanged(string value)
        => OnPropertyChanged(nameof(HasStatusMessage));

    partial void OnSelectedEntryChanged(BigScreenFileBrowserEntry? value)
        => OnPropertyChanged(nameof(IsSelectFolderVisible));

    partial void OnIsLoadingChanged(bool value)
        => OnPropertyChanged(nameof(IsSelectFolderVisible));
}