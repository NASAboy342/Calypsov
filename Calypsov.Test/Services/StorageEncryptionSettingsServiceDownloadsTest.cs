using Calypsov.Models;
using Calypsov.Repositories;
using Calypsov.Services;
using NSubstitute;

namespace Calypsov.Test.Services;

/// <summary>Downloads-contents protection, run against real zip files inside temporary folders —
/// the real Downloads folder is never touched.</summary>
public class StorageEncryptionSettingsServiceDownloadsTest
{
    private string _temporaryRootPath = "";
    private string _temporaryDownloadsFolderPath = "";
    private AppSetting? _savedAppSetting;

    [SetUp]
    public void SetUp()
    {
        _temporaryRootPath = Path.Combine(Path.GetTempPath(), "CalypsovEncryptionTest-" + Guid.NewGuid());
        _temporaryDownloadsFolderPath = Path.Combine(_temporaryRootPath, "Downloads");
        Directory.CreateDirectory(_temporaryDownloadsFolderPath);
        Directory.CreateDirectory(Path.Combine(_temporaryRootPath, "AppData"));
        _savedAppSetting = null;
    }

    [TearDown]
    public void TearDown()
    {
        Directory.Delete(_temporaryRootPath, true);
    }

    private StorageEncryptionSettingsService CreateServiceUnderTest()
    {
        var settingRepository = Substitute.For<ISettingRepository>();
        settingRepository.GetAppDataFolder().Returns(Path.Combine(_temporaryRootPath, "AppData"));
        settingRepository.Load<AppSetting>(Arg.Any<string>()).Returns(_ => _savedAppSetting);
        settingRepository
            .When(repository => repository.Save(Arg.Any<string>(), Arg.Any<AppSetting>()))
            .Do(call => _savedAppSetting = call.Arg<AppSetting>());
        var browserProfileService = Substitute.For<IBrowserProfileService>();
        var downloadsFolderService = new DownloadsFolderService(_temporaryDownloadsFolderPath);
        return new StorageEncryptionSettingsService(settingRepository, browserProfileService, downloadsFolderService);
    }

    private string WriteDownloadsFile(string relativePath, string content = "content")
    {
        var filePath = Path.Combine(_temporaryDownloadsFolderPath, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(filePath)!);
        File.WriteAllText(filePath, content);
        return filePath;
    }

    [Test]
    public void GetDownloadsSetting_NewInstall_IsOff()
    {
        Assert.That(CreateServiceUnderTest().GetDownloadsSetting().IsIncludeDownloadsContents, Is.False);
    }

    [Test]
    public void SetDownloadsSetting_TurnOn_IsRemembered()
    {
        var serviceUnderTest = CreateServiceUnderTest();

        var result = serviceUnderTest.SetDownloadsSetting(true);

        Assert.That(result.IsIncludeDownloadsContents, Is.True);
        Assert.That(serviceUnderTest.GetDownloadsSetting().IsIncludeDownloadsContents, Is.True);
        Assert.That(_savedAppSetting!.Profiles.Single().IsIncludeDownloadsContents, Is.True);
    }

    [Test]
    public void SetDownloadsSetting_TwoProfiles_EachKeepsItsOwnValue()
    {
        var serviceUnderTest = CreateServiceUnderTest();
        var firstProfileId = serviceUnderTest.GetCurrentProfileId();
        serviceUnderTest.SetDownloadsSetting(true);

        serviceUnderTest.CreateProfile("Second", "violet", "code");

        Assert.That(serviceUnderTest.GetDownloadsSetting().IsIncludeDownloadsContents, Is.False, "a new profile starts off");
        serviceUnderTest.SwitchProfile(firstProfileId);
        Assert.That(serviceUnderTest.GetDownloadsSetting().IsIncludeDownloadsContents, Is.True);
    }

    [Test]
    public void ToggleEncryption_OnlyTheCurrentProfilesDownloadsSettingCounts()
    {
        var serviceUnderTest = CreateServiceUnderTest();
        var firstProfileId = serviceUnderTest.GetCurrentProfileId();
        var filePath = WriteDownloadsFile("report.txt");
        serviceUnderTest.SetDownloadsSetting(true);
        serviceUnderTest.CreateProfile("Second", "violet", "code");

        serviceUnderTest.ToggleEncryption();
        Assert.That(File.Exists(filePath), Is.True, "second profile has the setting off");

        serviceUnderTest.ToggleEncryption();
        serviceUnderTest.SwitchProfile(firstProfileId);
        serviceUnderTest.ToggleEncryption();
        Assert.That(File.Exists(filePath), Is.False, "first profile has the setting on");
    }

    [Test]
    public void SetDownloadsSetting_FilesAreProtected_ThrowsInvalidOperation()
    {
        var serviceUnderTest = CreateServiceUnderTest();
        WriteDownloadsFile("a.txt");
        serviceUnderTest.SetDownloadsSetting(true);
        serviceUnderTest.ToggleEncryption();

        Assert.Throws<InvalidOperationException>(() => serviceUnderTest.SetDownloadsSetting(false));
        Assert.That(serviceUnderTest.GetDownloadsSetting().IsIncludeDownloadsContents, Is.True);
    }

