using System.Text.Json;
using System.Text.Json.Serialization;

namespace Bastion.Catalog.Serialization;

/// <summary>
/// Reads and writes enum values as camelCase strings, such as "startupEntry",
/// and rejects numeric values so the JSON stays readable and matches the schema.
/// </summary>
public sealed class CamelCaseEnumConverter<TEnum> : JsonStringEnumConverter<TEnum> where TEnum : struct, Enum
{
    public CamelCaseEnumConverter() : base(JsonNamingPolicy.CamelCase, false)
    {
    }
}
