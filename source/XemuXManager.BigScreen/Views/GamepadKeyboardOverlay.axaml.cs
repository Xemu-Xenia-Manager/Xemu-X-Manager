using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace XemuXManager.BigScreen.Views;

public partial class GamepadKeyboardOverlay : UserControl, INotifyPropertyChanged
{
    private readonly TextBox _target;
    private readonly string _originalText;
    private readonly int _originalCaretIndex;
    private readonly List<List<GamepadKeyboardKey>> _rows = new List<List<GamepadKeyboardKey>>();
    private string _buffer;
    private int _cursorRow = 1;
    private int _cursorColumn;
    private int _textCursor;
    private int _selectionStart;
    private int _selectionEnd;
    private bool _replaceSelectionOnNextCharacter;
    private bool _isShifted;
    private bool _isCapsLock;

    public List<GamepadKeyboardKey> Row0Keys { get; private set; } = new List<GamepadKeyboardKey>();
    public List<GamepadKeyboardKey> Row1Keys { get; private set; } = new List<GamepadKeyboardKey>();
    public List<GamepadKeyboardKey> Row2Keys { get; private set; } = new List<GamepadKeyboardKey>();
    public List<GamepadKeyboardKey> Row3Keys { get; private set; } = new List<GamepadKeyboardKey>();
    public List<GamepadKeyboardKey> Row4Keys { get; private set; } = new List<GamepadKeyboardKey>();

    public bool IsShifted
    {
        get
        {
            return _isShifted;
        }
        private set
        {
            if (_isShifted == value)
            {
                return;
            }

            _isShifted = value;
            OnPropertyChanged(nameof(IsShifted));
            UpdateDisplayTexts();
        }
    }

    public bool IsCapsLock
    {
        get
        {
            return _isCapsLock;
        }
        private set
        {
            if (_isCapsLock == value)
            {
                return;
            }

            _isCapsLock = value;
            OnPropertyChanged(nameof(IsCapsLock));
            UpdateDisplayTexts();
        }
    }

    public string CursorText
    {
        get
        {
            int position = Math.Clamp(_textCursor, 0, _buffer.Length);
            return _buffer.Insert(position, "▏");
        }
    }

    public event Action<TextBox, bool>? Finished;
    public new event PropertyChangedEventHandler? PropertyChanged;

    public GamepadKeyboardOverlay() : this(new TextBox())
    {
    }

    public GamepadKeyboardOverlay(TextBox target)
    {
        InitializeComponent();
        _target = target;
        _originalText = target.Text ?? string.Empty;
        _buffer = _originalText;
        _originalCaretIndex = Math.Clamp(target.CaretIndex, 0, _buffer.Length);
        _textCursor = _originalCaretIndex;
        _selectionStart = Math.Clamp(target.SelectionStart, 0, _buffer.Length);
        _selectionEnd = Math.Clamp(target.SelectionEnd, 0, _buffer.Length);
        _replaceSelectionOnNextCharacter = _selectionStart == 0
                                           && _selectionEnd == _buffer.Length
                                           && _buffer.Length > 0;

        BuildLayout();
        UpdateDisplayTexts();
        UpdateKeyStates();
        DataContext = this;
    }

    public void MoveSelectionByDirection(int horizontal, int vertical)
    {
        if (horizontal == 0 && vertical == 0)
        {
            return;
        }

        int nextRow = Math.Clamp(_cursorRow + vertical, 0, _rows.Count - 1);
        int nextColumn = vertical == 0
            ? Math.Clamp(_cursorColumn + horizontal, 0, _rows[nextRow].Count - 1)
            : Math.Clamp(_cursorColumn, 0, _rows[nextRow].Count - 1);

        _cursorRow = nextRow;
        _cursorColumn = nextColumn;
        UpdateKeyStates();
    }

    public void ActivateSelectedKey()
        => Activate(_rows[_cursorRow][_cursorColumn]);

    public void DeletePreviousCharacter()
        => DeleteCharacter();

    public void ToggleCapsLock()
        => IsCapsLock = !IsCapsLock;

    public void Confirm()
        => Complete(true);

