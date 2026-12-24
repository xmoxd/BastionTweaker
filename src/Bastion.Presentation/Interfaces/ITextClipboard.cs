namespace Bastion.Presentation.Interfaces;

/// <summary>
/// The ordinary clipboard, for text that is no secret, such as crash details a person
/// wants to paste into a report.
/// </summary>
public interface ITextClipboard
{
    public void SetText(string text);
}
