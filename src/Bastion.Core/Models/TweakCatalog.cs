namespace Bastion.Core.Models;

/// <summary>
/// Every tweak and item definition known to Bastion, loaded from a catalog source.
/// </summary>
public sealed class TweakCatalog
{
    #region Properties
    /// <summary>
    /// Version of the catalog format the definitions were written against.
    /// </summary>
    public int SchemaVersion { get; init; }

    /// <summary>
    /// All tweak definitions, in catalog order.
    /// </summary>
    public IReadOnlyList<TweakDefinition> Tweaks { get; init; } = [];

    /// <summary>
    /// All item definitions, in catalog order.
    /// </summary>
    public IReadOnlyList<ItemDefinition> Items { get; init; } = [];

    /// <summary>
    /// What Bastion suggests for known services and apps, in catalog order.
    /// </summary>
    public IReadOnlyList<CatalogRecommendation> Recommendations { get; init; } = [];
    #endregion
}
