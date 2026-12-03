using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Extensions.DependencyInjection;
using XemuXManager.Logging;
using XemuXManager.Xemu;

namespace XemuXManager.BigScreen.ViewModels;

public partial class BigScreenXemuSettingsViewModel : ObservableObject
{
    private readonly XemuBackend _backend;
    private readonly GameEntry? _game;
    private readonly Task _loadTask;
    private Dictionary<string, object> _config = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
    private BigScreenXemuSettingRow? _editingRow;
    private int _notificationVersion;

    public ObservableCollection<BigScreenXemuSettingRow> Rows { get; } = new ObservableCollection<BigScreenXemuSettingRow>();

    [ObservableProperty] private string _statusMessage = string.Empty;
    [ObservableProperty] private string _saveNotificationMessage = "Settings Saved";
    [ObservableProperty] private bool _isSaveNotificationVisible;
    [ObservableProperty] private bool _isSettingsLoaded;
    [ObservableProperty] private bool _isResetDefaultsSelected;
    [ObservableProperty] private bool _isResetDefaultsConfirmationOpen;
    [ObservableProperty] private bool _isResetDefaultsConfirmSelected;

    public bool HasStatusMessage
    {
        get
        {
            return !string.IsNullOrWhiteSpace(StatusMessage);
        }
    }

    public bool IsEditing
    {
        get
        {
            return _editingRow != null;
        }
    }

    public BigScreenXemuSettingRow? SelectedRow
    {
        get
        {
            return Rows.FirstOrDefault(row => row.IsSelected);
        }
    }

    public bool IsFirstRowSelected
    {
        get
        {
            return Rows.Count > 0 && ReferenceEquals(SelectedRow, Rows[0]);
        }
    }

    public bool IsPathSelected
    {
        get
        {
            return !IsEditing && SelectedRow?.IsPath == true;
        }
    }

    public bool IsTextSelected
    {
        get
        {
            return !IsEditing && SelectedRow?.IsText == true;
        }
    }

    public bool IsPerGame
    {
        get
        {
            return _game is not null;
        }
    }

    public bool IsResetDefaultsCancelSelected
    {
        get
        {
            return IsResetDefaultsConfirmationOpen && !IsResetDefaultsConfirmSelected;
        }
    }

    public string PageTitle
    {
        get
        {
            return _game is null ? "Xemu Settings" : "Per-Game Settings";
        }
    }

    public string PageInstructions
    {
        get
        {
            return _game is null
                ? "Choose a setting to see its description. A edits; X saves; Y restores Xemu defaults."
                : "A edits; X saves; Y resets to global. Press Up at the first setting for Xemu defaults.";
        }
    }

    public event Action<BigScreenXemuSettingRow>? RowSelectionChanged;
    public event Action<BigScreenXemuSettingRow>? EditorOpened;
    public event Action? EditorClosed;
    public event Action<BigScreenXemuSettingRow>? BrowseRequested;
    public event Action<BigScreenXemuSettingRow>? TextEditRequested;

    public BigScreenXemuSettingsViewModel()
        : this(null)
    {
    }

    public BigScreenXemuSettingsViewModel(GameEntry? game)
    {
        _game = game;
        _backend = XemuXManager.App.Services.GetRequiredService<XemuBackend>();
        _loadTask = LoadSettingsAsync();
    }

    private async Task LoadSettingsAsync()
    {
        try
        {
            Dictionary<string, object> global = await _backend.ReadGlobalConfigAsync()
                                                ?? new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            if (_game is null)
            {
                _config = global;
            }
            else
            {
                _config = new Dictionary<string, object>(global, StringComparer.OrdinalIgnoreCase);
                Dictionary<string, object> perGame = await _backend.ReadPerGameConfigAsync(_game);
                foreach ((string key, object value) in perGame)
                {
                    _config[key] = value;
                }
            }

            AddSettings(_config, _game is not null);
            IsSettingsLoaded = true;
            if (Rows.Count > 0)
            {
                SelectRow(Rows[0]);
            }
        }
        catch (Exception ex)
        {
            Logger.Error<BigScreenXemuSettingsViewModel>("Could not load global Xemu settings.");
            Logger.LogExceptionDetails<BigScreenXemuSettingsViewModel>(ex);
            StatusMessage = "Could not load settings.";
        }
    }

