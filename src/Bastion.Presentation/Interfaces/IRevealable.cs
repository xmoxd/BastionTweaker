namespace Bastion.Presentation.Interfaces;

/// <summary>
/// A masked value shown only while "Show" is held down.
/// </summary>
public interface IRevealable
{
    #region Public Methods
    public void BeginReveal();

    public void EndReveal();
    #endregion
}
