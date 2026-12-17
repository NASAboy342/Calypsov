namespace Calypsov.Services;

public class DownloadsFolderService : IDownloadsFolderService
{
    /// <summary>Files the operating system creates by itself; protecting them is pointless.</summary>
    private static readonly HashSet<string> SystemFileNames = new(StringComparer.OrdinalIgnoreCase)
    {
        ".DS_Store",
        ".localized",
        "desktop.ini",
        "Thumbs.db",
    };

    /// <summary>Browsers write a download under one of these extensions until it is finished.
    /// Deleting it while the browser is still writing would break the download.</summary>
    private static readonly HashSet<string> UnfinishedDownloadExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".crdownload",
        ".download",
        ".part",
        ".opdownload",
    };

    private readonly string _downloadsFolderPath;

    public DownloadsFolderService(string downloadsFolderPath)
    {
        _downloadsFolderPath = downloadsFolderPath;
    }

    public static string GetDefaultDownloadsFolderPath()
    {
        var userProfileFolderPath = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        return Path.Combine(userProfileFolderPath, "Downloads");
    }

    public IReadOnlyList<string> GetFilePaths()
    {
        if (!Directory.Exists(_downloadsFolderPath))
            return Array.Empty<string>();

        return Directory.EnumerateFiles(_downloadsFolderPath)
            .Where(filePath => !IsSystemFileOrUnfinishedDownload(filePath))
            .ToList();
    }

    public IReadOnlyList<string> GetFolderPaths()
    {
        if (!Directory.Exists(_downloadsFolderPath))
            return Array.Empty<string>();

        return Directory.EnumerateDirectories(_downloadsFolderPath).ToList();
    }

    private static bool IsSystemFileOrUnfinishedDownload(string filePath)
    {
        return SystemFileNames.Contains(Path.GetFileName(filePath))
            || UnfinishedDownloadExtensions.Contains(Path.GetExtension(filePath));
    }
}
