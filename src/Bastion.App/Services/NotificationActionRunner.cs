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
    private readonly IShellLauncher shell;
    #endregion

    public NotificationActionRunner(IServiceProvider services, IShellLauncher shell)
    {
        this.services = services;
        this.shell = shell;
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
                shell.OpenWebPage(SettingsViewModel.ReleasePageUrl);
                break;
            case NotificationCommand.CheckForUpdates:
            case NotificationCommand.InstallUpdate:
                Bring(AppPage.Settings);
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
    #endregion
}
