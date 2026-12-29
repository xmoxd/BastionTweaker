using Bastion.Presentation.Models;
using Bastion.Presentation.ViewModels;

namespace Bastion.Presentation.Interfaces;

/// <summary>
/// Shows dialogs over the app window.
/// </summary>
public interface IDialogService
{
    /// <summary>
    /// Asks the user to confirm. Returns true only when the confirm button is pressed.
    /// </summary>
    public Task<bool> ConfirmAsync(string title, string message, string confirmText, string cancelText);

    /// <summary>
    /// Asks the user to confirm a change Bastion advises against. Cancel is the default
    /// button, so Enter and Escape both leave things as they are.
    /// </summary>
    public Task<bool> ConfirmAgainstAdviceAsync(string title, string message, string confirmText, string cancelText);

    /// <summary>
    /// Asks the user to confirm a list of exactly what will happen, one line each.
    /// </summary>
    public Task<bool> ConfirmListAsync(string title, string intro, IReadOnlyList<ConfirmLine> lines, string footer, string confirmText, string cancelText);

    /// <summary>
    /// Asks the user to confirm, with the message, a secondary detail, and a tick box that
    /// starts unticked with a note under it. Cancel is the default button.
    /// </summary>
    public Task<ConfirmChoice> ConfirmWithOptionAsync(string title, string message, string detail, string optionText, string optionNote, string confirmText, string cancelText);

    /// <summary>
    /// Tells the user something, with one button that closes the dialog.
    /// </summary>
    public Task ShowMessageAsync(string title, string message, string closeText);

    /// <summary>
    /// Shows the "Move to another drive" dialog until the person closes it. Its buttons ask
    /// the view model what to do, so a move in progress keeps the dialog open.
    /// </summary>
    public Task ShowMoveAsync(MoveDialogViewModel move);

    /// <summary>
    /// Shows the "Choose programs to hold back" dialog. Returns true when the person pressed
    /// Done, so the lists are kept.
    /// </summary>
    public Task<bool> ShowProgramListsAsync(ProgramListsViewModel lists);
}
