using System.Globalization;

namespace Bastion.Windows.Storage;

/// <summary>
/// Builds the facts dictionary of a finding with invariant-culture values.
/// </summary>
internal sealed class StorageFacts
{
    #region Fields
    private readonly Dictionary<string, string> facts = new Dictionary<string, string>(StringComparer.Ordinal);
    #endregion

    #region Public Methods
    public StorageFacts Add(string key, string? value)
    {
        if (!string.IsNullOrEmpty(value))
            facts[key] = value;

        return this;
    }

    public StorageFacts Add(string key, long value)
    {
        facts[key] = value.ToString(CultureInfo.InvariantCulture);
        return this;
    }

    public StorageFacts Add(string key, bool value)
    {
        facts[key] = value ? "true" : "false";
        return this;
    }

    public StorageFacts Add(string key, DateTimeOffset? value)
    {
        if (value != null)
            facts[key] = value.Value.ToString("O", CultureInfo.InvariantCulture);

        return this;
    }

    public IReadOnlyDictionary<string, string> Build()
    {
        return facts;
    }
    #endregion
}
