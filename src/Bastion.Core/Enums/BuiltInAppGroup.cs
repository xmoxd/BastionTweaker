namespace Bastion.Core.Enums;

/// <summary>
/// Where a built-in Windows app is listed on the Built-in Windows apps page.
/// </summary>
public enum BuiltInAppGroup
{
    /// <summary>
    /// Few people use it and nothing else needs it.
    /// </summary>
    SuggestedToRemove,

    /// <summary>
    /// Other apps or features may use it, so it is up to the person.
    /// </summary>
    YourChoice,

    /// <summary>
    /// The rest of the list: offered, never suggested.
    /// </summary>
    Other
}
