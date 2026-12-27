using System.Diagnostics;

namespace Mystats.Core.Updates;

/// <summary>
/// The installers a person downloaded by hand and left in a folder. Once a newer version is running, the ones of earlier
/// versions only take space. A file goes only when its name, the product and the version it carries all say that it is a
/// Mystats installer older than the running app; the one of the running version, or a newer one, stays.
/// </summary>
public static class SavedInstallers
{
    private const string Product = "Mystats";

    // The browser adds " (1)" to a second download, so the end of the name is open.
    private const string Pattern = "Mystats-Setup*.exe";

    /// <summary>Deletes from a folder, and never from the folders in it, the installers older than a version.</summary>
    /// <param name="folder">The folder.</param>
    /// <param name="current">The version that is running.</param>
    /// <param name="read">Reads the product and the version a file carries; the version resource of Windows by default.</param>
    public static void DeleteOlderThan(string folder, Version current, Func<string, (string? Product, string? Version)>? read = null)
    {
        ArgumentException.ThrowIfNullOrEmpty(folder);
        ArgumentNullException.ThrowIfNull(current);
        read ??= Read;
        try
        {
            foreach (string file in Directory.GetFiles(folder, Pattern, SearchOption.TopDirectoryOnly))
            {
                if (IsOlder(read(file), current))
                {
                    Delete(file);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // The folder is not there or cannot be read: there is nothing to tidy up.
        }
    }

    // The installer pads its texts with spaces.
    private static bool IsOlder((string? Product, string? Version) file, Version current) =>
        file.Product?.Trim() == Product
        && Version.TryParse(file.Version?.Trim(), out Version? version)
        && GitHubReleases.Comparable(version) < GitHubReleases.Comparable(current);

    private static (string? Product, string? Version) Read(string file)
    {
        FileVersionInfo info = FileVersionInfo.GetVersionInfo(file);
        return (info.ProductName, info.ProductVersion);
    }

    private static void Delete(string file)
    {
        try
        {
            File.Delete(file);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // It is open or protected: the next check tries again.
        }
    }
}
