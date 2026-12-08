using Avalonia.Controls;
using Avalonia.Interactivity;

namespace XemuXManager.Views.Dialogs;

public partial class ConfirmGameInfoDialog : Window, IGamepadNavigableDialog
{
    private bool _keepSelected;

    public string ActivateActionText
    {
        get
        {
            return _keepSelected ? "Keep This Info" : "Cancel";
        }
    }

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

    public void MoveSelectionByDirection(int horizontal, int vertical)
    {
        int direction = horizontal != 0 ? horizontal : vertical;
        if (direction == 0)
        {
            return;
        }

        SetSelection(direction > 0);
        (_keepSelected ? KeepButton : CancelButton).Focus();
    }

    public void ActivateSelected() => Close(_keepSelected);

    public void Cancel() => Close(false);

    private void SetSelection(bool keepSelected)
    {
        _keepSelected = keepSelected;
        CancelButton.Classes.Remove("controller-selected");
        KeepButton.Classes.Remove("controller-selected");
        (_keepSelected ? KeepButton : CancelButton).Classes.Add("controller-selected");
    }

    private void OnCancelClick(object? sender, RoutedEventArgs e) => Close(false);

    private void OnKeepClick(object? sender, RoutedEventArgs e) => Close(true);
}