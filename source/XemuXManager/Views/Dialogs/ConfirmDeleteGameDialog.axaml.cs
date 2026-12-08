using Avalonia.Controls;
using Avalonia.Interactivity;

namespace XemuXManager.Views.Dialogs;

public partial class ConfirmDeleteGameDialog : Window, IGamepadNavigableDialog
{
    private bool _deleteSelected;

    public string ActivateActionText
    {
        get
        {
            return _deleteSelected ? "Delete File" : "Cancel";
        }
    }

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

    public void MoveSelectionByDirection(int horizontal, int vertical)
    {
        int direction = horizontal != 0 ? horizontal : vertical;
        if (direction == 0)
        {
            return;
        }

        SetSelection(direction > 0);
        (_deleteSelected ? DeleteButton : CancelButton).Focus();
    }

    public void ActivateSelected() => Close(_deleteSelected);

    public void Cancel() => Close(false);

    private void SetSelection(bool deleteSelected)
    {
        _deleteSelected = deleteSelected;
        CancelButton.Classes.Remove("controller-selected");
        DeleteButton.Classes.Remove("controller-selected");
        (_deleteSelected ? DeleteButton : CancelButton).Classes.Add("controller-selected");
    }

    private void OnCancelClick(object? sender, RoutedEventArgs e) => Close(false);

    private void OnDeleteClick(object? sender, RoutedEventArgs e) => Close(true);
}