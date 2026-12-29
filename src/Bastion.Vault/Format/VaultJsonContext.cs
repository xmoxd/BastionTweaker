using System.Text.Json.Serialization;
using Bastion.Vault.Model;

namespace Bastion.Vault.Format;

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, UseStringEnumConverter = true, MaxDepth = 8)]
[JsonSerializable(typeof(List<VaultIndexEntry>))]
[JsonSerializable(typeof(VaultIndexFile))]
[JsonSerializable(typeof(VaultState))]
[JsonSerializable(typeof(VaultSettings))]
internal sealed partial class VaultJsonContext : JsonSerializerContext
{
}
