using Bastion.Core.Enums;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;
using Bastion.Core.Services;
using Bastion.Tests.Doubles;
using Bastion.Windows.Tweaks;

namespace Bastion.Tests.Fixtures;

/// <summary>
/// A PC for tweak tests: a fake registry, power settings, tasks and features, a desktop
/// user, and the real state store and journal in a temporary data folder.
/// </summary>
public sealed class TweakMachine : IDisposable
{
    #region Constants
    public const string ContentDelivery = @"Software\Microsoft\Windows\CurrentVersion\ContentDeliveryManager";
    public const string ExplorerAdvanced = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced";
    public const string AdvertisingInfo = @"Software\Microsoft\Windows\CurrentVersion\AdvertisingInfo";
    public const string DataCollection = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Policies\DataCollection";
    public const string MemoryManagement = @"SYSTEM\CurrentControlSet\Control\Session Manager\Memory Management";
    #endregion

    #region Properties
    public TemporaryFolder Folder { get; } = new TemporaryFolder();

    public FakeRegistry Registry { get; } = new FakeRegistry();

    public FakePowerSettings Power { get; } = new FakePowerSettings();

    public FakeScheduledTaskService Tasks { get; } = new FakeScheduledTaskService();

    public FakeOptionalFeatures Features { get; } = new FakeOptionalFeatures();

    public FixedDesktopUser DesktopUser { get; } = new FixedDesktopUser();

    public FixedWindowsVersion Version { get; } = new FixedWindowsVersion();

    public FixedCatalogSource Catalog { get; } = new FixedCatalogSource();

    public FixedTimeProvider Time { get; } = new FixedTimeProvider(new DateTimeOffset(2026, 12, 18, 9, 30, 0, TimeSpan.Zero));

    public List<PageFileUsage> PageFiles { get; } = [new PageFileUsage { Path = @"C:\pagefile.sys", AllocatedSize = 8L << 30, CurrentUsage = 1L << 30, PeakUsage = 3584L << 20 }];

    public TweakStateStore State { get; }

    public TweakJournal Journal { get; }

    public TweakManager Manager { get; }
    #endregion

    public TweakMachine()
    {
        FixedAppDataFolder appData = new FixedAppDataFolder(Folder.Root);
        State = new TweakStateStore(appData, TestResets.SetAside());
        Journal = new TweakJournal(appData, TestResets.SetAside());
        SystemTweakMeasurements measurements = new SystemTweakMeasurements(new FixedSystemFileSettings(PageFiles, new HibernationSettings { HibernationEnabled = true, FastStartupEnabled = true }));
        ITweakOperationHandler[] handlers = [new RegistryTweakHandler(Registry), new PowerSettingTweakHandler(Power), new ScheduledTaskTweakHandler(Tasks), new OptionalFeatureTweakHandler(Features)];
        Manager = new TweakManager(Catalog, handlers, State, Journal, Version, DesktopUser, measurements, Time);
        Registry.SetValue(RegistryRoot.CurrentUser, ExplorerAdvanced, "HideFileExt", Dword(1));
        Registry.SetValue(RegistryRoot.LocalMachine, DataCollection, "AllowTelemetry", Dword(3));
        Registry.SetValue(RegistryRoot.LocalMachine, MemoryManagement, "PagingFiles", new RegistryValueData(RegistryValueType.MultiString, @"?:\pagefile.sys"));
    }

    #region Public Methods
    public void Dispose()
    {
        ((IDisposable)Folder).Dispose();
    }
    #endregion

    #region Static Methods
    public static RegistryValueData Dword(uint value)
    {
        return new RegistryValueData(RegistryValueType.Dword, value.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    public static TweakDefinition Tweak(string id, params TweakOperation[] operations)
    {
        return new TweakDefinition { Id = id, NameKey = "Tweak_Test_Name", ExplanationKey = "Tweak_Test_Explanation", Group = TweakGroup.Privacy, Risk = TweakRisk.Safe, Operations = operations };
    }

    public static TweakOperation RegistryOperation(RegistryRoot root, string key, string valueName, string applied)
    {
        return new TweakOperation { Kind = TweakOperationKind.RegistryValue, Root = root, Target = key, ValueName = valueName, ValueType = RegistryValueType.Dword, Applied = applied, PreviousMinimum = 0, PreviousMaximum = 1 };
    }
    #endregion
}
