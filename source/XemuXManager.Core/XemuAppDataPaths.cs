namespace XemuXManager.Xemu;

public static class XemuAppDataPaths
{
    private const string AppDataDirectoryName = "Xemu-X-Manager";
    private static readonly Lazy<string> CachedRootDirectory = new Lazy<string>(CreateRootDirectory);

    public static string RootDirectory
    {
        get
        {
            return CachedRootDirectory.Value;
        }
    }

    public static string InstallDirectory
    {
        get
        {
            return Path.Combine(RootDirectory, "xemu");
        }
    }

    public static string PlaytimeFile
    {
        get
        {
            return Path.Combine(RootDirectory, "playtime.json");
        }
    }

    public static string CoversDirectory
    {
        get
        {
            return Path.Combine(RootDirectory, "covers");
        }
    }

    private static string CreateRootDirectory()
    {
        string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return Path.Combine(localAppData, AppDataDirectoryName);
    }
}