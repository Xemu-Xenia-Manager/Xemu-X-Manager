using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using XemuXManager.Xemu;

namespace XemuXManager.BigScreen.ViewModels;

public sealed class BigScreenXemuSettingOption
{
    public string Value { get; }
    public string DisplayName { get; }

    public BigScreenXemuSettingOption(string value, string displayName)
    {
        Value = value;
        DisplayName = displayName;
    }

    public override string ToString() => DisplayName;
}

public partial class BigScreenXemuSettingRow : ObservableObject
{
    private object _savedValue = string.Empty;
    private int _editingIndex = -2;

    public string Key { get; }
    public string Label { get; }
    public string? SectionTitle { get; }

    public string Description
    {
        get
        {
            return XemuSettingDescriptions.GetDescription(Key);
        }
    }

    public bool HasSectionTitle
    {
        get
        {
            return SectionTitle != null;
        }
    }

    public bool IsToggle { get; }
    public bool IsComboBox { get; }
    public bool IsPath { get; }
    public bool IsText { get; }
    public bool IsFolderPath { get; }

    public bool IsTextReadOnly
    {
        get
        {
            return !IsSelected;
        }
    }

    public bool ShowBrowseHint
    {
        get
        {
            return IsPath && IsSelected;
        }
    }

    public string DisplayValue
    {
        get
        {
            return IsToggle
                ? BoolValue ? "On" : "Off"
                : IsComboBox && SelectedIndex >= 0 && SelectedIndex < Options.Count
                    ? Options[SelectedIndex].DisplayName
                    : IsComboBox
                        ? Convert.ToString(_savedValue, CultureInfo.InvariantCulture) ?? string.Empty
                        : IsPath
                            ? PathValue
                            : TextValue;
        }
    }

    public bool IsDirty
    {
        get
        {
            return !EqualsAsInvariantText(GetCurrentValue(), _savedValue);
        }
    }

    [ObservableProperty] private bool _isSelected;
    [ObservableProperty] private bool _isEditing;
    [ObservableProperty] private bool _boolValue;
    [ObservableProperty] private int _selectedIndex = -1;
    [ObservableProperty] private string _pathValue = string.Empty;
    [ObservableProperty] private string _textValue = string.Empty;

    public ObservableCollection<BigScreenXemuSettingOption> Options { get; } = new ObservableCollection<BigScreenXemuSettingOption>();
    public event Action? ValueChanged;

    public BigScreenXemuSettingRow(string key, string label, string? sectionTitle, bool initialValue)
    {
        Key = key;
        Label = label;
        SectionTitle = sectionTitle;
        IsToggle = true;
        _boolValue = initialValue;
        _savedValue = initialValue;
    }

    public BigScreenXemuSettingRow(
        string key,
        string label,
        string? sectionTitle,
        IEnumerable<BigScreenXemuSettingOption> options,
        string initialValue)
    {
        Key = key;
        Label = label;
        SectionTitle = sectionTitle;
        IsComboBox = true;
        foreach (BigScreenXemuSettingOption option in options)
        {
            Options.Add(option);
        }

        _selectedIndex = FindOption(initialValue);
        _savedValue = initialValue;
    }

    public static BigScreenXemuSettingRow CreateText(
        string key,
        string label,
        string? sectionTitle,
        string initialValue) =>
        new BigScreenXemuSettingRow(key, label, sectionTitle, initialValue, false, true);

    private BigScreenXemuSettingRow(
        string key,
        string label,
        string? sectionTitle,
        string initialValue,
        bool isFolderPath,
        bool isText)
    {
        Key = key;
        Label = label;
        SectionTitle = sectionTitle;
        IsText = isText;
        IsFolderPath = isFolderPath;
        _textValue = initialValue;
        _savedValue = initialValue;
    }

    public BigScreenXemuSettingRow(
        string key,
        string label,
        string? sectionTitle,
        string? initialValue,
        bool isFolderPath = false)
    {
        Key = key;
        Label = label;
        SectionTitle = sectionTitle;
        IsPath = true;
        IsFolderPath = isFolderPath;
        _pathValue = string.IsNullOrWhiteSpace(initialValue) ? "(not set)" : initialValue;
        _savedValue = initialValue ?? string.Empty;
    }

