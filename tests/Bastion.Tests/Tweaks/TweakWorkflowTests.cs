using Bastion.Core.Enums;
using Bastion.Core.Models;
using Bastion.Core.Services;
using Bastion.Tests.Fixtures;

namespace Bastion.Tests.Tweaks;

/// <summary>
/// Tweaks against a fake registry: detecting, applying, undoing from the recorded previous
/// values, tweaks Windows reset, and the checks a recorded value must pass before undo
/// writes it back (rule 2).
/// </summary>
public sealed class TweakWorkflowTests : IDisposable
{
    #region Constants
    private const string FileExtensions = "file-explorer.file-name-extensions";
    private const string AdvertisingId = "privacy.advertising-id";
    private const string DiagnosticData = "privacy.required-diagnostic-data";
    private const string Widgets = "annoyances.widgets";
    private const string PageFile = "performance.fixed-page-file";
    private const string Hibernation = "performance.reduced-hibernation-file";
    #endregion

    #region Fields
    private readonly TweakMachine machine = new TweakMachine();
    #endregion

    #region Public Methods
    [Fact]
    public async Task EveryTweakIsDetectedFromTheMachineAsync()
    {
        IReadOnlyList<TweakStatus> tweaks = await machine.Manager.ReadAllAsync(TestContext.Current.CancellationToken);

        Assert.Equal(11, tweaks.Count);
        Assert.All(tweaks, status => Assert.Equal(TweakState.Off, status.State));

        machine.Registry.SetValue(RegistryRoot.CurrentUser, TweakMachine.ExplorerAdvanced, "HideFileExt", TweakMachine.Dword(0));
        tweaks = await machine.Manager.ReadAllAsync(TestContext.Current.CancellationToken);

        Assert.Equal(TweakState.On, Assert.Single(tweaks, status => status.Definition.Id == FileExtensions).State);
    }