    private void AddSettings(IReadOnlyDictionary<string, object> config, bool perGame)
    {
        string GetString(string key, string fallback)
        {
            return config.TryGetValue(key, out object? value) && value != null
                ? Convert.ToString(value, CultureInfo.InvariantCulture) ?? fallback
                : fallback;
        }

        bool GetBool(string key, bool fallback)
        {
            return config.TryGetValue(key, out object? value) && value is bool boolean ? boolean : fallback;
        }

        BigScreenXemuSettingOption[] Options(params string[] values)
        {
            return values.Select(value => new BigScreenXemuSettingOption(value, value)).ToArray();
        }

        void AddToggle(string key, string label, string? section = null, bool fallback = false)
        {
            Rows.Add(new BigScreenXemuSettingRow(key, label, section, GetBool(key, fallback)));
        }

        void AddCombo(
            string key,
            string label,
            string? section,
            string fallback,
            params string[] values)
        {
            Rows.Add(new BigScreenXemuSettingRow(
                key,
                label,
                section,
                Options(values),
                GetString(key, fallback)));
        }

        void AddPath(string key, string label, string? section = null, bool isFolder = false)
        {
            Rows.Add(new BigScreenXemuSettingRow(
                key,
                label,
                section,
                GetString(key, string.Empty),
                isFolder));
        }

        void AddText(string key, string label, string? section, string fallback)
        {
            Rows.Add(BigScreenXemuSettingRow.CreateText(
                key,
                label,
                section,
                GetString(key, fallback)));
        }

        AddCombo("display.window.startup_size", "Resolution", "Display", "1280x960",
            "last_used", "640x480", "720x480", "1280x720", "1280x800", "1280x960", "1920x1080",
            "2560x1440", "2560x1600", "2560x1920", "3840x2160");
        AddCombo("display.quality.surface_scale", "Resolution Scale", null, "1",
            "1", "2", "3", "4", "5", "6", "7", "8", "9", "10");
        AddToggle("display.window.fullscreen_on_startup", "Fullscreen");
        AddToggle("display.window.fullscreen_exclusive", "Exclusive Fullscreen");
        AddToggle("display.window.vsync", "VSync", fallback: true);
        AddCombo("display.renderer", "Renderer", null, "OPENGL", "OPENGL", "VULKAN", "NULL");
        AddCombo("display.filtering", "Filtering", null, "linear", "linear", "nearest");
        AddCombo("display.ui.fit", "Fit", null, "scale", "center", "scale", "stretch");
        AddCombo("display.ui.aspect_ratio", "Aspect Ratio", null, "auto", "auto", "native", "4x3", "16x9");
        AddToggle("display.ui.auto_scale", "Auto Scale", fallback: true);
        AddToggle("display.ui.show_menubar", "Menu Bar", fallback: true);
        AddToggle("display.ui.show_notifications", "Show Notifications", fallback: true);
        AddToggle("display.ui.use_animations", "UI Animations", fallback: true);
        AddCombo("display.ui.scale", "UI Scale", null, "1", "0.5", "0.75", "1", "1.25", "1.5", "2");
        AddToggle("display.ui.hide_cursor", "Hide Cursor", fallback: true);

        AddPath("sys.files.bootrom_path", "Boot ROM", "System Files");
        AddPath("sys.files.flashrom_path", "BIOS");
        AddPath("sys.files.eeprom_path", "EEPROM");
        AddPath("sys.files.hdd_path", "HDD Image");
        if (!perGame)
        {
            AddPath("general.covers_dir", "Covers Folder", isFolder: true);
        }

        AddCombo("sys.mem_limit", "Memory Limit", "System", "64", "64", "128");
        AddCombo("sys.avpack", "Video Mode", null, "hdtv",
            "hdtv", "composite", "vga", "scart", "rfu", "svideo", "none");
        AddToggle("perf.hard_fpu", "Hard FPU", fallback: true);

        AddToggle("audio.use_dsp", "Use DSP", "Audio");
        AddToggle("audio.use_dsp_jit", "Use DSP JIT");
        AddToggle("audio.hrtf", "HRTF", fallback: true);
        AddCombo("audio.volume_limit", "Volume Limit", null, "1.0", "0.5", "0.75", "1.0", "1.5", "2.0");
        AddCombo("audio.vp.num_workers", "DSP Worker Threads", null, "0", "0", "1", "2", "4", "8");

        AddToggle("perf.cache_shaders", "Cache Shaders", "Performance", true);

        AddToggle("general.skip_boot_anim", "Skip Boot Animation", "General");
        AddToggle("general.show_welcome", "Show Welcome", fallback: false);
        if (!perGame)
        {
            AddToggle("general.updates.check", "Check for Updates", fallback: true);
            AddPath("general.screenshot_dir", "Screenshot Folder", isFolder: true);
        }

        AddToggle("net.enable", "Enable Network", "Network");
        AddCombo("net.backend", "Network Backend", null, "nat", "nat", "udp", "pcap");
        AddText("net.pcap.netif", "PCAP Interface", null, string.Empty);
        AddText("net.udp.bind_addr", "UDP Bind Address", null, "0.0.0.0:9368");
        AddText("net.udp.remote_addr", "UDP Remote Address", null, "1.2.3.4:9368");

        AddToggle("input.auto_bind", "Auto Bind", "Input", true);
        AddToggle("input.allow_vibration", "Allow Vibration", fallback: true);
        AddToggle("input.background_input_capture", "Background Input Capture");
        AddPath("input.gamecontrollerdb_path", "Controller Database");
    }

