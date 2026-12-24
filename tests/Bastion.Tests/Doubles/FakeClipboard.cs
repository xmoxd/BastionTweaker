using Bastion.Vault.Interfaces;

namespace Bastion.Tests.Doubles;

/// <summary>
/// A clipboard in memory that counts changes the way Windows numbers them, and can be
/// changed by another program.
/// </summary>
public sealed class FakeClipboard : IClipboardAccess
{
    #region Fields
    private uint sequence = 1;
    #endregion

    #region Properties
    public string? Text { get; private set; }

    public bool MarkedPrivate { get; private set; }
    #endregion

    #region Public Methods
    public void SetSecret(string text)
    {
        Text = text;
        MarkedPrivate = true;
        sequence++;
    }

    public void CopyFromAnotherProgram(string text)
    {
        Text = text;
        MarkedPrivate = false;
        sequence++;
    }

    public uint SequenceNumber()
    {
        return sequence;
    }

    public void Clear()
    {
        Text = null;
        sequence++;
    }
    #endregion
}
