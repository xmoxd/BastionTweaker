namespace Bastion.Windows.Hosting;

/// <summary>
/// One line of the notification area icon's menu, or a separator. Text after a tab is
/// shown at the right edge, as "2 new" beside Notifications.
/// </summary>
public sealed class TrayMenuItem
{
    #region Static Fields
    private static readonly TrayMenuItem separator = new TrayMenuItem(0, string.Empty, false, false, true);
    #endregion

    #region Properties
    public int Id { get; }

    public string Text { get; }

    public bool IsEnabled { get; }

    /// <summary>
    /// Shown in bold, as Windows shows what clicking the icon does.
    /// </summary>
    public bool IsDefault { get; }

    public bool IsSeparator { get; }

    public static TrayMenuItem Separator
    {
        get
        {
            return separator;
        }
    }
    #endregion

    public TrayMenuItem(int id, string text, bool isEnabled, bool isDefault) : this(id, text, isEnabled, isDefault, false)
    {
    }

    private TrayMenuItem(int id, string text, bool isEnabled, bool isDefault, bool isSeparator)
    {
        Id = id;
        Text = text;
        IsEnabled = isEnabled;
        IsDefault = isDefault;
        IsSeparator = isSeparator;
    }
}
