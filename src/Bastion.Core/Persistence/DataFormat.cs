using System.Text.Json.Nodes;
using System.Text.Json.Serialization.Metadata;
using Bastion.Core.Enums;

namespace Bastion.Core.Persistence;

/// <summary>
/// How one of Bastion's data files is written and read back: its current format version,
/// the serializer metadata for its contents and the steps that bring an older file up to
/// date. Objects carry the version as a field; lists are kept as
/// { "formatVersion": n, "items": [...] }. Files written before 0.5.1 carry no version and
/// count as format 0.
/// </summary>
public sealed class DataFormat<T> where T : class
{
    #region Constants
    public const string DefaultVersionProperty = "formatVersion";
    public const string ItemsProperty = "items";
    #endregion

    #region Properties
    public DataKind Kind { get; }

    public int CurrentVersion { get; }

    public JsonTypeInfo<T> TypeInfo { get; }

    public IReadOnlyList<DataUpgrade> Upgrades { get; }

    /// <summary>
    /// The field that holds the version. A model that already kept its own version field
    /// before formats were versioned names it here, so older files keep reading.
    /// </summary>
    public string VersionProperty { get; init; } = DefaultVersionProperty;

    /// <summary>
    /// Reads a format 0 file that was not JSON at all into the JSON the upgrade path
    /// starts from; null when every version of the file was JSON.
    /// </summary>
    public Func<string, JsonNode?>? ReadLegacyText { get; init; }

    public bool IsList
    {
        get
        {
            return TypeInfo.Kind == JsonTypeInfoKind.Enumerable;
        }
    }
    #endregion

    public DataFormat(DataKind kind, int currentVersion, JsonTypeInfo<T> typeInfo, IReadOnlyList<DataUpgrade> upgrades)
    {
        Kind = kind;
        CurrentVersion = currentVersion;
        TypeInfo = typeInfo;
        Upgrades = upgrades;
    }
}
