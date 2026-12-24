namespace Bastion.Core.Models;

/// <summary>
/// The catalog's advice for a background program that was busy during a game session.
/// </summary>
public sealed class ProgramSuggestion
{
    #region Properties
    /// <summary>
    /// The program's file name, such as "OneDrive.exe".
    /// </summary>
    public required string Program { get; init; }

    public required string Text { get; init; }
    #endregion
}
