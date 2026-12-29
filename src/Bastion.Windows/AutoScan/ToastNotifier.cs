using System.Security;
using Bastion.Core.Models;
using Bastion.Core.Services;
using Bastion.Windows.Install;
using Windows.Data.Xml.Dom;
using Windows.UI.Notifications;

namespace Bastion.Windows.AutoScan;

/// <summary>
/// Shows the automatic scan notification, as the Figma Notification frame shows
/// it: the title, one line on what is safe and what needs review, and Open, which starts
/// the installed Bastion through the bastion-tweaker: link.
/// </summary>
public static class ToastNotifier
{
    #region Static Methods
    public static string BuildXml(AutoScanSummary summary)
    {
        string title = SecurityElement.Escape(AutoScanNotificationText.Title(summary));
        string body = SecurityElement.Escape(AutoScanNotificationText.Body(summary));
        string open = InstallIdentity.Protocol + ":open";

        return $"""
            <toast launch="{open}" activationType="protocol">
              <visual>
                <binding template="ToastGeneric">
                  <text>{title}</text>
                  <text>{body}</text>
                </binding>
              </visual>
              <actions>
                <action content="Open" activationType="protocol" arguments="{open}" />
              </actions>
            </toast>
            """;
    }

    public static void Show(AutoScanSummary summary)
    {
        XmlDocument document = new XmlDocument();
        document.LoadXml(BuildXml(summary));
        ToastNotificationManager.CreateToastNotifier(InstallIdentity.AppUserModelId).Show(new ToastNotification(document));
    }

    public static string BuildXml(string title, string body)
    {
        string open = InstallIdentity.Protocol + ":open";

        return $"""
            <toast launch="{open}" activationType="protocol">
              <visual>
                <binding template="ToastGeneric">
                  <text>{SecurityElement.Escape(title)}</text>
                  <text>{SecurityElement.Escape(body)}</text>
                </binding>
              </visual>
            </toast>
            """;
    }

    /// <summary>
    /// A notification with one button that opens <paramref name="link"/>, a
    /// bastion-tweaker: link to a page, as clicking the notification itself opens Bastion.
    /// </summary>
    public static string BuildXml(string title, string body, string buttonText, string link)
    {
        string open = InstallIdentity.Protocol + ":open";

        return $"""
            <toast launch="{open}" activationType="protocol">
              <visual>
                <binding template="ToastGeneric">
                  <text>{SecurityElement.Escape(title)}</text>
                  <text>{SecurityElement.Escape(body)}</text>
                </binding>
              </visual>
              <actions>
                <action content="{SecurityElement.Escape(buttonText)}" activationType="protocol" arguments="{SecurityElement.Escape(link)}" />
              </actions>
            </toast>
            """;
    }

    public static void Show(string title, string body, string buttonText, string link)
    {
        XmlDocument document = new XmlDocument();
        document.LoadXml(BuildXml(title, body, buttonText, link));
        ToastNotificationManager.CreateToastNotifier(InstallIdentity.AppUserModelId).Show(new ToastNotification(document));
    }

    public static void Show(string title, string body)
    {
        XmlDocument document = new XmlDocument();
        document.LoadXml(BuildXml(title, body));
        ToastNotificationManager.CreateToastNotifier(InstallIdentity.AppUserModelId).Show(new ToastNotification(document));
    }
    #endregion
}
