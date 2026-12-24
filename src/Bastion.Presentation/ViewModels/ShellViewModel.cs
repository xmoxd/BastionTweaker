using Bastion.Core.Models;
using Bastion.Core.Services;
using Bastion.Presentation.Constants;
using Bastion.Presentation.Interfaces;
using Bastion.Presentation.Messages;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Messaging;

namespace Bastion.Presentation.ViewModels;

/// <summary>
/// The window's title and the count on the Tweaks item: how many applied tweaks Windows
/// has put back, checked when the app starts and again whenever the Tweaks page looks.
/// </summary>
public sealed partial class ShellViewModel : ObservableObject
{
    #region Fields
    private readonly TweakManager tweaks;
    #endregion

    #region Bindable Properties
    [ObservableProperty]
    public partial string Title { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasResetTweaks))]
    public partial int ResetTweakCount { get; set; }
    #endregion

    #region Properties
    public bool HasResetTweaks
    {
        get
        {
            return ResetTweakCount > 0;
        }
    }
    #endregion

    public ShellViewModel(TweakManager tweaks, ILocalizedStrings localizedStrings, IMessenger messenger)
    {
        this.tweaks = tweaks;
        Title = localizedStrings.GetString(StringKeys.AppTitle);
        messenger.Register<ShellViewModel, TweakResetCountMessage>(this, static (recipient, message) => recipient.ResetTweakCount = message.Count);
    }

    #region Public Methods
    /// <summary>
    /// Compares the applied tweaks with the machine and sets the count. Call it on the UI
    /// thread: the comparison runs off it, and the count, which the navigation badge shows,
    /// is set back on it.
    /// </summary>
    public async Task CheckDriftAsync(CancellationToken cancellationToken)
    {
        ResetTweakCount = await CountDriftAsync(cancellationToken);
    }

    /// <summary>
    /// How many applied tweaks Windows has put back, off the UI thread, without touching
    /// anything the window shows, so any thread may call it. A failure counts as none: the
    /// Tweaks page reports problems itself.
    /// </summary>
    public async Task<int> CountDriftAsync(CancellationToken cancellationToken)
    {
        try
        {
            IReadOnlyList<TweakStatus> drifted = await Task.Run(() => tweaks.FindDriftAsync(cancellationToken), cancellationToken).ConfigureAwait(false);
            return drifted.Count;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            return 0;
        }
    }
    #endregion
}
