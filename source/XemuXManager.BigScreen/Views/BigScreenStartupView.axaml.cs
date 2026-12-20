using Avalonia.Controls;

namespace XemuXManager.BigScreen.Views;

public partial class BigScreenStartupView : UserControl
{
    public BigScreenStartupView()
    {
        InitializeComponent();
    }

    public void ShowMissingFiles(IEnumerable<string> missingFiles)
    {
        string files = string.Join(", ", missingFiles);
        StartupMessageText.Text = "Big Screen cannot start yet.";
        MissingFilesText.Text = $"Add these to continue: {files}.";
        MissingFilesText.IsVisible = true;
        StartupProgressBar.IsVisible = false;
        StartupExitHintText.IsVisible = true;
    }
}