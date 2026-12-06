namespace XemuXManager.Xemu;

public static class XemuAppDataPaths
{
    private const string AppDataDirectoryName = "Xemu-X-Manager";
    private const string LegacyAppDataDirectoryName = "Xemu-Xenia-manager";
    private const string MigrationMarker = ".legacy-app-data-migrated";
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

    internal static void MigrateLegacyData(string legacyRoot, string newRoot)
    {
        string fullLegacyRoot = Path.GetFullPath(legacyRoot);
        string fullNewRoot = Path.GetFullPath(newRoot);
        if (string.Equals(fullLegacyRoot, fullNewRoot, StringComparison.OrdinalIgnoreCase) ||
            !Directory.Exists(fullLegacyRoot))
        {
            return;
        }

        string markerPath = Path.Combine(fullNewRoot, MigrationMarker);
        if (File.Exists(markerPath))
        {
            return;
        }

        CopyMissingContents(fullLegacyRoot, fullNewRoot);
        File.WriteAllText(markerPath, string.Empty);
    }

    private static string CreateRootDirectory()
    {
        string localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        string rootDirectory = Path.Combine(localAppData, AppDataDirectoryName);
        MigrateLegacyData(Path.Combine(localAppData, LegacyAppDataDirectoryName), rootDirectory);
        return rootDirectory;
    }

    private static void CopyMissingContents(string sourceDirectory, string destinationDirectory)
    {
        Directory.CreateDirectory(destinationDirectory);

        foreach (string sourceSubdirectory in Directory.EnumerateDirectories(sourceDirectory))
        {
            string destinationSubdirectory = Path.Combine(
                destinationDirectory,
                Path.GetFileName(sourceSubdirectory));
            if (File.Exists(destinationSubdirectory))
            {
                throw new IOException($"Cannot migrate directory over file: {destinationSubdirectory}");
            }

            CopyMissingContents(sourceSubdirectory, destinationSubdirectory);
        }

        foreach (string sourceFile in Directory.EnumerateFiles(sourceDirectory))
        {
            string destinationFile = Path.Combine(destinationDirectory, Path.GetFileName(sourceFile));
            if (Directory.Exists(destinationFile))
            {
                throw new IOException($"Cannot migrate file over directory: {destinationFile}");
            }

            if (File.Exists(destinationFile))
            {
                continue;
            }

            try
            {
                File.Copy(sourceFile, destinationFile);
            }
            catch (IOException) when (File.Exists(destinationFile))
            {
            }
        }
    }
}