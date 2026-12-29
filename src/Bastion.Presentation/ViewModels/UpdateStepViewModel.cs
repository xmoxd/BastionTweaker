namespace Bastion.Presentation.ViewModels;

/// <summary>
/// One line of the download's steps: done, the one under way, or still to come.
/// </summary>
public sealed class UpdateStepViewModel
{
    #region Constants
    public const string DoneGlyph = "\uE73E";
    public const string CurrentGlyph = "\uE896";
    public const string PendingGlyph = "\uECCA";
    #endregion

    #region Properties
    public string Text { get; }

    public bool IsCurrent { get; }

    public bool IsNotCurrent
    {
        get
        {
            return !IsCurrent;
        }
    }

    public string Glyph { get; }
    #endregion

    public UpdateStepViewModel(string text, bool isDone, bool isCurrent)
    {
        Text = text;
        IsCurrent = isCurrent;
        Glyph = isCurrent ? CurrentGlyph : isDone ? DoneGlyph : PendingGlyph;
    }
}
