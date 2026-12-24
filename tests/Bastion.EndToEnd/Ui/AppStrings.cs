using System.Globalization;
using System.Xml.Linq;

namespace Bastion.EndToEnd.Ui;

/// <summary>
/// The app's English texts, read from the same Resources.resw the app is built with, so a
/// step looks for exactly what a person would see and a reworded text does not break it.
/// </summary>
public sealed class AppStrings
{
    #region Fields
    private readonly Dictionary<string, string> texts;
    #endregion

    public AppStrings(string reswPath)
    {
        XDocument document = XDocument.Load(reswPath);
        texts = document.Root!.Elements("data").Where(data => data.Attribute("name") != null).ToDictionary(data => (string)data.Attribute("name")!, data => (string?)data.Element("value") ?? string.Empty, StringComparer.Ordinal);
    }

    #region Public Methods
    /// <summary>
    /// The text for a key, such as "NavUnlock.Content" or "Unlock_Recycled", with any {0}
    /// placeholders filled in.
    /// </summary>
    public string Get(string key, params object[] values)
    {
        if (!texts.TryGetValue(key, out string? text))
            throw new KeyNotFoundException($"Resources.resw has no text named {key}.");

        return values.Length == 0 ? text : string.Format(CultureInfo.CurrentCulture, text, values);
    }

    /// <summary>
    /// The part of a text before its first placeholder, for finding a message whose
    /// filled-in values are not known in advance.
    /// </summary>
    public string Start(string key)
    {
        string text = Get(key);
        int placeholder = text.IndexOf('{', StringComparison.Ordinal);
        return placeholder < 0 ? text : text[..placeholder];
    }
    #endregion
}
