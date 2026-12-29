using Bastion.Presentation.Interfaces;
using Bastion.Presentation.Models;
using Bastion.Presentation.ViewModels;

namespace Bastion.Tests.Doubles;

/// <summary>
/// Answers confirmations as a test says and records what was asked.
/// </summary>
public sealed class ScriptedDialogService : IDialogService
{
    #region Properties
    public bool Answer { get; set; }

    public List<(string Title, string Message, string ConfirmText, string CancelText)> Asked { get; } = [];

    /// <summary>
    /// The titles of the confirmations whose default button was Cancel.
    /// </summary>
    public List<string> AskedAgainstAdvice { get; } = [];

    /// <summary>
    /// The lines of each list confirmation, in the order asked.
    /// </summary>
    public List<IReadOnlyList<ConfirmLine>> Lists { get; } = [];

    /// <summary>
    /// The messages shown with only a close button, as (title, message).
    /// </summary>
    public List<(string Title, string Message)> Messages { get; } = [];

    /// <summary>
    /// What a test does with each move dialog while it is open. Without it the dialog is
    /// closed at once.
    /// </summary>
    public Func<MoveDialogViewModel, Task>? OnMove { get; set; }

    public List<MoveDialogViewModel> Moves { get; } = [];

    /// <summary>
    /// What a test does with the program lists dialog before it answers with <see cref="Answer"/>.
    /// </summary>
    public Func<ProgramListsViewModel, Task>? OnProgramLists { get; set; }

    public List<ProgramListsViewModel> ProgramLists { get; } = [];

    /// <summary>
    /// Whether the tick box of a confirmation with an option is ticked when it is answered.
    /// </summary>
    public bool TickOption { get; set; }

    /// <summary>
    /// The confirmations with an option, as (title, message, detail, option).
    /// </summary>
    public List<(string Title, string Message, string Detail, string Option)> AskedWithOption { get; } = [];
    #endregion

    #region Public Methods
    public Task<bool> ConfirmAsync(string title, string message, string confirmText, string cancelText)
    {
        Asked.Add((title, message, confirmText, cancelText));
        return Task.FromResult(Answer);
    }

    public Task<bool> ConfirmAgainstAdviceAsync(string title, string message, string confirmText, string cancelText)
    {
        AskedAgainstAdvice.Add(title);
        return ConfirmAsync(title, message, confirmText, cancelText);
    }

    /// <summary>
    /// Recorded in <see cref="Asked"/> too, with the footer as its message.
    /// </summary>
    public Task<bool> ConfirmListAsync(string title, string intro, IReadOnlyList<ConfirmLine> lines, string footer, string confirmText, string cancelText)
    {
        Lists.Add(lines);
        return ConfirmAsync(title, footer, confirmText, cancelText);
    }

    /// <summary>
    /// Recorded in <see cref="Asked"/> too.
    /// </summary>
    public async Task<ConfirmChoice> ConfirmWithOptionAsync(string title, string message, string detail, string optionText, string optionNote, string confirmText, string cancelText)
    {
        AskedWithOption.Add((title, message, detail, optionText));
        bool confirmed = await ConfirmAsync(title, message, confirmText, cancelText);
        return new ConfirmChoice(confirmed, TickOption);
    }

    public Task ShowMessageAsync(string title, string message, string closeText)
    {
        Messages.Add((title, message));
        return Task.CompletedTask;
    }

    public async Task ShowMoveAsync(MoveDialogViewModel move)
    {
        Moves.Add(move);

        if (OnMove != null)
            await OnMove(move);
    }

    public async Task<bool> ShowProgramListsAsync(ProgramListsViewModel lists)
    {
        ProgramLists.Add(lists);

        if (OnProgramLists != null)
            await OnProgramLists(lists);

        return Answer;
    }
    #endregion
}
