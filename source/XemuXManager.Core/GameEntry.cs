using System;
using System.Collections.Generic;
using System.ComponentModel;

namespace XemuXManager.Xemu;

public class GameEntry : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    private void OnPropertyChanged(string name)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));

    public string Id { get; set; } = "";
    public string Name { get; set; } = "";
    public string FilePath { get; set; } = "";
    public string Emulator { get; set; } = "xemu";
    public string? CompatibilityStatus { get; set; }
    public string? TitleId { get; set; }
    public string? Tag { get; set; }
    public XemuMetadata? Metadata { get; set; }

    private bool _isSelected;
    private DateTime? _lastPlayed;
    private TimeSpan _timePlayed;
    private string? _backCoverPath;

    public DateTime? LastPlayed
    {
        get
        {
            return _lastPlayed;
        }
        set
        {
            if (_lastPlayed != value)
            {
                _lastPlayed = value;
                OnPropertyChanged(nameof(LastPlayed));
                OnPropertyChanged(nameof(PlaytimeDisplay));
            }
        }
    }

    public TimeSpan TimePlayed
    {
        get
        {
            return _timePlayed;
        }
        set
        {
            if (_timePlayed != value)
            {
                _timePlayed = value;
                OnPropertyChanged(nameof(TimePlayed));
                OnPropertyChanged(nameof(PlaytimeDisplay));
            }
        }
    }

    public bool IsSelected
    {
        get
        {
            return _isSelected;
        }
        set
        {
            if (_isSelected != value)
            {
                _isSelected = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsSelected)));
                OnPropertyChanged(nameof(DisplayCoverPath));
                OnPropertyChanged(nameof(HasDisplayCover));
            }
        }
    }

    public string? BackCoverPath
    {
        get
        {
            return _backCoverPath;
        }
        set
        {
            if (_backCoverPath != value)
            {
                _backCoverPath = value;
                OnPropertyChanged(nameof(BackCoverPath));
                OnPropertyChanged(nameof(DisplayCoverPath));
                OnPropertyChanged(nameof(HasDisplayCover));
            }
        }
    }

    public string? DisplayCoverPath
    {
        get
        {
            return IsSelected && !string.IsNullOrWhiteSpace(BackCoverPath)
                ? BackCoverPath
                : BoxArtPath;
        }
    }

    public bool HasDisplayCover
    {
        get
        {
            return !string.IsNullOrWhiteSpace(DisplayCoverPath);
        }
    }

    public string? BackCoverUrl
    {
        get
        {
            return Tag != null
                ? $"https://raw.githubusercontent.com/xemu-project/xdb/master/titles/{Tag}/cover_back.jpg"
                : null;
        }
    }

    private string? _boxArtPath;

    public string? BoxArtPath
    {
        get
        {
            return _boxArtPath;
        }
        set
        {
            _boxArtPath = value;
            OnPropertyChanged(nameof(BoxArtPath));
            OnPropertyChanged(nameof(HasBoxArt));
            OnPropertyChanged(nameof(DisplayCoverPath));
            OnPropertyChanged(nameof(HasDisplayCover));
        }
    }

    public bool HasBoxArt
    {
        get
        {
            return !string.IsNullOrEmpty(BoxArtPath);
        }
    }

    public string PlaytimeDisplay
    {
        get
        {
            if (TimePlayed == TimeSpan.Zero && LastPlayed == null)
            {
                return "";
            }

            List<string> parts = new List<string>();
            if (TimePlayed > TimeSpan.Zero)
            {
                parts.Add(FormatTimeSpan(TimePlayed));
            }

            if (LastPlayed.HasValue)
            {
                parts.Add($"Last: {LastPlayed.Value:MMM d}");
            }

            return string.Join(" · ", parts);
        }
    }

    private static string FormatTimeSpan(TimeSpan ts)
    {
        if (ts.TotalHours >= 1)
        {
            return $"{(int)ts.TotalHours}h {ts.Minutes}m";
        }

        return $"{ts.Minutes}m";
    }
}