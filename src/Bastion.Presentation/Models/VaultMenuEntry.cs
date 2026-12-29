using Bastion.Presentation.Enums;

namespace Bastion.Presentation.Models;

/// <summary>
/// One line of a right-click menu in the vault list: a command, a submenu or a separator.
/// The page turns these into a MenuFlyout. <see cref="KeyText"/> is the shortcut shown at
/// the right, or "Current" for the folder something is already in.
/// Figma: Folder right-click menu, Item right-click menu, List right-click menu.
/// </summary>
public sealed class VaultMenuEntry
{
    #region Properties
    public string Text { get; }

    public string Glyph { get; }

    public string KeyText { get; }

    public bool IsEnabled { get; }

    public bool IsSeparator { get; }

    public bool IsChecked { get; }

    public VaultMenuShortcut Shortcut { get; }

    public IReadOnlyList<VaultMenuEntry> Children { get; }

    public Func<Task>? Run { get; }

    public bool IsSubmenu
    {
        get
        {
            return Children.Count > 0;
        }
    }
    #endregion

    private VaultMenuEntry(string text, string glyph, string keyText, bool isEnabled, bool isSeparator, bool isChecked, VaultMenuShortcut shortcut, IReadOnlyList<VaultMenuEntry> children, Func<Task>? run)
    {
        Text = text;
        Glyph = glyph;
        KeyText = keyText;
        IsEnabled = isEnabled;
        IsSeparator = isSeparator;
        IsChecked = isChecked;
        Shortcut = shortcut;
        Children = children;
        Run = run;
    }

    #region Override Methods
    public override string ToString()
    {
        return IsSeparator ? "-" : Text;
    }
    #endregion

    #region Static Methods
    public static VaultMenuEntry Command(string text, string glyph, Func<Task> run, string keyText = "", bool isEnabled = true, bool isChecked = false, VaultMenuShortcut shortcut = VaultMenuShortcut.None)
    {
        return new VaultMenuEntry(text, glyph, keyText, isEnabled, false, isChecked, shortcut, [], run);
    }

    public static VaultMenuEntry Command(string text, string glyph, Action run, string keyText = "", bool isEnabled = true, bool isChecked = false, VaultMenuShortcut shortcut = VaultMenuShortcut.None)
    {
        return Command(text, glyph, () =>
        {
            run();
            return Task.CompletedTask;
        }, keyText, isEnabled, isChecked, shortcut);
    }

    public static VaultMenuEntry Submenu(string text, string glyph, IReadOnlyList<VaultMenuEntry> children)
    {
        return new VaultMenuEntry(text, glyph, string.Empty, children.Count > 0, false, false, VaultMenuShortcut.None, children, null);
    }

    public static VaultMenuEntry Separator()
    {
        return new VaultMenuEntry(string.Empty, string.Empty, string.Empty, false, true, false, VaultMenuShortcut.None, [], null);
    }
    #endregion
}
