namespace XemuXManager.Views.Dialogs;

public interface IGamepadNavigableDialog
{
    string ActivateActionText { get; }

    void MoveSelectionByDirection(int horizontal, int vertical);

    void ActivateSelected();

    void Cancel();
}