using Bastion.App.Views;
using Bastion.Core.Enums;
using Bastion.Core.Models;
using Bastion.Presentation.Enums;
using Bastion.Presentation.Interfaces;
using Bastion.Presentation.Services;
using Bastion.Presentation.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace Bastion.App.Services;

/// <summary>
/// Does what a notification's button says, bringing the window forward for a page. The
/// window is looked up when needed: it shows Notification history, which runs actions
/// through this, so it cannot be given when this is made.
/// </summary>
public sealed class NotificationActionRunner : INotificationActionRunner
{
    #region Fields
    private readonly IServiceProvider services;
    #endregion

    public NotificationActionRunner(IServiceProvider services)
    {
        this.services = services;
    }

    #region Public Methods
    public Task RunAsync(NotificationAction action)
    {
        switch (action.Command)
        {
            case NotificationCommand.OpenPage:
                Bring(LaunchRequest.ReadPage(LaunchRequest.Scheme + action.Argument) ?? AppPage.Home);
                break;
            case NotificationCommand.OpenReleasePage:
                Updates().OpenReleasePageCommand.Execute(null);
                break;
            case NotificationCommand.CheckForUpdates:
                Bring(AppPage.Settings);
                Updates().StartCheck();
                break;
            case NotificationCommand.InstallUpdate:
                // On the Settings page, where the download's progress and Cancel are.
                Bring(AppPage.Settings);
                Updates().StartInstall();
                break;
        }

        return Task.CompletedTask;
    }
    #endregion

    #region Private Methods
    private void Bring(AppPage page)
    {
        services.GetRequiredService<ShellWindow>().Bring(page, null);
    }

    private UpdatesViewModel Updates()
    {
        return services.GetRequiredService<UpdatesViewModel>();
    }
    #endregion
}
