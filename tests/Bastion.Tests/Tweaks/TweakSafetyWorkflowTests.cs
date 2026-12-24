using Bastion.Catalog;
using Bastion.Core.Enums;
using Bastion.Core.Models;
using Bastion.Core.Services;
using Bastion.Tests.Fixtures;

namespace Bastion.Tests.Tweaks;

/// <summary>
/// The never-offer list: no tweak that turns off Windows Security, Windows Update, memory
/// integrity, User Account Control or the firewall is listed or applied, whatever the
/// catalog says. Also: the catalog is embedded in the assembly (rule 3), and every tweak has
/// its strings.
/// </summary>
public sealed class TweakSafetyWorkflowTests : IDisposable
{
    #region Fields
    private readonly TweakMachine machine = new TweakMachine();
    #endregion

    #region Public Methods
    [Theory]
    [InlineData(RegistryRoot.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows Defender", "DisableAntiSpyware")]
    [InlineData(RegistryRoot.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows Defender\Real-Time Protection", "DisableRealtimeMonitoring")]
    [InlineData(RegistryRoot.LocalMachine, @"SOFTWARE\Microsoft\Windows Defender\Features", "TamperProtection")]
    [InlineData(RegistryRoot.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\WindowsUpdate\AU", "NoAutoUpdate")]
    [InlineData(RegistryRoot.LocalMachine, @"SYSTEM\CurrentControlSet\Control\DeviceGuard\Scenarios\HypervisorEnforcedCodeIntegrity", "Enabled")]
    [InlineData(RegistryRoot.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System", "EnableLUA")]
    [InlineData(RegistryRoot.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\System\", "ConsentPromptBehaviorAdmin")]
    [InlineData(RegistryRoot.LocalMachine, @"SOFTWARE\Policies\Microsoft\WindowsFirewall\StandardProfile", "EnableFirewall")]
    [InlineData(RegistryRoot.LocalMachine, @"SYSTEM\ControlSet001\Services\SharedAccess\Parameters\FirewallPolicy\StandardProfile", "EnableFirewall")]
    [InlineData(RegistryRoot.LocalMachine, @"SYSTEM\CurrentControlSet\Services\WinDefend", "Start")]
    [InlineData(RegistryRoot.LocalMachine, @"system\currentcontrolset\services\wuauserv", "Start")]
    [InlineData(RegistryRoot.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\System", "EnableSmartScreen")]
    [InlineData(RegistryRoot.CurrentUser, @"Software\Policies\Microsoft\Windows Defender", "DisableAntiSpyware")]
    public async Task ARegistryTweakThatTurnsOffProtectionIsNeverOfferedAsync(RegistryRoot root, string key, string valueName)
    {
        TweakDefinition tweak = TweakMachine.Tweak("privacy.never", TweakMachine.RegistryOperation(root, key, valueName, "1"));
        machine.Catalog.ExtraTweaks.Add(tweak);

        Assert.NotNull(TweakSafetyPolicy.FindReason(tweak));
        Assert.DoesNotContain(await machine.Manager.ReadAllAsync(TestContext.Current.CancellationToken), status => status.Definition.Id == tweak.Id);
        Assert.Equal(TweakChangeResult.NotOffered, await machine.Manager.TurnOnAsync(tweak.Id, TestContext.Current.CancellationToken));
        Assert.Equal(0, machine.Registry.WriteCount);
    }

    [Theory]
    [InlineData(TweakOperationKind.ScheduledTask, @"\Microsoft\Windows\Windows Defender\Windows Defender Scheduled Scan")]
    [InlineData(TweakOperationKind.ScheduledTask, @"\Microsoft\Windows\WindowsUpdate\Scheduled Start")]
    [InlineData(TweakOperationKind.ScheduledTask, @"\Microsoft\Windows\UpdateOrchestrator\Schedule Scan")]
    [InlineData(TweakOperationKind.OptionalFeature, "Windows-Defender-Default-Definitions")]
    [InlineData(TweakOperationKind.PowerSetting, "standbyTimeout")]
    public void ATaskOrFeatureThatBelongsToProtectionIsNeverOffered(TweakOperationKind kind, string target)
    {
        TweakDefinition tweak = TweakMachine.Tweak("privacy.never", new TweakOperation { Kind = kind, Target = target, Applied = "disabled", Default = "enabled" });

        Assert.NotNull(TweakSafetyPolicy.FindReason(tweak));
    }

    [Fact]
    public void NeighbouringKeysThatOnlyShareAPrefixAreStillOffered()
    {
        TweakDefinition dataCollection = TweakMachine.Tweak("privacy.allowed", TweakMachine.RegistryOperation(RegistryRoot.LocalMachine, @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\DataCollection", "AllowTelemetry", "1"));
        TweakDefinition activity = TweakMachine.Tweak("privacy.allowed-too", TweakMachine.RegistryOperation(RegistryRoot.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\System", "PublishUserActivities", "0"));

        Assert.Null(TweakSafetyPolicy.FindReason(dataCollection));
        Assert.Null(TweakSafetyPolicy.FindReason(activity));
    }

    [Fact]
    public async Task EveryCatalogTweakIsOfferedAndHasItsStringsAsync()
    {
        TweakCatalog catalog = await new EmbeddedCatalogSource().LoadAsync(TestContext.Current.CancellationToken);
        ResourceFileStrings strings = new ResourceFileStrings();

        Assert.Equal(11, catalog.Tweaks.Count);
        Assert.All(catalog.Tweaks, tweak => Assert.Null(TweakSafetyPolicy.FindReason(tweak)));
        Assert.All(catalog.Tweaks, tweak => Assert.True(strings.Texts.ContainsKey(tweak.NameKey), tweak.NameKey));
        Assert.All(catalog.Tweaks, tweak => Assert.True(strings.Texts.ContainsKey(tweak.ExplanationKey), tweak.ExplanationKey));
        Assert.Equal(TweakRisk.YourChoice, Assert.Single(catalog.Tweaks, tweak => tweak.Risk == TweakRisk.YourChoice).Risk);
    }

    [Fact]
    public void TheCatalogIsEmbeddedAndNeverReadFromLooseFiles()
    {
        Assert.Contains("Definitions/tweaks.json", CatalogResources.GetDefinitionResourceNames());
        Assert.False(Directory.Exists(Path.Join(AppContext.BaseDirectory, "Definitions")));
        Assert.Empty(Directory.EnumerateFiles(AppContext.BaseDirectory, "tweaks.json", SearchOption.AllDirectories));
    }
    #endregion

    #region Interface Implementations
    void IDisposable.Dispose()
    {
        machine.Dispose();
    }
    #endregion
}
