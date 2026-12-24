using Bastion.Catalog;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;

namespace Bastion.Tests.Doubles;

/// <summary>
/// The embedded catalog with extra tweaks a test adds, such as ones the safety policy must refuse.
/// </summary>
public sealed class FixedCatalogSource : ICatalogSource
{
    #region Properties
    public List<TweakDefinition> ExtraTweaks { get; } = [];
    #endregion

    #region Public Methods
    public async Task<TweakCatalog> LoadAsync(CancellationToken cancellationToken)
    {
        TweakCatalog catalog = await new EmbeddedCatalogSource().LoadAsync(cancellationToken);
        return new TweakCatalog { SchemaVersion = catalog.SchemaVersion, Tweaks = catalog.Tweaks.Concat(ExtraTweaks).ToList(), Items = catalog.Items, Recommendations = catalog.Recommendations };
    }
    #endregion
}
