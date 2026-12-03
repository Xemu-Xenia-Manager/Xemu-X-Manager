using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using XemuXManager.BigScreen.ViewModels;

namespace XemuXManager.BigScreen.Views;

public partial class BigScreenXemuSettingsView : UserControl
{
    private BigScreenXemuSettingsViewModel? _viewModel;

    public BigScreenXemuSettingsView()
    {
        InitializeComponent();
    }

    public void Bind(BigScreenXemuSettingsViewModel viewModel)
    {
        _viewModel = viewModel;
        DataContext = viewModel;
        viewModel.RowSelectionChanged += OnRowSelectionChanged;
        viewModel.TextEditRequested += OnTextEditRequested;
        viewModel.FocusFirstSetting();
    }

    private void OnRowPointerPressed(object? sender, RoutedEventArgs e)
    {
        if (_viewModel != null && sender is Control { DataContext: BigScreenXemuSettingRow row })
        {
            _viewModel.SelectRow(row);
        }
    }

    private void OnRowSelectionChanged(BigScreenXemuSettingRow row)
    {
        Dispatcher.UIThread.Post(() =>
        {
            SettingsItems.GetVisualDescendants()
                .OfType<Control>()
                .FirstOrDefault(control =>
                    control is Border && ReferenceEquals(control.DataContext, row))
                ?.BringIntoView();
        }, DispatcherPriority.Loaded);
    }

    private void OnTextEditRequested(BigScreenXemuSettingRow row)
    {
        Dispatcher.UIThread.Post(() =>
        {
            SettingsItems.GetVisualDescendants()
                .OfType<TextBox>()
                .FirstOrDefault(textBox => ReferenceEquals(textBox.DataContext, row))
                ?.Focus();
        }, DispatcherPriority.Loaded);
    }

    private void OnResetDefaultsClick(object? sender, RoutedEventArgs e)
    {
        _viewModel?.SelectResetDefaults();
        _viewModel?.ActivateSelectedRow();
    }

    private async void OnConfirmResetDefaultsClick(object? sender, RoutedEventArgs e)
    {
        if (_viewModel is not null)
        {
            await _viewModel.ConfirmResetDefaultsAsync();
        }
    }

    private void OnCancelResetDefaultsClick(object? sender, RoutedEventArgs e)
        => _viewModel?.CancelResetDefaultsConfirmation();
}