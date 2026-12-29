using Bastion.Core.Enums;
using Bastion.Core.Models;

namespace Bastion.Presentation.Services;

/// <summary>
/// The Segoe Fluent icon of a notification, as the Figma card and history show them: a
/// warning for a critical one, otherwise by what it is about.
/// </summary>
public static class NotificationGlyphs
{
    #region Constants
    public const string Info = "\uE946";
    public const string Warning = "\uE7BA";
    public const string Search = "\uE721";
    public const string Lock = "\uE72E";
    public const string Power = "\uE7E8";
    #endregion

    #region Static Methods
    public static string For(NotificationRecord record)
    {
        if (record.Level == NotificationLevel.Critical || record.Topic == NotificationTopic.Problem)
            return Warning;

        return record.Topic switch
        {
            NotificationTopic.Scan => Search,
            NotificationTopic.Vault => Lock,
            NotificationTopic.App => Power,
            _ => Info
        };
    }

    public static bool IsWarning(NotificationRecord record)
    {
        return record.Level == NotificationLevel.Critical || record.Topic == NotificationTopic.Problem;
    }
    #endregion
}
