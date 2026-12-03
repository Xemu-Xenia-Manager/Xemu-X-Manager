namespace XemuXManager.Xemu;

public static class XemuAppDataPaths
{
    public static string RootDirectory
    {
        get
        {
            return Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "Xemu-X-Manager");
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
}