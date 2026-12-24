using Bastion.Presentation.Interfaces;

namespace Bastion.Tests.Doubles;

public sealed class MemoryTextClipboard : ITextClipboard
{
    #region Properties
    public string? Text { get; private set; }
    #endregion

    #region Public Methods
    public void SetText(string text)
    {
        Text = text;
    }
    #endregion
}