    public void SelectRow(BigScreenXemuSettingRow row)
    {
        if (!Rows.Contains(row) || (ReferenceEquals(SelectedRow, row) && !IsResetDefaultsSelected))
        {
            return;
        }

        IsResetDefaultsSelected = false;
        foreach (BigScreenXemuSettingRow item in Rows)
        {
            item.IsSelected = ReferenceEquals(item, row);
        }

        RowSelectionChanged?.Invoke(row);
        OnPropertyChanged(nameof(SelectedRow));
        OnPropertyChanged(nameof(IsFirstRowSelected));
        OnPropertyChanged(nameof(IsPathSelected));
        OnPropertyChanged(nameof(IsTextSelected));
    }

    public void SelectResetDefaults()
    {
        if (_game is null)
        {
            return;
        }

        foreach (BigScreenXemuSettingRow row in Rows)
        {
            row.IsSelected = false;
        }

        IsResetDefaultsSelected = true;
        OnPropertyChanged(nameof(SelectedRow));
        OnPropertyChanged(nameof(IsFirstRowSelected));
        OnPropertyChanged(nameof(IsPathSelected));
        OnPropertyChanged(nameof(IsTextSelected));
    }

    public void MoveSelectionByDirection(int horizontal, int vertical)
    {
        if (IsResetDefaultsConfirmationOpen)
        {
            int direction = horizontal != 0 ? horizontal : vertical;
            if (direction != 0)
            {
                IsResetDefaultsConfirmSelected = direction > 0;
            }

            return;
        }

        if (_editingRow is BigScreenXemuSettingRow editingRow)
        {
            int direction = vertical != 0 ? vertical : horizontal;
            if (direction != 0 && editingRow.Options.Count > 0)
            {
                int currentIndex = editingRow.SelectedIndex < 0
                    ? direction > 0 ? -1 : 0
                    : editingRow.SelectedIndex;
                editingRow.SelectedIndex = (currentIndex + direction + editingRow.Options.Count)
                                           % editingRow.Options.Count;
            }

            return;
        }

        if (Rows.Count == 0 || vertical == 0)
        {
            return;
        }

        if (_game is not null && IsResetDefaultsSelected)
        {
            if (vertical > 0)
            {
                SelectRow(Rows[0]);
            }

            return;
        }

        if (_game is not null && vertical < 0 && IsFirstRowSelected)
        {
            SelectResetDefaults();
            return;
        }

        int selectedIndex = SelectedRow is BigScreenXemuSettingRow selectedRow
            ? Rows.IndexOf(selectedRow)
            : 0;
        int nextIndex = Math.Clamp(selectedIndex + vertical, 0, Rows.Count - 1);
        SelectRow(Rows[nextIndex]);
    }

