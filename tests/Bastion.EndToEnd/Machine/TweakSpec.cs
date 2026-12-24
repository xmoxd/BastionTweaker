using System.Text.Json;
using Microsoft.Win32;

namespace Bastion.EndToEnd.Machine;

/// <summary>
/// One tweak from the catalog the app is built with: its name key and the settings it
/// changes, which the steps read back from the machine.
/// </summary>
public sealed record TweakSpec(string Id, string NameKey, string Risk, bool RequiresRestart, IReadOnlyList<TweakOperation> Operations)
{
    #region Static Methods
    public static IReadOnlyList<TweakSpec> Load(string catalogPath)
    {
        using JsonDocument document = JsonDocument.Parse(File.ReadAllText(catalogPath));
        List<TweakSpec> tweaks = [];

        foreach (JsonElement tweak in document.RootElement.GetProperty("tweaks").EnumerateArray())
        {
            List<TweakOperation> operations = [];

            foreach (JsonElement operation in tweak.GetProperty("operations").EnumerateArray())
            {
                operations.Add(new TweakOperation(Text(operation, "kind")!, Hive(Text(operation, "root")), Text(operation, "target") ?? string.Empty, Text(operation, "valueName") ?? string.Empty, Text(operation, "valueType"), Text(operation, "applied") ?? string.Empty, Text(operation, "default")));
            }

            tweaks.Add(new TweakSpec(Text(tweak, "id")!, Text(tweak, "nameKey")!, Text(tweak, "risk")!, tweak.GetProperty("requiresRestart").GetBoolean(), operations));
        }

        return tweaks;
    }

    private static string? Text(JsonElement element, string name)
    {
        return element.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
    }

    private static RegistryHive Hive(string? root)
    {
        return string.Equals(root, "localMachine", StringComparison.Ordinal) ? RegistryHive.LocalMachine : RegistryHive.CurrentUser;
    }
    #endregion
}
