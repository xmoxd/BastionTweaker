namespace Bastion.Presentation.Interfaces;

/// <summary>
/// Looks up user-facing strings from the app's .resw resources, so view models
/// never hold English text directly.
/// </summary>
public interface ILocalizedStrings
{
    /// <summary>
    /// Returns the string stored under the key, or the key itself when it is
    /// missing so the gap is visible instead of blank.
    /// </summary>
    public string GetString(string key);
}
