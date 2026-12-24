namespace Bastion.Presentation.Models;

/// <summary>
/// One line of a confirmation that lists exactly what will happen: what is done ("Delete",
/// "Skip"), to what, and how much space it frees.
/// </summary>
public sealed record ConfirmLine(string Action, string Text, string SizeText, bool IsSkipped);
