using Calypsov.Services;

namespace Calypsov.Test.Services;

public class DownloadsFolderServiceTest
{
    private string _temporaryDownloadsFolderPath = "";

    [SetUp]
    public void SetUp()
    {
        _temporaryDownloadsFolderPath = Path.Combine(Path.GetTempPath(), "CalypsovDownloadsTest-" + Guid.NewGuid());
        Directory.CreateDirectory(_temporaryDownloadsFolderPath);
    }

    [TearDown]
    public void TearDown()
    {
        Directory.Delete(_temporaryDownloadsFolderPath, true);
    }

    [Test]
    public void GetFilePaths_FolderMissing_ReturnsEmpty()
    {
        var serviceUnderTest = new DownloadsFolderService(Path.Combine(_temporaryDownloadsFolderPath, "missing"));

        Assert.That(serviceUnderTest.GetFilePaths(), Is.Empty);
        Assert.That(serviceUnderTest.GetFolderPaths(), Is.Empty);
    }

    [Test]
    public void GetFilePaths_MixedContents_ReturnsOnlyTopLevelRealFiles()
    {
        File.WriteAllText(Path.Combine(_temporaryDownloadsFolderPath, "report.pdf"), "a");
        File.WriteAllText(Path.Combine(_temporaryDownloadsFolderPath, ".DS_Store"), "a");
        File.WriteAllText(Path.Combine(_temporaryDownloadsFolderPath, ".localized"), "a");
        File.WriteAllText(Path.Combine(_temporaryDownloadsFolderPath, "movie.mp4.crdownload"), "a");
        var subfolderPath = Directory.CreateDirectory(Path.Combine(_temporaryDownloadsFolderPath, "photos")).FullName;
        File.WriteAllText(Path.Combine(subfolderPath, "nested.jpg"), "a");
        var serviceUnderTest = new DownloadsFolderService(_temporaryDownloadsFolderPath);

        var filePaths = serviceUnderTest.GetFilePaths();

        Assert.That(filePaths, Is.EqualTo(new[] { Path.Combine(_temporaryDownloadsFolderPath, "report.pdf") }));
    }

    [Test]
    public void GetFolderPaths_MixedContents_ReturnsOnlyTopLevelFolders()
    {
        File.WriteAllText(Path.Combine(_temporaryDownloadsFolderPath, "report.pdf"), "a");
        var subfolderPath = Directory.CreateDirectory(Path.Combine(_temporaryDownloadsFolderPath, "photos")).FullName;
        Directory.CreateDirectory(Path.Combine(subfolderPath, "deeper"));
        var serviceUnderTest = new DownloadsFolderService(_temporaryDownloadsFolderPath);

        Assert.That(serviceUnderTest.GetFolderPaths(), Is.EqualTo(new[] { subfolderPath }));
    }

    [Test]
    public void GetDefaultDownloadsFolderPath_EndsWithDownloads()
    {
        Assert.That(Path.GetFileName(DownloadsFolderService.GetDefaultDownloadsFolderPath()), Is.EqualTo("Downloads"));
    }
}
