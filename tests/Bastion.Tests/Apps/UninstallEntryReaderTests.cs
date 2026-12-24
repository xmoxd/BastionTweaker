using Bastion.Core.Enums;
using Bastion.Core.Models;
using Bastion.Core.Services;

namespace Bastion.Tests.Apps;

/// <summary>
/// Uninstall entries become the apps Settings would list: system components, updates,
/// entries without a name or an uninstaller and entries that can't be removed are left
/// out; dates, sizes and icons are read as Windows writes them.
/// </summary>
public sealed class UninstallEntryReaderTests
{
    #region Public Methods
    [Fact]
    public void AnEntryBecomesADesktopAppWithItsDetails()
    {
        UninstallEntry entry = Entry("Contoso Studio") with
        {
            Publisher = " Contoso Ltd. ",
            DisplayVersion = "4.2.1",
            InstallLocation = "\"C:\\Program Files\\Contoso Studio\\\"",
            InstallDate = "20250302",
            EstimatedSizeKilobytes = 2048,
            DisplayIcon = "\"C:\\Program Files\\Contoso Studio\\studio.exe\",0"
        };

        InstalledApp? app = UninstallEntryReader.ToApp(entry);

        Assert.NotNull(app);
        Assert.Equal("Desktop:Machine64:Contoso Studio", app.Id);
        Assert.Equal(("Contoso Studio", "Contoso Ltd.", "4.2.1", AppKind.Desktop), (app.Name, app.Publisher, app.Version, app.Kind));
        Assert.Equal(@"C:\Program Files\Contoso Studio\", app.InstallLocation);
        Assert.Equal(new DateOnly(2025, 3, 2), app.InstalledOn);
        Assert.Equal(2048L * 1024L, app.SizeBytes);
        Assert.Equal(@"C:\Program Files\Contoso Studio\studio.exe", app.IconPath);
        Assert.Equal("\"C:\\Contoso\\uninstall.exe\"", app.UninstallCommand);
    }

    [Fact]
    public void SystemComponentsUpdatesAndEntriesWithoutANameOrUninstallerAreLeftOut()
    {
        UninstallEntry[] entries =
        [
            Entry("Contoso Runtime") with { SystemComponent = true },
            Entry("Contoso Hotfix") with { ReleaseType = "Hotfix" },
            Entry("Contoso Plug-in") with { ParentKeyName = "Contoso Studio" },
            Entry("Contoso Driver") with { NoRemove = true },
            Entry("Contoso Tool") with { UninstallString = " " },
            Entry(" ")
        ];

        Assert.Empty(UninstallEntryReader.ToApps(entries));
    }

    [Fact]
    public void TheSameAppInBothRegistryViewsIsListedOnce()
    {
        UninstallEntry[] entries =
        [
            Entry("Contoso Studio") with { DisplayVersion = "4.2" },
            Entry("Contoso Studio") with { DisplayVersion = "4.2", Scope = UninstallScope.Machine32 },
            Entry("Contoso Viewer")
        ];

        Assert.Equal(["Contoso Studio", "Contoso Viewer"], UninstallEntryReader.ToApps(entries).Select(app => app.Name));
    }

    [Fact]
    public void UnreadableDatesAndSizesAreLeftUnknown()
    {
        InstalledApp? app = UninstallEntryReader.ToApp(Entry("Contoso Studio") with { InstallDate = "2.3.2025", EstimatedSizeKilobytes = 0 });

        Assert.NotNull(app);
        Assert.Null(app.InstalledOn);
        Assert.Null(app.SizeBytes);
    }

    [Theory]
    [InlineData("C:\\Contoso\\app.ico", "C:\\Contoso\\app.ico")]
    [InlineData("\"C:\\Contoso\\app.exe\",-101", "C:\\Contoso\\app.exe")]
    [InlineData("C:\\Contoso, Ltd\\app.exe", "C:\\Contoso, Ltd\\app.exe")]
    [InlineData(" ", null)]
    public void TheIconIsTheFileWithoutItsIndex(string displayIcon, string? expected)
    {
        Assert.Equal(expected, UninstallEntryReader.IconPathOf(displayIcon));
    }

    [Theory]
    [InlineData("\"C:\\Contoso\\unins000.exe\" /SILENT", "/SILENT")]
    [InlineData("MsiExec.exe /X{12345678-1234-1234-1234-123456789012}", "/X{12345678-1234-1234-1234-123456789012}")]
    [InlineData("C:\\Program Files\\Contoso\\uninstall.exe", "")]
    [InlineData("\"C:\\Contoso\\uninstall.exe\"", "")]
    public void TheArgumentsFollowTheProgram(string command, string expected)
    {
        Assert.Equal(expected, StartupCommandLine.GetArguments(command));
    }
    #endregion

    #region Static Methods
    private static UninstallEntry Entry(string name)
    {
        return new UninstallEntry { KeyName = name, Scope = UninstallScope.Machine64, DisplayName = name, UninstallString = "\"C:\\Contoso\\uninstall.exe\"" };
    }
    #endregion
}
