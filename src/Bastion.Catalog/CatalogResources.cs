using System.Reflection;

namespace Bastion.Catalog;

/// <summary>
/// Gives access to the JSON files embedded in this assembly: the catalog schema and
/// every definition document. The loader uses it, and so do the tests that check
/// each document against the schema.
/// </summary>
public static class CatalogResources
{
    #region Constants
    private const string DefinitionsPrefix = "Definitions/";
    private const string JsonExtension = ".json";
    private const string SchemaResourceName = "Schema/catalog.schema.json";
    #endregion

    #region Static Fields
    private static readonly Assembly catalogAssembly = typeof(CatalogResources).Assembly;
    #endregion

    #region Static Methods
    /// <summary>
    /// Returns the resource names of all definition documents, in ordinal order so
    /// the merged catalog is the same on every machine.
    /// </summary>
    public static IReadOnlyList<string> GetDefinitionResourceNames()
    {
        return catalogAssembly
            .GetManifestResourceNames()
            .Where(name => name.StartsWith(DefinitionsPrefix, StringComparison.Ordinal) && name.EndsWith(JsonExtension, StringComparison.OrdinalIgnoreCase))
            .Order(StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>
    /// Opens an embedded resource by name. Throws when the resource does not exist.
    /// </summary>
    public static Stream OpenResource(string resourceName)
    {
        Stream? stream = catalogAssembly.GetManifestResourceStream(resourceName);

        if (stream == null)
            throw new FileNotFoundException($"The catalog resource '{resourceName}' is not embedded in {catalogAssembly.GetName().Name}.", resourceName);

        return stream;
    }

    /// <summary>
    /// Reads an embedded resource as UTF-8 text.
    /// </summary>
    public static string ReadResourceText(string resourceName)
    {
        using Stream stream = OpenResource(resourceName);
        using StreamReader reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    /// <summary>
    /// Reads the catalog JSON schema as text.
    /// </summary>
    public static string ReadSchemaText()
    {
        return ReadResourceText(SchemaResourceName);
    }
    #endregion
}