    public object GetCurrentValue()
    {
        if (IsToggle)
        {
            return BoolValue;
        }

        if (IsComboBox && SelectedIndex >= 0 && SelectedIndex < Options.Count)
        {
            return Options[SelectedIndex].Value;
        }

        if (IsText)
        {
            return TextValue;
        }

        if (IsPath)
        {
            return PathValue == "(not set)" ? string.Empty : PathValue;
        }

        return _savedValue;
    }

    public object GetTomlValue()
    {
        if (!IsComboBox || SelectedIndex < 0 || SelectedIndex >= Options.Count)
        {
            return IsPath && PathValue == "(not set)" ? string.Empty : GetCurrentValue();
        }

        string value = Options[SelectedIndex].Value;
        if (Key == "sys.mem_limit")
        {
            return value;
        }

        if (Key is "display.ui.scale" or "audio.volume_limit")
        {
            return double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double decimalValue)
                ? decimalValue
                : value;
        }

        if (int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int integer))
        {
            return integer;
        }

        return value;
    }

    public void SetPath(string path) => PathValue = string.IsNullOrWhiteSpace(path) ? "(not set)" : path;

    public void SetValue(object value)
    {
        if (IsToggle && value is bool boolValue)
        {
            BoolValue = boolValue;
        }
        else if (IsComboBox)
        {
            string text = Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty;
            SelectedIndex = FindOption(text);
            OnPropertyChanged(nameof(IsDirty));
        }
        else if (IsPath)
        {
            SetPath(Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty);
        }
        else if (IsText)
        {
            TextValue = Convert.ToString(value, CultureInfo.InvariantCulture) ?? string.Empty;
        }
    }

    public void StartEdit()
    {
        _editingIndex = SelectedIndex;
        IsEditing = true;
    }

    public void CancelEdit()
    {
        if (IsComboBox && _editingIndex != -2)
        {
            SelectedIndex = _editingIndex;
        }

        IsEditing = false;
        _editingIndex = -2;
    }

    public void CommitEdit()
    {
        IsEditing = false;
        _editingIndex = -2;
    }

    public void MarkAsSaved()
    {
        _savedValue = GetCurrentValue();
        IsEditing = false;
        _editingIndex = -2;
        OnPropertyChanged(nameof(IsDirty));
        OnPropertyChanged(nameof(DisplayValue));
    }

    private int FindOption(string value)
    {
        for (int index = 0; index < Options.Count; index++)
        {
            string option = Options[index].Value;
            if (string.Equals(option, value, StringComparison.OrdinalIgnoreCase)
                || (double.TryParse(option, NumberStyles.Float, CultureInfo.InvariantCulture, out double optionNumber)
                    && double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out double valueNumber)
                    && optionNumber.Equals(valueNumber)))
            {
                return index;
            }
        }

        return -1;
    }

    private static bool EqualsAsInvariantText(object? left, object? right)
        => string.Equals(
            Convert.ToString(left, CultureInfo.InvariantCulture),
            Convert.ToString(right, CultureInfo.InvariantCulture),
            StringComparison.Ordinal);

    partial void OnBoolValueChanged(bool value)
    {
        OnPropertyChanged(nameof(IsDirty));
        OnPropertyChanged(nameof(DisplayValue));
        ValueChanged?.Invoke();
    }

    partial void OnIsSelectedChanged(bool value)
    {
        OnPropertyChanged(nameof(IsTextReadOnly));
        OnPropertyChanged(nameof(ShowBrowseHint));
    }

    partial void OnSelectedIndexChanged(int value)
    {
        OnPropertyChanged(nameof(IsDirty));
        OnPropertyChanged(nameof(DisplayValue));
        ValueChanged?.Invoke();
    }

    partial void OnPathValueChanged(string value)
    {
        OnPropertyChanged(nameof(IsDirty));
        OnPropertyChanged(nameof(DisplayValue));
        ValueChanged?.Invoke();
    }

    partial void OnTextValueChanged(string value)
    {
        OnPropertyChanged(nameof(IsDirty));
        OnPropertyChanged(nameof(DisplayValue));
        ValueChanged?.Invoke();
    }
}