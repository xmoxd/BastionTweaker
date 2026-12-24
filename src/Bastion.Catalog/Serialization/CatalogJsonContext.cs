using System.Text.Json;
using System.Text.Json.Serialization;
using Bastion.Core.Enums;

namespace Bastion.Catalog.Serialization;

/// <summary>
/// Source-generated serializer metadata for catalog documents, so loading needs
/// no reflection and stays safe for trimming.
/// </summary>
[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    ReadCommentHandling = JsonCommentHandling.Disallow,
    RespectNullableAnnotations = true,
    Converters = [typeof(CamelCaseEnumConverter<TweakRisk>), typeof(CamelCaseEnumConverter<TweakGroup>), typeof(CamelCaseEnumConverter<TweakOperationKind>), typeof(CamelCaseEnumConverter<RegistryRoot>), typeof(CamelCaseEnumConverter<RegistryValueType>), typeof(CamelCaseEnumConverter<ItemKind>), typeof(CamelCaseEnumConverter<CatalogTarget>), typeof(CamelCaseEnumConverter<Recommendation>), typeof(CamelCaseEnumConverter<HardwareKind>), typeof(CamelCaseEnumConverter<GraphicsCondition>), typeof(CamelCaseEnumConverter<AdviceConfidence>), typeof(CamelCaseEnumConverter<GraphicsAction>)])]
[JsonSerializable(typeof(CatalogDocument))]
[JsonSerializable(typeof(GamingDocument))]
[JsonSerializable(typeof(GraphicsDocument))]
internal sealed partial class CatalogJsonContext : JsonSerializerContext
{
}
