namespace Bastion.Presentation.Models;

/// <summary>
/// The answer to a confirmation with a tick box: whether the confirm button was pressed
/// and whether the box was ticked.
/// </summary>
public sealed record ConfirmChoice(bool Confirmed, bool IsOptionChecked);
