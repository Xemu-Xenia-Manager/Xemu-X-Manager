using Avalonia.Controls;
using Avalonia.Interactivity;

namespace XemuXManager.Views.Dialogs;

public partial class ConfirmDeleteGameDialog : Window
{
    public ConfirmDeleteGameDialog()
    {
        InitializeComponent();
    }

    public string GamePath
    {
        set
        {
            GamePathText.Text = value;
        }
    }

    private void OnCancelClick(object? sender, RoutedEventArgs e) => Close(false);

    private void OnDeleteClick(object? sender, RoutedEventArgs e) => Close(true);
}