namespace Bastion.Presentation.Models;

/// <summary>
/// One line of a move's result: what happened, and whether it is the problem that stopped it.
/// </summary>
public sealed record MoveResultLine(string Text, bool IsProblem)
{
    #region Properties
    public bool IsGood
    {
        get
        {
            return !IsProblem;
        }
    }
    #endregion
}
