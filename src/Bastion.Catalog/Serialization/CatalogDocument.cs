using Bastion.Core.Models;

namespace Bastion.Catalog.Serialization;

/// <summary>
/// The shape of one JSON definition file. It is kept apart from the domain model so
/// a file may leave out any list: settable properties keep their empty default
/// when the JSON does not mention them, which init-only properties do not.
/// </summary>
internal sealed class CatalogDocument
{
    #region Properties
    public int SchemaVersion { get; set; }

    public List<TweakDefinition> Tweaks { get; set; } = [];

    public List<ItemDefinition> Items { get; set; } = [];

    public List<CatalogRecommendation> Recommendations { get; set; } = [];
    #endregion
}
