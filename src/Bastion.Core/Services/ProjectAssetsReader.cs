using System.Text.Json;

namespace Bastion.Core.Services;

/// <summary>
/// Reads which package versions a restored project uses from its obj\project.assets.json:
/// every key of the "libraries" object, such as "Newtonsoft.Json/13.0.1", as the package's
/// folder names in the global packages folder ("newtonsoft.json", "13.0.1").
/// </summary>
public static class ProjectAssetsReader
{
    #region Constants
    private const string LibrariesProperty = "libraries";
    private const string TypeProperty = "type";
    private const string PackageType = "package";
    private const int MaxDepth = 64;
    #endregion

    #region Static Methods
    /// <summary>
    /// Adds each package version the file refers to, as "id/version" in lower case, to the
    /// set. A file that is not valid JSON adds nothing and returns false.
    /// </summary>
    public static bool AddPackages(Stream assets, ISet<string> packages)
    {
        try
        {
            using JsonDocument document = JsonDocument.Parse(assets, new JsonDocumentOptions { MaxDepth = MaxDepth, AllowTrailingCommas = true });

            if (document.RootElement.ValueKind != JsonValueKind.Object || !document.RootElement.TryGetProperty(LibrariesProperty, out JsonElement libraries) || libraries.ValueKind != JsonValueKind.Object)
                return true;

            foreach (JsonProperty library in libraries.EnumerateObject())
            {
                // Project references are listed too; only packages live in the global folder.
                if (library.Value.ValueKind == JsonValueKind.Object && library.Value.TryGetProperty(TypeProperty, out JsonElement type) && type.ValueKind == JsonValueKind.String && !string.Equals(type.GetString(), PackageType, StringComparison.OrdinalIgnoreCase))
                    continue;

                string? key = ToKey(library.Name);

                if (key != null)
                    packages.Add(key);
            }

            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }

    /// <summary>
    /// "Id/Version" as the global packages folder names it, "id/version" in lower case, or
    /// null when the name has no version.
    /// </summary>
    public static string? ToKey(string libraryName)
    {
        int separator = libraryName.IndexOf('/', StringComparison.Ordinal);

        if (separator <= 0 || separator == libraryName.Length - 1)
            return null;

        return libraryName.ToLowerInvariant();
    }

    public static string ToKey(string packageId, string version)
    {
        return $"{packageId}/{version}".ToLowerInvariant();
    }
    #endregion
}
