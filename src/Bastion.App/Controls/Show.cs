using Bastion.Presentation.Enums;
using Microsoft.UI.Xaml;
using Windows.UI.Text;

namespace Bastion.App.Controls;

/// <summary>
/// Small helpers for x:Bind: showing one thing or its opposite, and the few choices a
/// page makes from more than one value.
/// </summary>
public static class Show
{
    #region Constants
    private const string FilledStarGlyph = "\uE735";
    private const string EmptyStarGlyph = "\uE734";
    private const string CertificateGlyph = "\uEB95";
    private const string FileGlyph = "\uE8A5";
    private const double VaultListWidth = 340;
    private const double SplitGap = 16;
    private const double IndentStep = 20;
    private const double UsedOpacity = 0.55;
    #endregion

    #region Static Methods
    /// <summary>
    /// How far a row in the vault list is indented for its level in the folder tree.
    /// Figma: Vault - Folders in the list.
    /// </summary>
    public static Thickness Indent(int level)
    {
        return new Thickness(IndentStep * level, 0, 0, 0);
    }

    /// <summary>
    /// A used backup code is struck through. Figma: Backup code row.
    /// </summary>
    public static TextDecorations Struck(bool value)
    {
        return value ? TextDecorations.Strikethrough : TextDecorations.None;
    }

    public static double Dimmed(bool value)
    {
        return value ? UsedOpacity : 1;
    }

    public static Visibility Unless(bool value)
    {
        return value ? Visibility.Collapsed : Visibility.Visible;
    }

    public static bool Not(bool value)
    {
        return !value;
    }

    public static Visibility WhenText(string? text)
    {
        return string.IsNullOrEmpty(text) ? Visibility.Collapsed : Visibility.Visible;
    }

    public static bool HasText(string? text)
    {
        return !string.IsNullOrEmpty(text);
    }

    /// <summary>
    /// The locked card stays behind the recovery key dialog.
    /// </summary>
    public static Visibility Locked(VaultScreen screen)
    {
        return screen is VaultScreen.Locked or VaultScreen.RecoveryUnlock ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>
    /// The right side of the vault says "select an item" while nothing is open; Quick add
    /// is a dialog over it.
    /// </summary>
    public static Visibility NothingSelected(VaultPanel panel)
    {
        return panel is VaultPanel.Nothing or VaultPanel.QuickAdd ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>
    /// The vault list keeps its width beside the open item, and in a narrow window takes
    /// the whole width or none of it.
    /// </summary>
    public static GridLength ListColumn(bool isNarrow, bool isShown)
    {
        if (!isNarrow)
            return new GridLength(VaultListWidth);

        return isShown ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
    }

    public static GridLength PaneColumn(bool isShown)
    {
        return isShown ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
    }

    public static double SplitSpacing(bool isNarrow)
    {
        return isNarrow ? 0 : SplitGap;
    }

    public static string StarGlyph(bool isFavourite)
    {
        return isFavourite ? FilledStarGlyph : EmptyStarGlyph;
    }

    public static Visibility FileSource(bool isCertificate, bool isFile)
    {
        return isCertificate || isFile ? Visibility.Visible : Visibility.Collapsed;
    }

    public static string SourceGlyph(bool isCertificate)
    {
        return isCertificate ? CertificateGlyph : FileGlyph;
    }

    /// <summary>
    /// Passwords and tokens have a second field beside the title, so their tags go below
    /// with the notes; the other types put tags beside the title.
    /// </summary>
    public static Visibility TagsBesideTitle(bool isPassword, bool isAccessToken)
    {
        return isPassword || isAccessToken ? Visibility.Collapsed : Visibility.Visible;
    }

    public static Visibility TagsBelow(bool isPassword, bool isAccessToken)
    {
        return isPassword || isAccessToken ? Visibility.Visible : Visibility.Collapsed;
    }
    #endregion
}
