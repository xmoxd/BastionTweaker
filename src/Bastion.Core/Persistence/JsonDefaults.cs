using System.Collections.Concurrent;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization.Metadata;

namespace Bastion.Core.Persistence;

/// <summary>
/// Fills in every field a file leaves out, or holds as null, with the value a new object of
/// that type starts with, at every level: sections, list items and dictionary values.
///
/// The serializer's generated code creates a record with init-only properties in one
/// step, and a field missing from the file then becomes null or zero instead of keeping
/// its default. Completing the JSON first gives every property its value before the
/// object is made, so a file from any earlier version loads with the current defaults.
/// Null items in lists and dictionaries are dropped. Fields without a default (required
/// ones) are left as they are, so a file that lacks one is still refused.
/// </summary>
public static class JsonDefaults
{
    #region Static Fields
    private static readonly ConcurrentDictionary<Type, JsonObject?> defaults = new ConcurrentDictionary<Type, JsonObject?>();
    #endregion

    #region Static Methods
    public static JsonNode? Complete(JsonNode? node, JsonTypeInfo typeInfo)
    {
        if (node == null)
            return null;

        switch (typeInfo.Kind)
        {
            case JsonTypeInfoKind.Object:
                if (node is JsonObject obj)
                    CompleteObject(obj, typeInfo);
                break;
            case JsonTypeInfoKind.Enumerable:
                if (node is JsonArray array && typeInfo.ElementType != null)
                    CompleteArray(array, ElementInfo(typeInfo, typeInfo.ElementType));
                break;
            case JsonTypeInfoKind.Dictionary:
                if (node is JsonObject map && typeInfo.ElementType != null)
                    CompleteDictionary(map, ElementInfo(typeInfo, typeInfo.ElementType));
                break;
        }

        return node;
    }

    private static void CompleteObject(JsonObject obj, JsonTypeInfo typeInfo)
    {
        JsonObject? fallback = DefaultsOf(typeInfo);

        foreach (JsonPropertyInfo property in typeInfo.Properties)
        {
            obj.TryGetPropertyValue(property.Name, out JsonNode? value);

            if (value == null)
            {
                JsonNode? defaultValue = fallback?[property.Name];

                if (defaultValue != null)
                    obj[property.Name] = defaultValue.DeepClone();

                continue;
            }

            JsonTypeInfo? propertyInfo = ElementInfo(typeInfo, property.PropertyType);

            if (propertyInfo != null)
                Complete(value, propertyInfo);
        }
    }

    private static void CompleteArray(JsonArray array, JsonTypeInfo? elementInfo)
    {
        for (int index = array.Count - 1; index >= 0; index--)
        {
            JsonNode? item = array[index];

            if (item == null)
            {
                array.RemoveAt(index);
                continue;
            }

            if (elementInfo != null)
                Complete(item, elementInfo);
        }
    }

    private static void CompleteDictionary(JsonObject map, JsonTypeInfo? elementInfo)
    {
        foreach (string key in map.Select(pair => pair.Key).ToList())
        {
            JsonNode? item = map[key];

            if (item == null)
            {
                map.Remove(key);
                continue;
            }

            if (elementInfo != null)
                Complete(item, elementInfo);
        }
    }

    /// <summary>
    /// The metadata for a nested type, from the same context; null when the context has
    /// none, and then that part is left as written.
    /// </summary>
    private static JsonTypeInfo? ElementInfo(JsonTypeInfo owner, Type type)
    {
        try
        {
            return owner.Options.GetTypeInfo(type);
        }
        catch (NotSupportedException)
        {
            return null;
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>
    /// A new object of the type, as JSON; null for types without a public parameterless
    /// constructor, whose fields all come from the file.
    /// </summary>
    private static JsonObject? DefaultsOf(JsonTypeInfo typeInfo)
    {
        return defaults.GetOrAdd(typeInfo.Type, type => CreateDefaults(type, typeInfo));
    }

    private static JsonObject? CreateDefaults(Type type, JsonTypeInfo typeInfo)
    {
        if (type.IsAbstract || type.IsInterface)
            return null;

        ConstructorInfo? constructor = type.GetConstructor(Type.EmptyTypes);

        if (constructor == null && !type.IsValueType)
            return null;

        try
        {
            object? instance = Activator.CreateInstance(type);
            return instance == null ? null : JsonSerializer.SerializeToNode(instance, typeInfo) as JsonObject;
        }
        catch (Exception exception) when (exception is MemberAccessException or TargetInvocationException or JsonException or NotSupportedException or InvalidOperationException)
        {
            return null;
        }
    }
    #endregion
}
