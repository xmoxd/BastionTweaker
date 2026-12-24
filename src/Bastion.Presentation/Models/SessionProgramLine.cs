namespace Bastion.Presentation.Models;

/// <summary>
/// A held-back program on the Session active card, and what was changed for it.
/// </summary>
public sealed record SessionProgramLine(string Name, string ChangesText);