    [Test]
    public void ToggleEncryption_SettingOn_RemovesDownloadsContentsButKeepsDownloadsFolder()
    {
        var serviceUnderTest = CreateServiceUnderTest();
        var filePath = WriteDownloadsFile("report.txt");
        var nestedFilePath = WriteDownloadsFile(Path.Combine("photos", "nested.txt"));
        serviceUnderTest.SetDownloadsSetting(true);

        var isProtected = serviceUnderTest.ToggleEncryption();

        Assert.That(isProtected, Is.True);
        Assert.That(File.Exists(filePath), Is.False);
        Assert.That(File.Exists(nestedFilePath), Is.False);
        Assert.That(Directory.Exists(Path.Combine(_temporaryDownloadsFolderPath, "photos")), Is.False);
        Assert.That(Directory.Exists(_temporaryDownloadsFolderPath), Is.True);
    }

    [Test]
    public void ToggleEncryption_ThenToggleAgain_RestoresDownloadsContents()
    {
        var serviceUnderTest = CreateServiceUnderTest();
        var filePath = WriteDownloadsFile("report.txt", "report body");
        var nestedFilePath = WriteDownloadsFile(Path.Combine("photos", "nested.txt"), "nested body");
        serviceUnderTest.SetDownloadsSetting(true);

        serviceUnderTest.ToggleEncryption();
        var isProtected = serviceUnderTest.ToggleEncryption();

        Assert.That(isProtected, Is.False);
        Assert.That(File.ReadAllText(filePath), Is.EqualTo("report body"));
        Assert.That(File.ReadAllText(nestedFilePath), Is.EqualTo("nested body"));
    }

    [Test]
    public void ToggleEncryption_SettingOff_LeavesDownloadsAlone()
    {
        var serviceUnderTest = CreateServiceUnderTest();
        var filePath = WriteDownloadsFile("report.txt");
        var targetFolderPath = Directory.CreateDirectory(Path.Combine(_temporaryRootPath, "Other")).FullName;
        File.WriteAllText(Path.Combine(targetFolderPath, "x.txt"), "x");
        serviceUnderTest.AddTarget(EnumTargetCategory.Folder, targetFolderPath);

        serviceUnderTest.ToggleEncryption();

        Assert.That(File.Exists(filePath), Is.True);
        Assert.That(Directory.Exists(targetFolderPath), Is.False);
    }

    [Test]
    public void ToggleEncryption_SettingOn_DoesNotTouchSystemFilesOrUnfinishedDownloads()
    {
        var serviceUnderTest = CreateServiceUnderTest();
        var systemFilePath = WriteDownloadsFile(".DS_Store");
        var unfinishedFilePath = WriteDownloadsFile("movie.mp4.crdownload");
        WriteDownloadsFile("report.txt");
        serviceUnderTest.SetDownloadsSetting(true);

        serviceUnderTest.ToggleEncryption();

        Assert.That(File.Exists(systemFilePath), Is.True);
        Assert.That(File.Exists(unfinishedFilePath), Is.True);
    }

    [Test]
    public void ToggleEncryption_SettingOnAndFileTargetInsideDownloadsSubfolder_ProtectsItOnceAndRestoresIt()
    {
        var serviceUnderTest = CreateServiceUnderTest();
        var nestedFilePath = WriteDownloadsFile(Path.Combine("photos", "nested.txt"), "nested body");
        serviceUnderTest.AddTarget(EnumTargetCategory.File, nestedFilePath);
        serviceUnderTest.SetDownloadsSetting(true);

        Assert.DoesNotThrow(() => serviceUnderTest.ToggleEncryption());
        serviceUnderTest.ToggleEncryption();

        Assert.That(File.ReadAllText(nestedFilePath), Is.EqualTo("nested body"));
    }

    [Test]
    public void ToggleEncryption_SettingOnAndSameFileAlreadyATarget_DoesNotDuplicateIt()
    {
        var serviceUnderTest = CreateServiceUnderTest();
        var filePath = WriteDownloadsFile("report.txt", "report body");
        serviceUnderTest.AddTarget(EnumTargetCategory.File, filePath);
        serviceUnderTest.SetDownloadsSetting(true);

        Assert.DoesNotThrow(() => serviceUnderTest.ToggleEncryption());
        serviceUnderTest.ToggleEncryption();

        Assert.That(File.ReadAllText(filePath), Is.EqualTo("report body"));
    }

    [Test]
    public void ToggleEncryption_SettingOnAndDownloadsFolderMissing_StillProtectsOtherTargets()
    {
        Directory.Delete(_temporaryDownloadsFolderPath, true);
        var serviceUnderTest = CreateServiceUnderTest();
        var targetFolderPath = Directory.CreateDirectory(Path.Combine(_temporaryRootPath, "Other")).FullName;
        File.WriteAllText(Path.Combine(targetFolderPath, "x.txt"), "x");
        serviceUnderTest.AddTarget(EnumTargetCategory.Folder, targetFolderPath);
        serviceUnderTest.SetDownloadsSetting(true);

        Assert.That(serviceUnderTest.ToggleEncryption(), Is.True);
        Assert.That(Directory.Exists(targetFolderPath), Is.False);
    }
}
