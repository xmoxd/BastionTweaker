using Bastion.Core.Models;
using Bastion.Core.Services;
using Bastion.Tests.Gaming;

namespace Bastion.Tests.Memory;

/// <summary>
/// Which apps Close to free more lists, and which processes Free up memory may trim: the
/// person's own programs only, grouped by program, largest first, and never Windows' own
/// programs, Bastion, security software or anti-cheat.
/// </summary>
public sealed class MemoryRulesTests
{
    #region Fields
    private readonly FakeMemorySystem machine = new FakeMemorySystem();
    #endregion

    #region Public Methods
    [Fact]
    public void AnAppsProcessesAreCountedTogetherAndTheLargestComesFirst()
    {
        machine.Add(10, @"C:\Program Files\Contoso\Browser\contoso.exe", 900, true, "Contoso Browser");
        machine.Add(11, @"C:\Program Files\Contoso\Browser\contoso.exe", 700);
        machine.Add(12, @"C:\Program Files\Contoso\Browser\CONTOSO.EXE", 400);
        machine.Add(20, @"C:\Program Files\Fabrikam\Studio\fabrikam.exe", 1200, true, "Fabrikam Studio");
        machine.Add(30, @"C:\Users\alex\AppData\Local\Northwind\northwind.exe", 300);

        IReadOnlyList<MemoryApp> apps = MemoryRules.Suggest(machine.Processes, Protection());

        Assert.Equal(["Contoso Browser", "Fabrikam Studio", "northwind"], apps.Select(app => app.Name));
        Assert.Equal(2000 * FakeMemorySystem.Megabyte, apps[0].Bytes);
        Assert.Equal(3, apps[0].Processes.Count);
        Assert.True(apps[0].HasWindow);
        Assert.False(apps[2].HasWindow);
    }

    [Fact]
    public void WindowsBastionSecurityOtherSignInsAndSmallAppsAreNeverListed()
    {
        machine.Add(10, @"C:\Windows\explorer.exe", 400, true);
        machine.Add(11, @"C:\Windows\SystemApps\MicrosoftWindows.Client.CBS\SearchHost.exe", 300);
        machine.Add(12, @"C:\Program Files\Bastion Tweaker\Bastion.Background.exe", 300);
        machine.Add(13, @"C:\Program Files\Contoso Security\MsMpEng.exe", 300);
        machine.Add(14, @"C:\Program Files\Litware AV\scanner.exe", 300);
        machine.Add(15, @"C:\Games\Tailspin\EasyAntiCheat.exe", 300);
        machine.Add(16, @"C:\Program Files\Adatum\adatum.exe", 900, session: 2);
        machine.Add(17, @"C:\Program Files\Adatum\notes.exe", 120, true);
        machine.Add(machine.CurrentProcessId, @"C:\Somewhere\host.exe", 900, true);
        machine.Processes.Add(new ProcessMemory { ProcessId = 18, Name = "protected.exe", SessionId = 1, PrivateBytes = 900 * FakeMemorySystem.Megabyte });

        MemoryProtection protection = Protection();
        IReadOnlyList<MemoryApp> apps = MemoryRules.Suggest(machine.Processes, new MemoryProtection { OwnProcessId = protection.OwnProcessId, SessionId = protection.SessionId, WindowsFolder = protection.WindowsFolder, Catalog = protection.Catalog, AntivirusFolders = [@"C:\Program Files\Litware AV"] });

        Assert.Empty(apps);
    }

    [Fact]
    public void AtMostEightAppsAreListed()
    {
        for (int index = 0; index < 12; index++)
            machine.Add(100 + index, $@"C:\Program Files\Woodgrove\app{index}.exe", 200 + index);

        Assert.Equal(MemoryRules.SuggestionCount, MemoryRules.Suggest(machine.Processes, Protection()).Count);
    }

    [Theory]
    [InlineData(@"C:\Program Files\Contoso\contoso.exe", 40, true)]
    [InlineData(@"C:\Windows\System32\svchost.exe", 41, true)]
    [InlineData(@"C:\Windows\System32\dwm.exe", 42, false)]
    [InlineData(@"C:\Windows\System32\audiodg.exe", 43, false)]
    [InlineData(@"C:\Games\Tailspin\EasyAntiCheat.exe", 44, false)]
    [InlineData(@"C:\Program Files\Contoso Security\MsMpEng.exe", 45, false)]
    [InlineData(@"C:\Program Files\Bastion Tweaker\BastionTweaker.exe", 46, false)]
    public void FreeingMemoryLeavesTheDesktopSoundSecurityAndBastionAlone(string path, int processId, bool canTrim)
    {
        ProcessMemory process = machine.Add(processId, path, 100);

        Assert.Equal(canTrim, MemoryRules.CanTrim(process, Protection()));
    }

    [Fact]
    public void TheAppInFrontIsNotTrimmed()
    {
        ProcessMemory process = machine.Add(60, @"C:\Program Files\Fabrikam\Studio\fabrikam.exe", 900, true);
        machine.Foreground = 60;

        Assert.False(MemoryRules.CanTrim(process, Protection()));
    }
    #endregion

    #region Private Methods
    private MemoryProtection Protection()
    {
        return new MemoryProtection { OwnProcessId = machine.CurrentProcessId, SessionId = machine.CurrentSessionId, ForegroundProcessId = machine.Foreground, WindowsFolder = machine.WindowsFolder, Catalog = new FixedGamingCatalog().Load() };
    }
    #endregion
}
