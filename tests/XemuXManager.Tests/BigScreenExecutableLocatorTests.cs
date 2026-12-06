using NUnit.Framework;
using XemuXManager.Views.Shell;

namespace XemuXManager.Tests;

public class BigScreenExecutableLocatorTests
{
    [Test]
    public void FindsTheRenamedExecutableBesideTheDesktopApp()
    {
        string root = Path.Combine(Path.GetTempPath(), "XemuXManager.Tests", Guid.NewGuid().ToString("N"));
        string executable = Path.Combine(root, GetExecutableName("xemu-x-manager-bigscreen"));

        try
        {
            Directory.CreateDirectory(root);
            File.WriteAllText(executable, string.Empty);

            Assert.That(MainWindow.FindBigScreenExecutable(root), Is.EqualTo(executable));
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, true);
            }
        }
    }

    [Test]
    public void FindsTheUnrenamedExecutableInTheSolutionBuildOutput()
    {
        string root = Path.Combine(Path.GetTempPath(), "XemuXManager.Tests", Guid.NewGuid().ToString("N"));
        string desktopOutput = Path.Combine(root, "source", "XemuXManager", "bin", "Release", "net10.0");
        string bigScreenOutput = Path.Combine(root, "source", "XemuXManager.BigScreen", "bin", "Release", "net10.0");
        string executable = Path.Combine(bigScreenOutput, GetExecutableName("XemuXManager.BigScreen"));

        try
        {
            Directory.CreateDirectory(desktopOutput);
            Directory.CreateDirectory(bigScreenOutput);
            File.WriteAllText(executable, string.Empty);

            Assert.That(MainWindow.FindBigScreenExecutable(desktopOutput), Is.EqualTo(executable));
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, true);
            }
        }
    }

    [Test]
    public void FindsTheUnrenamedExecutableInRuntimeSpecificBuildOutput()
    {
        string root = Path.Combine(Path.GetTempPath(), "XemuXManager.Tests", Guid.NewGuid().ToString("N"));
        string desktopOutput = Path.Combine(root, "source", "XemuXManager", "bin", "Release", "net10.0", "win-x64");
        string bigScreenOutput = Path.Combine(root, "source", "XemuXManager.BigScreen", "bin", "Release", "net10.0", "win-x64");
        string executable = Path.Combine(bigScreenOutput, GetExecutableName("XemuXManager.BigScreen"));

        try
        {
            Directory.CreateDirectory(desktopOutput);
            Directory.CreateDirectory(bigScreenOutput);
            File.WriteAllText(executable, string.Empty);

            Assert.That(MainWindow.FindBigScreenExecutable(desktopOutput), Is.EqualTo(executable));
        }
        finally
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, true);
            }
        }
    }

    private static string GetExecutableName(string baseName)
        => OperatingSystem.IsWindows() ? $"{baseName}.exe" : baseName;
}