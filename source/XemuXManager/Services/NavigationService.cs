using XemuXManager.Xemu;

namespace XemuXManager.Services;

public sealed class NavigationService
{
    public void NavigateToPerGameSettings(GameEntry game)
    {
        if (App.MainWindow is IXemuNavigationHost host)
        {
            host.ShowPerGameSettings(game);
        }
    }

    public void NavigateToGameInfo(GameEntry game, bool focusRename = false)
    {
        if (App.MainWindow is IXemuNavigationHost host)
        {
            host.ShowGameInfo(game, focusRename);
        }
    }

    public Task NavigateToTag(string tag)
    {
        if (tag == "XemuDashboard" && App.MainWindow is IXemuNavigationHost dashboardHost)
        {
            dashboardHost.ShowDashboard();
        }

        if (tag == "XemuLibrary" && App.MainWindow is IXemuNavigationHost host)
        {
            host.ShowLibrary();
        }

        return Task.CompletedTask;
    }
}