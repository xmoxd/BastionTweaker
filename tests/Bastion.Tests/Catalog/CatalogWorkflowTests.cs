using System.Text.Json;
using Bastion.Catalog;
using Bastion.Core.Enums;
using Bastion.Core.Models;
using Json.Schema;

namespace Bastion.Tests.Catalog;

/// <summary>
/// The catalog workflow: definitions are written as JSON, checked against the schema,
/// and loaded into one catalog the app can use.
/// </summary>
public sealed class CatalogWorkflowTests
{
    #region Constants
    private const string FileExtensionsTweakId = "file-explorer.file-name-extensions";
    #endregion

    #region Static Fields
    private static readonly JsonSchema catalogSchema = JsonSchema.FromText(CatalogResources.ReadSchemaText());
    #endregion

    #region Public Methods
    [Fact]
    public async Task LoadingTheCatalogMergesEveryDocumentWithUniqueIdentifiersAsync()
    {
        EmbeddedCatalogSource source = new EmbeddedCatalogSource();

        TweakCatalog catalog = await source.LoadAsync(TestContext.Current.CancellationToken);

        Assert.Equal(3, catalog.SchemaVersion);
        Assert.NotEmpty(catalog.Tweaks);
        Assert.NotEmpty(catalog.Items);
        Assert.Contains(catalog.Recommendations, recommendation => recommendation.AppliesTo == CatalogTarget.Service);
        Assert.Contains(catalog.Recommendations, recommendation => recommendation.AppliesTo == CatalogTarget.App);

        List<string> identifiers = catalog.Tweaks.Select(tweak => tweak.Id).Concat(catalog.Items.Select(item => item.Id)).Concat(catalog.Recommendations.Select(recommendation => recommendation.Id)).ToList();
        Assert.Equal(identifiers.Count, identifiers.Distinct(StringComparer.Ordinal).Count());

        TweakDefinition fileExtensions = Assert.Single(catalog.Tweaks, tweak => string.Equals(tweak.Id, FileExtensionsTweakId, StringComparison.Ordinal));
        Assert.Equal((TweakRisk.Safe, TweakGroup.FileExplorer), (fileExtensions.Risk, fileExtensions.Group));
        TweakOperation operation = Assert.Single(fileExtensions.Operations);
        Assert.Equal((TweakOperationKind.RegistryValue, RegistryRoot.CurrentUser, RegistryValueType.Dword, "HideFileExt", "0"), (operation.Kind, operation.Root, operation.ValueType, operation.ValueName, operation.Applied));
    }

    [Theory]
    [MemberData(nameof(GetDefinitionResourceNames))]
    public void EveryDefinitionDocumentMatchesTheSchema(string resourceName)
    {
        using JsonDocument document = JsonDocument.Parse(CatalogResources.ReadResourceText(resourceName));

        EvaluationResults results = catalogSchema.Evaluate(document.RootElement, new EvaluationOptions { OutputFormat = OutputFormat.List });

        Assert.True(results.IsValid, DescribeErrors(resourceName, results));
    }

    [Fact]
    public void TheSchemaRejectsATweakWithAnUnknownRiskAndMissingFields()
    {
        const string brokenDocument = """
            {
              "schemaVersion": 3,
              "tweaks": [ { "id": "gaming.broken", "nameKey": "Tweak_Broken_Name", "risk": "extreme" } ]
            }
            """;
        using JsonDocument document = JsonDocument.Parse(brokenDocument);

        EvaluationResults results = catalogSchema.Evaluate(document.RootElement);

        Assert.False(results.IsValid);
    }

    [Fact]
    public void TheSchemaRejectsARecommendationWithoutAWayToMatchOrAnUnknownValue()
    {
        const string brokenDocument = """
            {
              "schemaVersion": 3,
              "recommendations": [
                { "id": "services.broken", "name": "Broken", "appliesTo": "service", "recommendation": "keep", "reason": "No way to match it." },
                { "id": "services.unknown", "name": "Unknown", "appliesTo": "service", "serviceNames": [ "Unknown" ], "recommendation": "maybe", "reason": "Unknown value." }
              ]
            }
            """;
        using JsonDocument document = JsonDocument.Parse(brokenDocument);

        EvaluationResults results = catalogSchema.Evaluate(document.RootElement, new EvaluationOptions { OutputFormat = OutputFormat.List });

        Assert.False(results.IsValid);
        Assert.Contains(results.Details ?? [], detail => detail.InstanceLocation.ToString().StartsWith("/recommendations/0", StringComparison.Ordinal) && detail.Errors != null);
        Assert.Contains(results.Details ?? [], detail => detail.InstanceLocation.ToString().StartsWith("/recommendations/1", StringComparison.Ordinal) && detail.Errors != null);
    }
    #endregion

    #region Private Methods
    private static string DescribeErrors(string resourceName, EvaluationResults results)
    {
        IEnumerable<string> messages = (results.Details ?? [])
            .Where(detail => detail.Errors != null)
            .SelectMany(detail => detail.Errors!.Select(error => $"{detail.InstanceLocation}: {error.Value}"));

        return $"{resourceName} does not match the catalog schema:{Environment.NewLine}{string.Join(Environment.NewLine, messages)}";
    }
    #endregion

    #region Static Methods
    public static TheoryData<string> GetDefinitionResourceNames()
    {
        return new TheoryData<string>(CatalogResources.GetDefinitionResourceNames());
    }
    #endregion
}
