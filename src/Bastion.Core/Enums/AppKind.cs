namespace Bastion.Core.Enums;

public enum AppKind
{
    /// <summary>
    /// An app from the Installed apps entries in the registry, removed by its own
    /// uninstaller.
    /// </summary>
    Desktop,

    /// <summary>
    /// A Microsoft Store package, removed for the current account only.
    /// </summary>
    Store,

    /// <summary>
    /// An app that came with Windows, removed for every account and for new accounts.
    /// </summary>
    BuiltIn
}
