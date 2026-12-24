using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Bastion.Core.Enums;

namespace Bastion.Core.Persistence;

/// <summary>
/// The one way Bastion reads and writes its data files.
///
/// Flow when reading: parse the JSON (or, for a format 0 file that was plain text, read it
/// with the format's legacy reader) → find the format version, 0 when there is none →
/// refuse a newer version → run each upgrade step from that version to the current one →
/// fill every missing or null field with its default → turn it into the model. Anything
/// that fails is reported as unreadable with a plain reason; nothing here throws for a bad
/// file, and the caller decides what to do with it.
/// </summary>
public static class DataFileReader
{
    #region Constants
    private const int DefaultMaxDepth = 64;
    #endregion

    #region Static Fields
    private static readonly byte[] byteOrderMark = [0xEF, 0xBB, 0xBF];
    #endregion

    #region Static Methods
    public static DataReadResult<T> Read<T>(DataFormat<T> format, ReadOnlySpan<byte> bytes) where T : class
    {
        if (bytes.StartsWith(byteOrderMark))
            bytes = bytes[byteOrderMark.Length..];

        JsonNode? root = Parse(format, bytes);

        if (root == null && format.ReadLegacyText != null)
            root = ReadLegacy(format, bytes);

        if (root == null)
            return Unreadable<T>("The file is damaged.", 0);

        int version;
        JsonNode? payload;

        if (!TryFindPayload(format, root, out version, out payload) || payload == null)
        {
            JsonNode? legacy = format.ReadLegacyText == null ? null : ReadLegacy(format, bytes);

            if (legacy == null || !TryFindPayload(format, legacy, out version, out payload) || payload == null)
                return Unreadable<T>("The file is not in a shape Bastion knows.", version);
        }

        if (version > format.CurrentVersion)
            return new DataReadResult<T>(DataReadOutcome.NewerVersion, null, version, "The file was written by a newer version of Bastion.");

        try
        {
            for (int from = version; from < format.CurrentVersion; from++)
            {
                DataUpgrade? step = format.Upgrades.FirstOrDefault(upgrade => upgrade.FromVersion == from);

                if (step != null)
                    payload = step.Apply(payload);
            }

            JsonDefaults.Complete(payload, format.TypeInfo);
            T? value = payload.Deserialize(format.TypeInfo);
            return value == null ? Unreadable<T>("The file is empty.", version) : new DataReadResult<T>(version < format.CurrentVersion ? DataReadOutcome.Upgraded : DataReadOutcome.Loaded, value, version, null);
        }
        catch (Exception exception) when (exception is JsonException or NotSupportedException or InvalidOperationException or FormatException or ArgumentException)
        {
            return Unreadable<T>("The file is damaged.", version);
        }
    }

    public static byte[] Write<T>(DataFormat<T> format, T value) where T : class
    {
        JsonNode? contents = JsonSerializer.SerializeToNode(value, format.TypeInfo);
        JsonObject file;

        if (format.IsList)
        {
            file = new JsonObject
            {
                [format.VersionProperty] = format.CurrentVersion,
                [DataFormat<T>.ItemsProperty] = contents
            };
        }
        else
        {
            file = new JsonObject();

            if (!HasProperty(format, format.VersionProperty))
                file[format.VersionProperty] = format.CurrentVersion;

            if (contents is JsonObject obj)
            {
                foreach (string key in obj.Select(pair => pair.Key).ToList())
                {
                    JsonNode? item = obj[key];
                    obj.Remove(key);
                    file[key] = item;
                }
            }
        }

        return Encoding.UTF8.GetBytes(file.ToJsonString(format.TypeInfo.Options));
    }

    private static DataReadResult<T> Unreadable<T>(string problem, int version) where T : class
    {
        return new DataReadResult<T>(DataReadOutcome.Unreadable, null, version, problem);
    }

    private static JsonNode? Parse<T>(DataFormat<T> format, ReadOnlySpan<byte> bytes) where T : class
    {
        JsonSerializerOptions options = format.TypeInfo.Options;
        JsonDocumentOptions documentOptions = new JsonDocumentOptions
        {
            MaxDepth = options.MaxDepth == 0 ? DefaultMaxDepth : options.MaxDepth,
            AllowTrailingCommas = options.AllowTrailingCommas,
            CommentHandling = options.ReadCommentHandling
        };

        try
        {
            return JsonNode.Parse(bytes, new JsonNodeOptions { PropertyNameCaseInsensitive = options.PropertyNameCaseInsensitive }, documentOptions);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static JsonNode? ReadLegacy<T>(DataFormat<T> format, ReadOnlySpan<byte> bytes) where T : class
    {
        try
        {
            string text = new UTF8Encoding(false, true).GetString(bytes);
            return format.ReadLegacyText!(text);
        }
        catch (DecoderFallbackException)
        {
            return null;
        }
    }

    /// <summary>
    /// Finds the version and the part of the file that holds the contents. A list file in
    /// format 0 is a bare list; from format 1 it is an object with the version and items.
    /// </summary>
    private static bool TryFindPayload<T>(DataFormat<T> format, JsonNode root, out int version, out JsonNode? payload) where T : class
    {
        version = 0;
        payload = null;

        if (root is JsonObject obj && obj.TryGetPropertyValue(format.VersionProperty, out JsonNode? versionNode))
        {
            if (versionNode is not JsonValue versionValue || !versionValue.TryGetValue(out int number) || number < 0)
                return false;

            version = number;

            if (format.IsList)
            {
                obj.TryGetPropertyValue(DataFormat<T>.ItemsProperty, out payload);
                return payload is JsonArray;
            }

            payload = obj;
            return true;
        }

        if (format.IsList)
        {
            payload = root;
            return root is JsonArray;
        }

        payload = root;
        return root is JsonObject;
    }

    private static bool HasProperty<T>(DataFormat<T> format, string name) where T : class
    {
        return format.TypeInfo.Properties.Any(property => string.Equals(property.Name, name, StringComparison.Ordinal));
    }
    #endregion
}
