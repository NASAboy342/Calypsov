namespace Calypsov.Services;

/// <summary>
/// Lists what sits directly inside the user's Downloads folder. The operating system (macOS in
/// particular) does not let the app delete the Downloads folder itself, but it does let the app
/// delete what is inside it — so protection works on the entries, never on the folder.
/// </summary>
public interface IDownloadsFolderService
{
    /// <summary>Full paths of the files directly inside Downloads, without system files and
    /// unfinished downloads. Empty when the Downloads folder does not exist.</summary>
    IReadOnlyList<string> GetFilePaths();

    /// <summary>Full paths of the folders directly inside Downloads. Empty when the Downloads
    /// folder does not exist.</summary>
    IReadOnlyList<string> GetFolderPaths();
}
