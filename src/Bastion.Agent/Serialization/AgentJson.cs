using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace Bastion.Agent.Serialization;

/// <summary>
/// Writes what the agent prints as indented JSON with relaxed escaping, so paths and
/// names stay readable instead of turning non-ASCII characters into \u escapes.
/// </summary>
public static class AgentJson
{
    #region Static Methods
    public static string Serialize<T>(T value, JsonTypeInfo<T> typeInfo)
    {
        using MemoryStream stream = new MemoryStream();

        using (Utf8JsonWriter writer = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
        {
            JsonSerializer.Serialize(writer, value, typeInfo);
        }

        return Encoding.UTF8.GetString(stream.ToArray());
    }
    #endregion
}
