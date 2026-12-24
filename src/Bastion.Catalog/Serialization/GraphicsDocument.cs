using Bastion.Core.Models;

namespace Bastion.Catalog.Serialization;

/// <summary>
/// The graphics recommendations file as stored.
/// </summary>
internal sealed class GraphicsDocument
{
    #region Properties
    public int SchemaVersion { get; init; }

    public List<GraphicsRule> Rules { get; init; } = [];
    #endregion
}
