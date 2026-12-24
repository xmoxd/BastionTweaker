using System.Globalization;
using Bastion.Core.Enums;
using Bastion.Core.Models;
using Bastion.Core.Services;
using Bastion.Presentation.Messages;
using Bastion.Presentation.ViewModels;
using Bastion.Tests.Doubles;
using Bastion.Tests.Fixtures;
using CommunityToolkit.Mvvm.Messaging;

namespace Bastion.Tests.Presentation;

/// <summary>
/// The Tweaks page: "Recommended for this PC" lists the Safe tweaks that are off and
/// changes nothing until confirmed, a toggle that fails goes back, and the banner counts
/// the tweaks Windows has put back until "Apply again".
/// </summary>
public sealed class TweaksViewModelTests : IDisposable
{
    #region Constants
    private const string ExtensionsName = "Show file name extensions";
    #endregion

    #region Fields
    private readonly CultureInfo originalCulture = CultureInfo.CurrentCulture;
    private readonly TweakMachine machine = new TweakMachine();
    private readonly ScriptedDialogService dialogs = new ScriptedDialogService();
    private readonly WeakReferenceMessenger messenger = new WeakReferenceMessenger();
    private readonly List<int> resetCounts = [];
    private readonly TweaksViewModel tweaks;
    #endregion

    public TweaksViewModelTests()
    {
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
        SystemTweakMeasurements measurements = new SystemTweakMeasurements(new FixedSystemFileSettings(machine.PageFiles, new HibernationSettings { HibernationEnabled = true, FastStartupEnabled = true }));
        tweaks = new TweaksViewModel(machine.Manager, measurements, dialogs, new ResourceFileStrings(), messenger);
        messenger.Register<TweakResetCountMessage>(this, (recipient, message) => resetCounts.Add(message.Count));
    }

    #region Public Methods
    [Fact]
    public async Task RecommendedListsTheSafeTweaksThatAreOffAndChangesNothingUntilConfirmedAsync()
    {
        await tweaks.LoadAsync();
        List<TweakRowViewModel> safeAndOff = Rows().Where(row => row.IsSafe && !row.IsOn).ToList();
        dialogs.Answer = false;

        await tweaks.ApplyRecommendedCommand.ExecuteAsync(null);

        (string title, string message, _, _) = Assert.Single(dialogs.Asked);
        Assert.Equal($"Apply {safeAndOff.Count} recommended tweaks?", title);
        Assert.All(safeAndOff, row => Assert.Contains("\u2022  " + row.Name, message, StringComparison.Ordinal));
        Assert.All(Rows().Where(row => !row.IsSafe), row => Assert.DoesNotContain(row.Name, message, StringComparison.Ordinal));
        Assert.Equal(0, machine.Registry.WriteCount);

        dialogs.Answer = true;
        await tweaks.ApplyRecommendedCommand.ExecuteAsync(null);

        Assert.Equal(string.Empty, tweaks.MessageText);
        Assert.All(safeAndOff, row => Assert.True(row.IsOn));
        Assert.Equal(TweakMachine.Dword(0), machine.Registry.ReadValue(RegistryRoot.CurrentUser, TweakMachine.ExplorerAdvanced, "HideFileExt"));
        Assert.All(Rows().Where(row => !row.IsSafe), row => Assert.False(row.IsOn));
    }

    [Fact]
    public async Task AToggleThatFailsGoesBackAndSaysWhichTweakAsync()
    {
        await tweaks.LoadAsync();
        machine.Registry.RefusedRoots.Add(RegistryRoot.CurrentUser);
        TweakRowViewModel extensions = Row(ExtensionsName);

        extensions.IsOn = true;
        await WaitUntilAsync(() => extensions.CanToggle);

        Assert.False(extensions.IsOn);
        Assert.Equal(ExtensionsName + " could not be changed, so nothing was changed.", tweaks.MessageText);
        Assert.Equal(TweakMachine.Dword(1), machine.Registry.ReadValue(RegistryRoot.CurrentUser, TweakMachine.ExplorerAdvanced, "HideFileExt"));
    }

    [Fact]
    public async Task ATweakWindowsPutBackShowsTheBannerUntilAppliedAgainAsync()
    {
        await machine.Manager.TurnOnAsync("file-explorer.file-name-extensions", TestContext.Current.CancellationToken);
        machine.Registry.SetValue(RegistryRoot.CurrentUser, TweakMachine.ExplorerAdvanced, "HideFileExt", TweakMachine.Dword(1));

        await tweaks.LoadAsync();

        Assert.Equal((1, "1 tweak was reset by Windows"), (tweaks.ResetCount, tweaks.ResetTitle));
        Assert.True(tweaks.HasReset);

        await tweaks.ApplyAgainCommand.ExecuteAsync(null);

        Assert.Equal(TweakMachine.Dword(0), machine.Registry.ReadValue(RegistryRoot.CurrentUser, TweakMachine.ExplorerAdvanced, "HideFileExt"));
        Assert.False(tweaks.HasReset);
        Assert.Equal([1, 0], resetCounts);
    }
    #endregion

    #region Private Methods
    private IEnumerable<TweakRowViewModel> Rows()
    {
        return tweaks.Groups.SelectMany(group => group.Rows);
    }

    private TweakRowViewModel Row(string name)
    {
        return Rows().Single(row => string.Equals(row.Name, name, StringComparison.Ordinal));
    }
    #endregion

    #region Interface Implementations
    void IDisposable.Dispose()
    {
        CultureInfo.CurrentCulture = originalCulture;
        ((IDisposable)machine).Dispose();
    }
    #endregion

    #region Static Methods
    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        DateTime deadline = DateTime.UtcNow.AddSeconds(10);

        while (!condition() && DateTime.UtcNow < deadline)
            await Task.Delay(20, TestContext.Current.CancellationToken);
    }
    #endregion
}
