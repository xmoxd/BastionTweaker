using Bastion.Core.Enums;

namespace Bastion.Core.Models;

/// <summary>
/// What a clean takes from its plan: a mode and, in Custom mode, the paths ticked.
/// </summary>
public sealed class CleanSelection
{
    #region Static Fields
    public static readonly CleanSelection Quick = new CleanSelection { Mode = CleanSelectionMode.Quick };

    public static readonly CleanSelection Full = new CleanSelection { Mode = CleanSelectionMode.Full };
    #endregion

    #region Properties
    public required CleanSelectionMode Mode { get; init; }

    /// <summary>
    /// The paths ticked in Custom mode, as the plan lists them. Ignored in the other modes.
    /// </summary>
    public IReadOnlyCollection<string> TickedPaths { get; init; } = [];
    #endregion

    #region Static Methods
    public static CleanSelection Custom(IEnumerable<string> tickedPaths)
    {
        return new CleanSelection { Mode = CleanSelectionMode.Custom, TickedPaths = tickedPaths.ToList() };
    }
    #endregion
}
