using Windows.Win32;

namespace Bastion.Windows.Secrets;

/// <summary>
/// The clipboard's change counter: it goes up every time anything is copied.
/// </summary>
public static class ClipboardSequence
{
    #region Static Methods
    public static uint Current()
    {
        return PInvoke.GetClipboardSequenceNumber();
    }
    #endregion
}
