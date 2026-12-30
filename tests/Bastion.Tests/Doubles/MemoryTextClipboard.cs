using Bastion.Presentation.Interfaces;

namespace Bastion.Tests.Doubles;

public sealed class MemoryTextClipboard : ITextClipboard
{
    #region Properties
    public string? Text { get; set; }
    #endregion

    #region Public Methods
    public void SetText(string text)
    {
        Text = text;
    }

    public Task<string?> GetTextAsync()
    {
        return Task.FromResult(Text);
    }
    #endregion
}
