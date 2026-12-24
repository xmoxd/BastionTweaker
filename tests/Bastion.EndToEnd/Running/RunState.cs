using System.Text.Json;
using System.Text.Json.Serialization;

namespace Bastion.EndToEnd.Running;

/// <summary>
/// Where a run is, saved after every step, so the run carries on after a sign-out or a
/// restart: the next step, the results so far and values steps hand to later steps.
/// </summary>
public sealed class RunState
{
    #region Static Fields
    private static readonly JsonSerializerOptions options = new JsonSerializerOptions { WriteIndented = true, Converters = { new JsonStringEnumConverter() } };
    #endregion

    #region Properties
    public string RunId { get; set; } = string.Empty;

    public DateTime StartedUtc { get; set; }

    public int NextIndex { get; set; }

    /// <summary>
    /// The step that was running when the state was saved, or -1. A run that finds this
    /// set when it starts was cut off in the middle of that step.
    /// </summary>
    public int RunningIndex { get; set; } = -1;

    public List<StepResult> Results { get; set; } = [];

    public Dictionary<string, string> Data { get; set; } = new Dictionary<string, string>(StringComparer.Ordinal);
    #endregion

    #region Public Methods
    public void Save(string path)
    {
        string temporary = path + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(this, options));
        File.Move(temporary, path, true);
    }
    #endregion

    #region Static Methods
    public static RunState? Load(string path)
    {
        if (!File.Exists(path))
            return null;

        return JsonSerializer.Deserialize<RunState>(File.ReadAllText(path), options);
    }
    #endregion
}