    public void Cancel()
    {
        _buffer = _originalText;
        _target.Text = _originalText;
        _textCursor = _originalCaretIndex;
        _target.CaretIndex = _textCursor;
        OnPropertyChanged(nameof(CursorText));
        Complete(false);
    }

    private void BuildLayout()
    {
        Row0Keys = BuildTypedRow("`1234567890-=", "~!@#$%^&*()_+", 0, 0);
        Row1Keys = BuildTypedRow("qwertyuiop[]\\", "QWERTYUIOP{}|", 1, 10);
        Row2Keys = BuildTypedRow("asdfghjkl;'", "ASDFGHJKL:\"", 2, 9);
        Row3Keys = BuildTypedRow("zxcvbnm,./", "ZXCVBNM<>?", 3, 7);
        Row4Keys = new List<GamepadKeyboardKey>
        {
            new GamepadKeyboardKey('⇧', '⇧', false, GamepadKeyboardKeyAction.Shift, 4, 0, 76),
            new GamepadKeyboardKey('\t', '\t', false, GamepadKeyboardKeyAction.Tab, 4, 1, 56),
            new GamepadKeyboardKey('<', '<', false, GamepadKeyboardKeyAction.CursorLeft, 4, 2, 44),
            new GamepadKeyboardKey(' ', ' ', false, GamepadKeyboardKeyAction.Space, 4, 3, 180),
            new GamepadKeyboardKey('>', '>', false, GamepadKeyboardKeyAction.CursorRight, 4, 4, 44),
            new GamepadKeyboardKey('⌫', '⌫', false, GamepadKeyboardKeyAction.Backspace, 4, 5, 76),
            new GamepadKeyboardKey('C', 'C', false, GamepadKeyboardKeyAction.CapsLock, 4, 6, 76)
        };
        _rows.AddRange(new[]
        {
            Row0Keys, Row1Keys, Row2Keys, Row3Keys, Row4Keys
        });
    }

    private static List<GamepadKeyboardKey> BuildTypedRow(
        string characters,
        string shiftedCharacters,
        int row,
        int letterCount)
    {
        List<GamepadKeyboardKey> keys = new List<GamepadKeyboardKey>(characters.Length);
        for (int column = 0; column < characters.Length; column++)
        {
            keys.Add(new GamepadKeyboardKey(
                characters[column],
                shiftedCharacters[column],
                column < letterCount,
                GamepadKeyboardKeyAction.Type,
                row,
                column));
        }

        return keys;
    }

    private void Activate(GamepadKeyboardKey key)
    {
        switch (key.Action)
        {
            case GamepadKeyboardKeyAction.Type:
                char character = GetTypedCharacter(key);
                InsertCharacter(character);
                if (key.IsLetter && _isShifted && !_isCapsLock)
                {
                    IsShifted = false;
                }

                break;
            case GamepadKeyboardKeyAction.Shift:
                IsShifted = !IsShifted;
                break;
            case GamepadKeyboardKeyAction.Tab:
                InsertCharacter('\t');
                break;
            case GamepadKeyboardKeyAction.Space:
                InsertCharacter(' ');
                break;
            case GamepadKeyboardKeyAction.Backspace:
                DeleteCharacter();
                break;
            case GamepadKeyboardKeyAction.CapsLock:
                ToggleCapsLock();
                break;
            case GamepadKeyboardKeyAction.CursorLeft:
                MoveTextCursor(-1);
                break;
            case GamepadKeyboardKeyAction.CursorRight:
                MoveTextCursor(1);
                break;
        }
    }

    private char GetTypedCharacter(GamepadKeyboardKey key)
    {
        if (key.IsLetter)
        {
            return _isCapsLock != _isShifted
                ? key.ShiftedCharacter
                : key.Character;
        }

        return _isShifted ? key.ShiftedCharacter : key.Character;
    }

