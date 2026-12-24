namespace Bastion.Presentation.Messages;

/// <summary>
/// Sent when the number of tweaks Windows has reset is known again, so the Tweaks item
/// in the navigation can show it.
/// </summary>
public sealed class TweakResetCountMessage
{
    #region Properties
    public int Count { get; }
    #endregion

    public TweakResetCountMessage(int count)
    {
        Count = count;
    }
}