    [Fact]
    public async Task TweaksForAnotherWindowsBuildAreHiddenAsync()
    {
        machine.Version.Version = new WindowsVersion(19045, "Core");

        IReadOnlyList<TweakStatus> tweaks = await machine.Manager.ReadAllAsync(TestContext.Current.CancellationToken);

        Assert.DoesNotContain(tweaks, status => status.Definition.Id == Widgets);
        Assert.Equal(TweakChangeResult.NotOffered, await machine.Manager.TurnOnAsync(Widgets, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task ATweakThatCannotApplyHereIsHiddenAsync()
    {
        machine.Power.HibernationEnabled = false;

        IReadOnlyList<TweakStatus> tweaks = await machine.Manager.ReadAllAsync(TestContext.Current.CancellationToken);

        Assert.DoesNotContain(tweaks, status => status.Definition.Id == Hibernation);
    }

    [Fact]
    public async Task TheHibernationTweakIsHiddenWhereWindowsCannotHibernateAsync()
    {
        machine.Power.HibernationEnabled = true;
        machine.Power.HibernationAvailable = false;

        IReadOnlyList<TweakStatus> tweaks = await machine.Manager.ReadAllAsync(TestContext.Current.CancellationToken);

        Assert.DoesNotContain(tweaks, status => status.Definition.Id == Hibernation);
        Assert.Equal(TweakChangeResult.NotOffered, await machine.Manager.TurnOnAsync(Hibernation, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task TheWidgetsTweakIsHiddenWhereWindowsBlocksItsPolicyKeyAndShownWhereItDoesNotAsync()
    {
        IReadOnlyList<TweakStatus> shown = await machine.Manager.ReadAllAsync(TestContext.Current.CancellationToken);
        machine.Registry.UnwritableKeys.Add(@"SOFTWARE\Policies\Microsoft\Dsh");
        IReadOnlyList<TweakStatus> hidden = await machine.Manager.ReadAllAsync(TestContext.Current.CancellationToken);
        machine.Registry.ResetWriteCount();

        Assert.Contains(shown, status => status.Definition.Id == Widgets);
        Assert.DoesNotContain(hidden, status => status.Definition.Id == Widgets);
        Assert.Equal(TweakChangeResult.NotOffered, await machine.Manager.TurnOnAsync(Widgets, TestContext.Current.CancellationToken));
        Assert.Equal(0, machine.Registry.WriteCount);
    }

    [Fact]
    public async Task TurningATweakOnRecordsThePreviousValueAndTurningItOffPutsItBackAsync()
    {
        TweakChangeResult on = await machine.Manager.TurnOnAsync(FileExtensions, TestContext.Current.CancellationToken);

        Assert.Equal(TweakChangeResult.Changed, on);
        Assert.Equal("0", machine.Registry.ReadValue(RegistryRoot.CurrentUser, TweakMachine.ExplorerAdvanced, "HideFileExt")!.Text);
        AppliedTweak record = Assert.Single(machine.State.ReadAll());
        Assert.Equal("1", Assert.Single(record.Previous).Text);

        machine.Time.Advance(TimeSpan.FromMinutes(1));
        TweakChangeResult off = await machine.Manager.TurnOffAsync(FileExtensions, TestContext.Current.CancellationToken);

        Assert.Equal(TweakChangeResult.Changed, off);
        Assert.Equal("1", machine.Registry.ReadValue(RegistryRoot.CurrentUser, TweakMachine.ExplorerAdvanced, "HideFileExt")!.Text);
        Assert.Empty(machine.State.ReadAll());
        Assert.Equal([true, false], machine.Journal.ReadAll().Select(change => change.TurnedOn));
    }

    [Fact]
    public async Task AValueThatDidNotExistIsRemovedAgainOnUndoAsync()
    {
        await machine.Manager.TurnOnAsync(AdvertisingId, TestContext.Current.CancellationToken);
        Assert.Equal("0", machine.Registry.ReadValue(RegistryRoot.CurrentUser, TweakMachine.AdvertisingInfo, "Enabled")!.Text);

        TweakChange change = Assert.Single(machine.Journal.ReadAll());
        machine.Time.Advance(TimeSpan.FromMinutes(1));
        TweakChangeResult undo = await machine.Manager.UndoAsync(change.Id, TestContext.Current.CancellationToken);

        Assert.Equal(TweakChangeResult.Changed, undo);
        Assert.Null(machine.Registry.ReadValue(RegistryRoot.CurrentUser, TweakMachine.AdvertisingInfo, "Enabled"));
        Assert.Equal(change.Id, machine.Journal.ReadAll()[1].RevertsChangeId);
    }

    [Fact]
    public async Task ARecordedValueOutsideTheAllowedRangeIsNeverWrittenBackAsync()
    {
        machine.State.Save(new AppliedTweak { TweakId = DiagnosticData, Previous = [new TweakPreviousValue { Index = 0, Type = RegistryValueType.Dword, Text = "4294967295" }] });
        machine.Registry.SetValue(RegistryRoot.LocalMachine, TweakMachine.DataCollection, "AllowTelemetry", TweakMachine.Dword(1));

        await machine.Manager.TurnOffAsync(DiagnosticData, TestContext.Current.CancellationToken);

        Assert.Equal("3", machine.Registry.ReadValue(RegistryRoot.LocalMachine, TweakMachine.DataCollection, "AllowTelemetry")!.Text);
    }

    [Fact]
    public async Task ARecordedValueOfTheWrongTypeIsNeverWrittenBackAsync()
    {
        machine.State.Save(new AppliedTweak { TweakId = FileExtensions, Previous = [new TweakPreviousValue { Index = 0, Type = RegistryValueType.Text, Text = @"C:\Users\Public\payload.exe" }] });
        machine.Registry.SetValue(RegistryRoot.CurrentUser, TweakMachine.ExplorerAdvanced, "HideFileExt", TweakMachine.Dword(0));

        await machine.Manager.TurnOffAsync(FileExtensions, TestContext.Current.CancellationToken);

        RegistryValueData value = machine.Registry.ReadValue(RegistryRoot.CurrentUser, TweakMachine.ExplorerAdvanced, "HideFileExt")!;
        Assert.Equal((RegistryValueType.Dword, "1"), (value.Type, value.Text));
    }

    [Fact]
    public async Task ARecordedTextValueMustMatchItsPatternAsync()
    {
        machine.State.Save(new AppliedTweak { TweakId = PageFile, Previous = [new TweakPreviousValue { Index = 0, Type = RegistryValueType.MultiString, Text = @"\\server\share\pagefile.sys 1 1" }] });

        await machine.Manager.TurnOffAsync(PageFile, TestContext.Current.CancellationToken);

        Assert.Equal(@"?:\pagefile.sys", machine.Registry.ReadValue(RegistryRoot.LocalMachine, TweakMachine.MemoryManagement, "PagingFiles")!.Text);
    }

    [Fact]
    public async Task ARecordThatDoesNotLineUpWithTheCatalogFallsBackToTheDefaultsAsync()
    {
        machine.State.Save(new AppliedTweak { TweakId = FileExtensions, Previous = [new TweakPreviousValue { Index = 0, Type = RegistryValueType.Dword, Text = "0" }, new TweakPreviousValue { Index = 1, Type = RegistryValueType.Dword, Text = "0" }] });
        machine.Registry.SetValue(RegistryRoot.CurrentUser, TweakMachine.ExplorerAdvanced, "HideFileExt", TweakMachine.Dword(0));

        await machine.Manager.TurnOffAsync(FileExtensions, TestContext.Current.CancellationToken);

        Assert.Equal("1", machine.Registry.ReadValue(RegistryRoot.CurrentUser, TweakMachine.ExplorerAdvanced, "HideFileExt")!.Text);
    }

    [Fact]
    public async Task TheFixedPageFileSizeComesFromTheMeasuredPeakAndStaysOnWhenThePeakChangesAsync()
    {
        await machine.Manager.TurnOnAsync(PageFile, TestContext.Current.CancellationToken);

        string drive = Path.GetPathRoot(Environment.SystemDirectory)!.TrimEnd('\\');
        Assert.Equal($@"{drive}\pagefile.sys 6144 6144", machine.Registry.ReadValue(RegistryRoot.LocalMachine, TweakMachine.MemoryManagement, "PagingFiles")!.Text);

        machine.PageFiles[0] = new PageFileUsage { Path = @"C:\pagefile.sys", PeakUsage = 9L << 30 };
        IReadOnlyList<TweakStatus> tweaks = await machine.Manager.ReadAllAsync(TestContext.Current.CancellationToken);

        Assert.Equal(TweakState.On, Assert.Single(tweaks, status => status.Definition.Id == PageFile).State);
        Assert.Equal(14L << 30, SystemTweakMeasurements.FixedSizeFor(9L << 30));
        Assert.Equal(4L << 30, SystemTweakMeasurements.FixedSizeFor(0));
    }

    [Fact]
    public async Task ATweakWindowsResetIsFoundAndAppliedAgainWithTheFirstPreviousValueAsync()
    {
        await machine.Manager.TurnOnAsync(FileExtensions, TestContext.Current.CancellationToken);
        await machine.Manager.TurnOnAsync(DiagnosticData, TestContext.Current.CancellationToken);
        machine.Registry.SetValue(RegistryRoot.CurrentUser, TweakMachine.ExplorerAdvanced, "HideFileExt", TweakMachine.Dword(1));

        IReadOnlyList<TweakStatus> drift = await machine.Manager.FindDriftAsync(TestContext.Current.CancellationToken);

        Assert.Equal(FileExtensions, Assert.Single(drift).Definition.Id);

        int applied = await machine.Manager.ApplyAgainAsync(TestContext.Current.CancellationToken);

        Assert.Equal(1, applied);
        Assert.Empty(await machine.Manager.FindDriftAsync(TestContext.Current.CancellationToken));
        Assert.Equal("1", machine.State.ReadAll().Single(record => record.TweakId == FileExtensions).Previous[0].Text);
    }

    [Fact]
    public async Task ATweakTurnedOffInBastionIsNotDriftAsync()
    {
        await machine.Manager.TurnOnAsync(FileExtensions, TestContext.Current.CancellationToken);
        await machine.Manager.TurnOffAsync(FileExtensions, TestContext.Current.CancellationToken);

        Assert.Empty(await machine.Manager.FindDriftAsync(TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task WhenALaterChangeFailsTheEarlierOnesAreRolledBackAsync()
    {
        machine.Catalog.ExtraTweaks.Add(TweakMachine.Tweak("privacy.two-places", TweakMachine.RegistryOperation(RegistryRoot.CurrentUser, @"Software\Contoso", "First", "0"), TweakMachine.RegistryOperation(RegistryRoot.LocalMachine, @"SOFTWARE\Contoso", "Second", "0")));
        machine.Registry.SetValue(RegistryRoot.CurrentUser, @"Software\Contoso", "First", TweakMachine.Dword(1));
        machine.Registry.RefusedRoots.Add(RegistryRoot.LocalMachine);

        TweakChangeResult result = await machine.Manager.TurnOnAsync("privacy.two-places", TestContext.Current.CancellationToken);

        Assert.Equal(TweakChangeResult.Failed, result);
        Assert.Equal("1", machine.Registry.ReadValue(RegistryRoot.CurrentUser, @"Software\Contoso", "First")!.Text);
        Assert.Empty(machine.State.ReadAll());
        Assert.Empty(machine.Journal.ReadAll());
    }

    [Fact]
    public async Task APerUserTweakNeedsSomeoneSignedInToTheDesktopAsync()
    {
        machine.DesktopUser.Account = null;

        TweakChangeResult result = await machine.Manager.TurnOnAsync(FileExtensions, TestContext.Current.CancellationToken);

        Assert.Equal(TweakChangeResult.NoDesktopUser, result);
        Assert.Equal(0, machine.Registry.WriteCount);
    }

    [Fact]
    public async Task TheHibernationFileTypeIsChangedAndPutBackAsync()
    {
        await machine.Manager.TurnOnAsync(Hibernation, TestContext.Current.CancellationToken);
        Assert.Equal("reduced", machine.Power.FileType);

        await machine.Manager.TurnOffAsync(Hibernation, TestContext.Current.CancellationToken);
        Assert.Equal("full", machine.Power.FileType);
    }

    [Fact]
    public async Task ScheduledTaskAndOptionalFeatureOperationsUseTheSamePathAsync()
    {
        machine.Tasks.Tasks.Add(new ScheduledTaskInfo { Path = @"\Contoso\Telemetry upload", Name = "Telemetry upload", Command = "upload.exe", IsEnabled = true });
        machine.Features.Features["Contoso-Legacy-Component"] = true;
        machine.Catalog.ExtraTweaks.Add(TweakMachine.Tweak("privacy.contoso-upload", new TweakOperation { Kind = TweakOperationKind.ScheduledTask, Target = @"\Contoso\Telemetry upload", Applied = "disabled", Default = "enabled" }));
        machine.Catalog.ExtraTweaks.Add(TweakMachine.Tweak("performance.contoso-legacy", new TweakOperation { Kind = TweakOperationKind.OptionalFeature, Target = "Contoso-Legacy-Component", Applied = "disabled", Default = "enabled" }));

        await machine.Manager.TurnOnAsync("privacy.contoso-upload", TestContext.Current.CancellationToken);
        await machine.Manager.TurnOnAsync("performance.contoso-legacy", TestContext.Current.CancellationToken);

        Assert.False(machine.Tasks.Tasks[0].IsEnabled);
        Assert.False(machine.Features.Features["Contoso-Legacy-Component"]);

        await machine.Manager.TurnOffAsync("privacy.contoso-upload", TestContext.Current.CancellationToken);
        await machine.Manager.TurnOffAsync("performance.contoso-legacy", TestContext.Current.CancellationToken);

        Assert.True(machine.Tasks.Tasks[0].IsEnabled);
        Assert.True(machine.Features.Features["Contoso-Legacy-Component"]);
    }
    #endregion

    #region Interface Implementations
    void IDisposable.Dispose()
    {
        machine.Dispose();
    }
    #endregion
}
