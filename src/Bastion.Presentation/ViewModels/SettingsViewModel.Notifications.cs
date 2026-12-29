using Bastion.Core.Models;
using CommunityToolkit.Mvvm.ComponentModel;

namespace Bastion.Presentation.ViewModels;

/// <summary>
/// Notifications: Bastion's own cards, quiet during games and full-screen apps, and the
/// way to Notification history, which the page opens under the bell.
/// </summary>
public sealed partial class SettingsViewModel
{
    #region Bindable Properties
    [ObservableProperty]
    public partial bool NotificationCards { get; set; }

    [ObservableProperty]
    public partial bool QuietDuringFullScreen { get; set; }
    #endregion

    #region Private Methods
    private void ShowNotifications(AppSettings settings)
    {
        NotificationCards = settings.NotificationCards;
        QuietDuringFullScreen = settings.QuietDuringFullScreen;
    }
    #endregion

    #region Partial Methods
    partial void OnNotificationCardsChanged(bool value)
    {
        if (isLoading)
            return;

        AppSettings settings = settingsStore.Load() with { NotificationCards = value };
        TrySave(() => settingsStore.Save(settings));
    }

    partial void OnQuietDuringFullScreenChanged(bool value)
    {
        if (isLoading)
            return;

        AppSettings settings = settingsStore.Load() with { QuietDuringFullScreen = value };
        TrySave(() => settingsStore.Save(settings));
    }
    #endregion
}
