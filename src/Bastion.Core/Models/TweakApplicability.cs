namespace Bastion.Core.Models;

/// <summary>
/// The Windows builds and editions a tweak applies to. A missing bound or an empty
/// edition list means any. The setters let the catalog reader keep these defaults when a
/// document leaves them out.
/// </summary>
public sealed class TweakApplicability
{
    #region Properties
    public int? MinimumBuild { get; init; }

    public int? MaximumBuild { get; init; }

    /// <summary>
    /// Edition identifiers as Windows names them in EditionID, such as Core, Professional
    /// or Enterprise.
    /// </summary>
    public IReadOnlyList<string> Editions { get; set; } = [];
    #endregion
}
