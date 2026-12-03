using Avalonia.Controls;
using Avalonia.Interactivity;

namespace XemuXManager.Views.Dialogs;

public partial class ConfirmGameInfoDialog : Window
{
    public ConfirmGameInfoDialog()
    {
        InitializeComponent();
    }

    public ConfirmGameInfoDialog(
        string? name,
        string? titleId,
        string? tag,
        string? compatibility) : this()
    {
        MatchNameText.Text = name ?? "Unknown game";
        MatchTitleIdText.Text = $"Game ID: {titleId ?? "Not available"}";
        MatchTagText.Text = $"XDB Tag: {tag ?? "Not available"}";
        MatchCompatibilityText.Text = $"Compatibility: {compatibility ?? "Not available"}";
    }

    private void OnCancelClick(object? sender, RoutedEventArgs e) => Close(false);

    private void OnKeepClick(object? sender, RoutedEventArgs e) => Close(true);
}