    public void ActivateSelectedRow()
    {
        if (IsResetDefaultsConfirmationOpen)
        {
            if (IsResetDefaultsConfirmSelected)
            {
                _ = ConfirmResetDefaultsAsync();
            }
            else
            {
                CancelResetDefaultsConfirmation();
            }

            return;
        }

        if (_editingRow != null)
        {
            _editingRow.CommitEdit();
            CloseEditor();
            return;
        }

        if (_game is not null && IsResetDefaultsSelected)
        {
            IsResetDefaultsConfirmationOpen = true;
            IsResetDefaultsConfirmSelected = false;
            return;
        }

        BigScreenXemuSettingRow? row = SelectedRow;
        if (row == null)
        {
            return;
        }

        if (row.IsToggle)
        {
            row.BoolValue = !row.BoolValue;
        }
        else if (row.IsComboBox)
        {
            row.StartEdit();
            _editingRow = row;
            OnPropertyChanged(nameof(IsEditing));
            OnPropertyChanged(nameof(IsPathSelected));
            EditorOpened?.Invoke(row);
        }
        else if (row.IsPath)
        {
            BrowseRequested?.Invoke(row);
        }
        else if (row.IsText)
        {
            TextEditRequested?.Invoke(row);
        }
    }

    public bool HandleBack()
    {
        if (IsResetDefaultsConfirmationOpen)
        {
            CancelResetDefaultsConfirmation();
            return true;
        }

        if (_editingRow == null)
        {
            return false;
        }

        _editingRow.CancelEdit();
        CloseEditor();
        return true;
    }

    public void CancelResetDefaultsConfirmation()
        => IsResetDefaultsConfirmationOpen = false;

    public async Task ConfirmResetDefaultsAsync()
    {
        if (!IsResetDefaultsConfirmationOpen)
        {
            return;
        }

        IsResetDefaultsConfirmationOpen = false;
        await RestoreDefaultsAsync();
    }

    public void FocusFirstSetting()
    {
        if (Rows.Count > 0)
        {
            SelectRow(Rows[0]);
        }
    }

    public async Task SaveSettingsAsync()
    {
        await _loadTask;
        if (!IsSettingsLoaded)
        {
            StatusMessage = "Settings are not loaded; saving is unavailable.";
            return;
        }

        if (_editingRow != null)
        {
            _editingRow.CommitEdit();
            CloseEditor();
        }

        Dictionary<string, object> updated = new Dictionary<string, object>(_config, StringComparer.OrdinalIgnoreCase);
        foreach (BigScreenXemuSettingRow row in Rows.Where(row => row.IsDirty))
        {
            updated[row.Key] = row.GetTomlValue();
        }

        try
        {
            if (_game is null)
            {
                await _backend.WriteGlobalConfigAsync(updated);
            }
            else
            {
                await _backend.WritePerGameConfigAsync(_game, updated);
            }

            _config = updated;
            foreach (BigScreenXemuSettingRow row in Rows)
            {
                row.MarkAsSaved();
            }

            StatusMessage = string.Empty;
            ShowSaveNotification(_game is null ? "Settings Saved" : "Per-Game Settings Saved");
        }
        catch (Exception ex)
        {
            Logger.Error<BigScreenXemuSettingsViewModel>("Could not save global Xemu settings.");
            Logger.LogExceptionDetails<BigScreenXemuSettingsViewModel>(ex);
            StatusMessage = "Could not save global settings.";
        }
    }

