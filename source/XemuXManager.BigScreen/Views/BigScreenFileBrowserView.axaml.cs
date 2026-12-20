using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using XemuXManager.BigScreen.ViewModels;

namespace XemuXManager.BigScreen.Views;

public partial class BigScreenFileBrowserView : UserControl
{
    public BigScreenFileBrowserView()
    {
        InitializeComponent();
    }

    private void OnSelectionChanged(object? sender, SelectionChangedEventArgs e)
    {
        if (DataContext is BigScreenFileBrowserViewModel viewModel
            && sender is ListBox { SelectedItem: BigScreenFileBrowserEntry entry })
        {
            viewModel.SetSelectedEntry(entry);
        }
    }

    private void OnActivateClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is BigScreenFileBrowserViewModel viewModel)
        {
            viewModel.ActivateSelectedEntry();
        }
    }

    private void OnSelectFolderClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is BigScreenFileBrowserViewModel viewModel)
        {
            viewModel.SelectCurrentFolder();
        }
    }

    private void OnCancelClick(object? sender, RoutedEventArgs e)
    {
        if (DataContext is BigScreenFileBrowserViewModel viewModel)
        {
            viewModel.Cancel();
        }
    }

    private void OnOpenHintClick(object? sender, PointerPressedEventArgs e)
    {
        if (DataContext is BigScreenFileBrowserViewModel viewModel)
        {
            viewModel.ActivateSelectedEntry();
        }
    }

    private void OnBackHintClick(object? sender, PointerPressedEventArgs e)
    {
        if (DataContext is BigScreenFileBrowserViewModel viewModel)
        {
            viewModel.Cancel();
        }
    }
}