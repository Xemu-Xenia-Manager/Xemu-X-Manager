using System.ComponentModel;

namespace XemuXManager.BigScreen.Views;

public sealed class GamepadKeyboardKey : INotifyPropertyChanged
{
    private string _displayText;
    private bool _isFocused;

    public char Character { get; }
    public char ShiftedCharacter { get; }
    public bool IsLetter { get; }
    public GamepadKeyboardKeyAction Action { get; }
    public int Row { get; }
    public int Column { get; }
    public double KeyWidth { get; }

    public string DisplayText
    {
        get
        {
            return _displayText;
        }
        set
        {
            if (_displayText == value)
            {
                return;
            }

            _displayText = value;
            OnPropertyChanged(nameof(DisplayText));
        }
    }

    public bool IsFocused
    {
        get
        {
            return _isFocused;
        }
        set
        {
            if (_isFocused == value)
            {
                return;
            }

            _isFocused = value;
            OnPropertyChanged(nameof(IsFocused));
        }
    }

    public GamepadKeyboardKey(
        char character,
        char shiftedCharacter,
        bool isLetter,
        GamepadKeyboardKeyAction action,
        int row,
        int column,
        double keyWidth = 44)
    {
        Character = character;
        ShiftedCharacter = shiftedCharacter;
        IsLetter = isLetter;
        Action = action;
        Row = row;
        Column = column;
        KeyWidth = keyWidth;
        _displayText = character.ToString();
    }

    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged(string propertyName)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}

public enum GamepadKeyboardKeyAction
{
    Type,
    Shift,
    Tab,
    Space,
    Backspace,
    CapsLock,
    CursorLeft,
    CursorRight
}