    private void InsertCharacter(char character)
    {
        int start = _selectionStart;
        int end = _selectionEnd;
        if (_replaceSelectionOnNextCharacter)
        {
            start = 0;
            end = _buffer.Length;
        }
        else if (start == end)
        {
            start = Math.Clamp(_textCursor, 0, _buffer.Length);
            end = start;
        }
        else if (end < start)
        {
            (start, end) = (end, start);
        }

        int newLength = _buffer.Length - (end - start) + 1;
        if (_target.MaxLength > 0 && newLength > _target.MaxLength)
        {
            return;
        }

        _buffer = _buffer.Remove(start, end - start).Insert(start, character.ToString());
        _textCursor = start + 1;
        _selectionStart = _selectionEnd = _textCursor;
        _replaceSelectionOnNextCharacter = false;
        UpdateTargetText();
    }

    private void DeleteCharacter()
    {
        int start = _selectionStart;
        int end = _selectionEnd;
        if (start == end)
        {
            int cursor = Math.Clamp(_textCursor, 0, _buffer.Length);
            if (cursor == 0)
            {
                return;
            }

            start = cursor - 1;
            end = cursor;
        }
        else if (end < start)
        {
            (start, end) = (end, start);
        }

        _buffer = _buffer.Remove(start, end - start);
        _textCursor = start;
        _selectionStart = _selectionEnd = _textCursor;
        _replaceSelectionOnNextCharacter = false;
        UpdateTargetText();
    }

    private void MoveTextCursor(int direction)
    {
        _textCursor = Math.Clamp(_textCursor + direction, 0, _buffer.Length);
        _selectionStart = _selectionEnd = _textCursor;
        _replaceSelectionOnNextCharacter = false;
        _target.CaretIndex = _textCursor;
        OnPropertyChanged(nameof(CursorText));
    }

    private void UpdateTargetText()
    {
        _target.Text = _buffer;
        _target.CaretIndex = _textCursor;
        OnPropertyChanged(nameof(CursorText));
    }

    private void UpdateDisplayTexts()
    {
        foreach (GamepadKeyboardKey key in _rows.SelectMany(row => row))
        {
            switch (key.Action)
            {
                case GamepadKeyboardKeyAction.Type:
                    key.DisplayText = GetTypedCharacter(key).ToString();
                    break;
                case GamepadKeyboardKeyAction.Shift:
                    key.DisplayText = _isShifted ? "SHIFT✓" : "SHIFT";
                    break;
                case GamepadKeyboardKeyAction.CapsLock:
                    key.DisplayText = _isCapsLock ? "CAPS✓" : "CAPS";
                    break;
                case GamepadKeyboardKeyAction.Tab:
                    key.DisplayText = "TAB";
                    break;
                case GamepadKeyboardKeyAction.Space:
                    key.DisplayText = "SPACE";
                    break;
                case GamepadKeyboardKeyAction.Backspace:
                    key.DisplayText = "⌫";
                    break;
                case GamepadKeyboardKeyAction.CursorLeft:
                    key.DisplayText = "◀";
                    break;
                case GamepadKeyboardKeyAction.CursorRight:
                    key.DisplayText = "▶";
                    break;
            }
        }
    }

    private void UpdateKeyStates()
    {
        foreach (GamepadKeyboardKey key in _rows.SelectMany(row => row))
        {
            key.IsFocused = key.Row == _cursorRow && key.Column == _cursorColumn;
        }
    }

    private void OnKeyClick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: GamepadKeyboardKey key })
        {
            _cursorRow = key.Row;
            _cursorColumn = key.Column;
            UpdateKeyStates();
            Activate(key);
        }
    }

    private void OnTypeHintClick(object? sender, PointerPressedEventArgs e)
        => ActivateSelectedKey();

    private void OnDeleteHintClick(object? sender, PointerPressedEventArgs e)
        => DeletePreviousCharacter();

    private void OnConfirmHintClick(object? sender, PointerPressedEventArgs e)
        => Confirm();

    private void OnCancelHintClick(object? sender, PointerPressedEventArgs e)
        => Cancel();

    private void OnCapsHintClick(object? sender, PointerPressedEventArgs e)
        => ToggleCapsLock();

    private void Complete(bool accepted)
        => Finished?.Invoke(_target, accepted);

    private void OnPropertyChanged(string propertyName)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}