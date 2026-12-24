using System.Globalization;
using Bastion.EndToEnd.Machine;
using Bastion.EndToEnd.Running;
using Bastion.EndToEnd.Ui;
using Microsoft.Win32;

namespace Bastion.EndToEnd.Areas;

/// <summary>
/// Apps, with a small test app installed the way an installer would: a folder in Program
/// Files and an Installed apps entry whose uninstaller is the fixture "uninstall". It is
/// listed with its publisher, version and install date, then uninstalled from the page;
/// afterwards its entry and its folder are gone and its uninstaller left its marker.
/// </summary>
public static class AppSteps
{
    #region Constants
    public const string Area = "Apps";
    private const string KeyName = "BastionE2ETestApp";
    private const string DisplayName = "Bastion E2E Test App";
    private const string Publisher = "Bastion Tests";
    private const string Version = "1.2.3";
    private const string UninstallRoot = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";
    private static readonly DateTime InstalledOn = new DateTime(2026, 3, 14);
    #endregion

    #region Static Methods
    public static IReadOnlyList<E2EStep> Create()
    {
        return
        [
            new E2EStep("apps-listed", Area, "A test app is listed with the right details", InstallAndCheck),
            new E2EStep("apps-uninstall", Area, "Uninstalling it from the page removes it from the machine", Uninstall),
        ];
    }

    private static string Folder()
    {
        return Path.Join(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), DisplayName);
    }

    private static string Marker(StepContext context)
    {
        return context.Paths.WorkPath(@"apps\uninstalled.log");
    }

    private static Task InstallAndCheck(StepContext context)
    {
        string key = $"{UninstallRoot}\\{KeyName}";
        RegistryProbe.DeleteKey(RegistryHive.LocalMachine, key);
        Seed.Remove(Folder());
        Seed.Remove(Marker(context));
        Directory.CreateDirectory(Path.GetDirectoryName(Marker(context))!);

        context.Note("install the test app");
        Seed.File(Path.Join(Folder(), "TestApp.bin"), 3);
        RegistryProbe.Write(RegistryHive.LocalMachine, key, "DisplayName", DisplayName, RegistryValueKind.String);
        RegistryProbe.Write(RegistryHive.LocalMachine, key, "Publisher", Publisher, RegistryValueKind.String);
        RegistryProbe.Write(RegistryHive.LocalMachine, key, "DisplayVersion", Version, RegistryValueKind.String);
        RegistryProbe.Write(RegistryHive.LocalMachine, key, "InstallLocation", Folder(), RegistryValueKind.String);
        RegistryProbe.Write(RegistryHive.LocalMachine, key, "InstallDate", InstalledOn.ToString("yyyyMMdd", CultureInfo.InvariantCulture), RegistryValueKind.String);
        RegistryProbe.Write(RegistryHive.LocalMachine, key, "EstimatedSize", 3072, RegistryValueKind.DWord);
        RegistryProbe.Write(RegistryHive.LocalMachine, key, "UninstallString", Fixtures.CommandLine(context.Paths, "uninstall", "--key", KeyName, "--dir", Folder(), "--marker", Marker(context)), RegistryValueKind.String);

        BastionApp app = Open(context);
        IReadOnlyList<string> row = RowTexts(app);
        context.Check(row.Contains(DisplayName), $"The row does not show the name. It shows: {string.Join(" | ", row)}");
        context.Check(row.Any(text => text.Contains(Publisher, StringComparison.Ordinal)), $"The row does not show the publisher. It shows: {string.Join(" | ", row)}");
        context.Check(row.Any(text => text.Contains(InstalledOn.Year.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal) && text.Contains(InstalledOn.Day.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal)), $"The row does not show the install date. It shows: {string.Join(" | ", row)}");
        context.Pass($"listed: {string.Join(" | ", row)}");
        return Task.CompletedTask;
    }

    private static BastionApp Open(StepContext context)
    {
        BastionApp app = context.StartApp();
        app.Navigate("NavApps");
        app.Type(app.Find("AppsSearch", TimeSpan.FromSeconds(60)), DisplayName);
        app.Settle();
        app.Find("AppUninstall", DisplayName, TimeSpan.FromSeconds(60));
        return app;
    }

    private static IReadOnlyList<string> RowTexts(BastionApp app)
    {
        FlaUI.Core.AutomationElements.AutomationElement button = app.Find("AppUninstall", DisplayName);
        FlaUI.Core.AutomationElements.AutomationElement? row = button.Parent;

        // The texts sit beside the button, a level or two up.
        for (int level = 0; level < 3 && row != null && !app.Texts(row).Contains(DisplayName); level++)
            row = row.Parent;

        return row == null ? [] : app.Texts(row);
    }

    private static Task Uninstall(StepContext context)
    {
        BastionApp app = context.HasApp && context.App.TryFind("AppUninstall", DisplayName) != null ? context.App : Open(context);
        context.Note("uninstall");
        app.Click(app.Find("AppUninstall", DisplayName));
        AppDialog dialog = app.WaitForDialog();
        context.Check(dialog.Shows(context.Text("Apps_UninstallTitle", DisplayName)), "The uninstall confirmation has the wrong title.");
        dialog.Confirm();

        context.Eventually(() => File.Exists(Marker(context)), TimeSpan.FromSeconds(60), "the app's own uninstaller to run");
        context.Eventually(() => !RegistryProbe.KeyExists(RegistryHive.LocalMachine, $"{UninstallRoot}\\{KeyName}"), TimeSpan.FromSeconds(30), "the Installed apps entry to be gone");
        context.Check(!Directory.Exists(Folder()), $"{Folder()} is still there.");
        app.WaitUntil(() => app.TryFind("AppUninstall", DisplayName) == null, TimeSpan.FromSeconds(30), "the row to leave the list");
        context.Pass("the app is gone from the machine and from the page");
        context.CloseApp();
        return Task.CompletedTask;
    }
    #endregion
}
