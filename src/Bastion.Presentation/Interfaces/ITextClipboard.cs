namespace Bastion.Presentation.Interfaces;

/// <summary>
/// The ordinary clipboard, for text that is no secret, such as crash details a person
/// wants to paste into a report, or rows copied from a spreadsheet.
/// </summary>
public interface ITextClipboard
{
    public void SetText(string text);

    /// <summary>
    /// The text on the clipboard, or null when there is none or it cannot be read.
    /// </summary>
    public Task<string?> GetTextAsync();
}
