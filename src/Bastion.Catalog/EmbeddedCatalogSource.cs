using System.Text.Json;
using Bastion.Catalog.Serialization;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;

namespace Bastion.Catalog;

/// <summary>
/// Loads the catalog from the JSON documents embedded in this assembly.
/// Every document is read in ordinal name order and merged into one catalog.
/// Loading fails with an <see cref="InvalidDataException"/> when a document is
/// malformed, targets another schema version, or repeats an identifier.
/// </summary>
public sealed class EmbeddedCatalogSource : ICatalogSource
{
    #region Constants
    private const int SupportedSchemaVersion = 3;
    #endregion

    #region Public Methods
    public async Task<TweakCatalog> LoadAsync(CancellationToken cancellationToken)
    {
        List<TweakDefinition> tweaks = [];
        List<ItemDefinition> items = [];
        List<CatalogRecommendation> recommendations = [];

        foreach (string resourceName in CatalogResources.GetDefinitionResourceNames())
        {
            CatalogDocument document = await ReadDocumentAsync(resourceName, cancellationToken);
            tweaks.AddRange(document.Tweaks);
            items.AddRange(document.Items);
            recommendations.AddRange(document.Recommendations);
        }

        EnsureUniqueIdentifiers(tweaks.Select(tweak => tweak.Id).Concat(items.Select(item => item.Id)).Concat(recommendations.Select(recommendation => recommendation.Id)));

        return new TweakCatalog
        {
            SchemaVersion = SupportedSchemaVersion,
            Tweaks = tweaks,
            Items = items,
            Recommendations = recommendations
        };
    }
    #endregion

    #region Private Methods
    private static async Task<CatalogDocument> ReadDocumentAsync(string resourceName, CancellationToken cancellationToken)
    {
        await using Stream stream = CatalogResources.OpenResource(resourceName);
        CatalogDocument? document;

        try
        {
            document = await JsonSerializer.DeserializeAsync(stream, CatalogJsonContext.Default.CatalogDocument, cancellationToken);
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException($"The catalog document '{resourceName}' is malformed: {exception.Message}", exception);
        }

        if (document == null)
            throw new InvalidDataException($"The catalog document '{resourceName}' is empty.");

        if (document.SchemaVersion != SupportedSchemaVersion)
            throw new InvalidDataException($"The catalog document '{resourceName}' uses schema version {document.SchemaVersion}; this build reads version {SupportedSchemaVersion}.");

        return document;
    }

    private static void EnsureUniqueIdentifiers(IEnumerable<string> identifiers)
    {
        List<string> duplicates = identifiers
            .GroupBy(identifier => identifier, StringComparer.Ordinal)
            .Where(group => group.Count() > 1)
            .Select(group => group.Key)
            .ToList();

        if (duplicates.Count > 0)
            throw new InvalidDataException($"The catalog repeats these identifiers: {string.Join(", ", duplicates)}.");
    }
    #endregion
}
