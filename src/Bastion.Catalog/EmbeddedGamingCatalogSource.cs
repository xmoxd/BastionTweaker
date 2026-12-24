using System.Text.Json;
using Bastion.Catalog.Serialization;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;

namespace Bastion.Catalog;

/// <summary>
/// Loads the gaming catalog embedded in this assembly, once.
/// </summary>
public sealed class EmbeddedGamingCatalogSource : IGamingCatalogSource
{
    #region Constants
    public const string ResourceName = "Gaming/gaming.json";
    public const string SchemaResourceName = "Schema/gaming.schema.json";
    private const int SupportedSchemaVersion = 1;
    #endregion

    #region Fields
    private readonly Lazy<GamingCatalog> catalog = new Lazy<GamingCatalog>(Read);
    #endregion

    #region Public Methods
    public GamingCatalog Load()
    {
        return catalog.Value;
    }
    #endregion

    #region Static Methods
    private static GamingCatalog Read()
    {
        using Stream stream = CatalogResources.OpenResource(ResourceName);
        GamingDocument? document = JsonSerializer.Deserialize(stream, CatalogJsonContext.Default.GamingDocument);
        if (document == null || document.SchemaVersion != SupportedSchemaVersion)
            throw new InvalidDataException($"The gaming catalog must use schema version {SupportedSchemaVersion}.");

        return new GamingCatalog
        {
            NeverTouch = document.NeverTouch,
            AntiCheat = document.AntiCheat,
            Antivirus = document.Antivirus,
            Launchers = document.Launchers,
            StoppableServices = document.StoppableServices,
            Suggestions = document.Suggestions
        };
    }
    #endregion
}
