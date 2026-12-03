using XemuXManager.Xemu;

namespace XemuXManager.Services;

public interface IXemuNavigationHost
{
    void ShowDashboard();

    void ShowLibrary();

    void ShowGameInfo(GameEntry game, bool focusRename = false);

    void ShowPerGameSettings(GameEntry game);
}