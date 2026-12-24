using System.Text.Json.Nodes;

namespace Bastion.Core.Persistence;

/// <summary>
/// One step of a file's upgrade path: turns the contents written in format
/// <see cref="FromVersion"/> into the next format. A step changes only what changed
/// between the two; fields that were simply added are filled from the defaults later.
/// </summary>
public sealed class DataUpgrade
{
    #region Properties
    public int FromVersion { get; }

    public Func<JsonNode, JsonNode> Apply { get; }
    #endregion

    public DataUpgrade(int fromVersion, Func<JsonNode, JsonNode> apply)
    {
        FromVersion = fromVersion;
        Apply = apply;
    }
}