    public async Task RestoreDefaultsAsync()
    {
        await _loadTask;
        if (!IsSettingsLoaded)
        {
            StatusMessage = "Settings are not loaded; defaults cannot be restored.";
            return;
        }

        if (_editingRow != null)
        {
            _editingRow.CancelEdit();
            CloseEditor();
        }

        try
        {
            Dictionary<string, object>? current = await _backend.ReadGlobalConfigAsync();
            Dictionary<string, object> defaults = XemuBackend.WithPreservedNonFirmwarePaths(
                _backend.GetDefaultConfig(),
                current ?? _config);
            if (_game is null)
            {
                await _backend.WriteGlobalConfigAsync(defaults);
                _config = defaults;
            }
            else
            {
                await _backend.WritePerGameConfigAsync(_game, defaults);
                _config = new Dictionary<string, object>(
                    current ?? _config,
                    StringComparer.OrdinalIgnoreCase);
                foreach ((string key, object value) in defaults)
                {
                    _config[key] = value;
                }
            }

            foreach (BigScreenXemuSettingRow row in Rows)
            {
                if (_config.TryGetValue(row.Key, out object? value) && value != null)
                {
                    row.SetValue(value);
                }

                row.MarkAsSaved();
            }

            StatusMessage = string.Empty;
            ShowSaveNotification("Xemu Defaults Restored");
        }
        catch (Exception ex)
        {
            Logger.Error<BigScreenXemuSettingsViewModel>(
                _game is null
                    ? "Could not restore global Xemu defaults."
                    : "Could not restore per-game Xemu defaults.");
            Logger.LogExceptionDetails<BigScreenXemuSettingsViewModel>(ex);
            StatusMessage = _game is null
                ? "Could not restore Xemu defaults."
                : "Could not restore per-game Xemu defaults.";
        }
    }

    public async Task ResetToGlobalAsync()
    {
        await _loadTask;
        if (_game is null)
        {
            StatusMessage = "Global settings cannot be reset to themselves.";
            return;
        }

        if (!IsSettingsLoaded)
        {
            StatusMessage = "Settings are not loaded; global settings cannot be restored.";
            return;
        }

        if (_editingRow is not null)
        {
            _editingRow.CancelEdit();
            CloseEditor();
        }

        try
        {
            await _backend.ResetPerGameConfigAsync(_game);
            _config = await _backend.ReadGlobalConfigAsync()
                      ?? new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);

            foreach (BigScreenXemuSettingRow row in Rows)
            {
                if (_config.TryGetValue(row.Key, out object? value) && value is not null)
                {
                    row.SetValue(value);
                }

                row.MarkAsSaved();
            }

            StatusMessage = string.Empty;
            ShowSaveNotification("Global Settings Restored");
        }
        catch (Exception ex)
        {
            Logger.Error<BigScreenXemuSettingsViewModel>("Could not reset per-game Xemu settings to global.");
            Logger.LogExceptionDetails<BigScreenXemuSettingsViewModel>(ex);
            StatusMessage = "Could not restore global settings.";
        }
    }

    private void CloseEditor()
    {
        _editingRow = null;
        OnPropertyChanged(nameof(IsEditing));
        OnPropertyChanged(nameof(IsPathSelected));
        OnPropertyChanged(nameof(IsTextSelected));
        EditorClosed?.Invoke();
    }

    private void ShowSaveNotification(string message)
    {
        int version = Interlocked.Increment(ref _notificationVersion);
        SaveNotificationMessage = message;
        IsSaveNotificationVisible = true;
        _ = HideSaveNotificationAsync(version);
    }

    private async Task HideSaveNotificationAsync(int version)
    {
        await Task.Delay(TimeSpan.FromSeconds(2));
        if (version == Volatile.Read(ref _notificationVersion))
        {
            IsSaveNotificationVisible = false;
        }
    }

    partial void OnIsResetDefaultsConfirmationOpenChanged(bool value)
        => OnPropertyChanged(nameof(IsResetDefaultsCancelSelected));

    partial void OnIsResetDefaultsConfirmSelectedChanged(bool value)
        => OnPropertyChanged(nameof(IsResetDefaultsCancelSelected));

    partial void OnStatusMessageChanged(string value) => OnPropertyChanged(nameof(HasStatusMessage));
}