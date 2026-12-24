using System.Text.Json;
using Bastion.Catalog.Serialization;
using Bastion.Core.Interfaces;
using Bastion.Core.Models;

namespace Bastion.Catalog;

/// <summary>
/// Loads the graphics recommendations embedded in this assembly, once.
/// </summary>
public sealed class EmbeddedGraphicsCatalogSource : IGraphicsCatalogSource
{
    #region Constants
    public const string ResourceName = "Gaming/graphics.json";
    public const string SchemaResourceName = "Schema/graphics.schema.json";
    private const int SupportedSchemaVersion = 1;
    #endregion

    #region Fields
    private readonly Lazy<GraphicsCatalog> catalog = new Lazy<GraphicsCatalog>(Read);
    #endregion

    #region Public Methods
    public GraphicsCatalog Load()
    {
        return catalog.Value;
    }
    #endregion

    #region Static Methods
    private static GraphicsCatalog Read()
    {
        using Stream stream = CatalogResources.OpenResource(ResourceName);
        GraphicsDocument? document = JsonSerializer.Deserialize(stream, CatalogJsonContext.Default.GraphicsDocument);
        if (document == null || document.SchemaVersion != SupportedSchemaVersion)
            throw new InvalidDataException($"The graphics catalog must use schema version {SupportedSchemaVersion}.");

        return new GraphicsCatalog { Rules = document.Rules };
    }
    #endregion
}
