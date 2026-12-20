using Avalonia.Controls;
using Avalonia.Interactivity;

namespace XemuXManager.BigScreen.Views;

public partial class BigScreenSettingsMenuPage : UserControl
{
    private int _selectedIndex;

    public BigScreenSettingsMenuPage()
    {
        InitializeComponent();
        UpdateSelection();
    }

    public event Action? SystemSettingsRequested;
    public event Action? XemuGlobalSettingsRequested;

    public void MoveSelection(int direction)
    {
        _selectedIndex = Math.Clamp(_selectedIndex + direction, 0, 1);
        UpdateSelection();
    }

    public void ActivateSelected()
    {
        if (_selectedIndex == 0)
        {
            SystemSettingsRequested?.Invoke();
        }
        else
        {
            XemuGlobalSettingsRequested?.Invoke();
        }
    }

    private void OnSystemSettingsClick(object? sender, RoutedEventArgs e)
    {
        _selectedIndex = 0;
        UpdateSelection();
        SystemSettingsRequested?.Invoke();
    }

    private void OnXemuGlobalSettingsClick(object? sender, RoutedEventArgs e)
    {
        _selectedIndex = 1;
        UpdateSelection();
        XemuGlobalSettingsRequested?.Invoke();
    }

    private void UpdateSelection()
    {
        SystemSettingsButton.Classes.Set("selected", _selectedIndex == 0);
        XemuGlobalSettingsButton.Classes.Set("selected", _selectedIndex == 1);
    }
}