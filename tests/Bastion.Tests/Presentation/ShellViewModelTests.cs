using System.ComponentModel;
using Bastion.Core.Enums;
using Bastion.Presentation.ViewModels;
using Bastion.Tests.Fixtures;
using CommunityToolkit.Mvvm.Messaging;

namespace Bastion.Tests.Presentation;

/// <summary>
/// The count on the Tweaks item. The window shows it through a binding, which WinUI lets
/// change only on the UI thread, so counting must never set it: the app counts off the UI
/// thread and sets the count back on it.
/// </summary>
public sealed class ShellViewModelTests
{
    #region Constants
    private const string FileExtensions = "file-explorer.file-name-extensions";
    #endregion

    #region Public Methods
    [Fact]
    public async Task CountingTweaksWindowsPutBackChangesNothingTheWindowShows()
    {
        using TweakMachine machine = WithExtensionsHiddenAgain();
        ShellViewModel shell = new ShellViewModel(machine.Manager, new ResourceFileStrings(), new WeakReferenceMessenger());
        List<string> changed = [];
        shell.PropertyChanged += (object? sender, PropertyChangedEventArgs e) => changed.Add(e.PropertyName ?? string.Empty);

        int count = await Task.Run(() => shell.CountDriftAsync(TestContext.Current.CancellationToken), TestContext.Current.CancellationToken);

        Assert.Equal(1, count);
        Assert.Empty(changed);
        Assert.Equal(0, shell.ResetTweakCount);
    }

    [Fact]
    public async Task CheckingSetsTheCountForTheBadge()
    {
        using TweakMachine machine = WithExtensionsHiddenAgain();
        ShellViewModel shell = new ShellViewModel(machine.Manager, new ResourceFileStrings(), new WeakReferenceMessenger());

        await shell.CheckDriftAsync(TestContext.Current.CancellationToken);

        Assert.Equal(1, shell.ResetTweakCount);
        Assert.True(shell.HasResetTweaks);
    }
    #endregion

    #region Static Methods
    /// <summary>
    /// "Show file name extensions" applied by 0.3, in its bare-list format, and turned back
    /// off by Windows since.
    /// </summary>
    private static TweakMachine WithExtensionsHiddenAgain()
    {
        TweakMachine machine = new TweakMachine();
        machine.Registry.SetValue(RegistryRoot.CurrentUser, TweakMachine.ExplorerAdvanced, "HideFileExt", TweakMachine.Dword(1));
        machine.Folder.WriteText(@"tweaks\applied.json", "[{\"tweakId\":\"" + FileExtensions + "\",\"appliedAt\":\"2026-12-19T07:11:12.1234567+00:00\",\"previous\":[{\"index\":0,\"missing\":false,\"type\":\"dword\",\"text\":\"1\"}]}]");
        return machine;
    }
    #endregion
}
