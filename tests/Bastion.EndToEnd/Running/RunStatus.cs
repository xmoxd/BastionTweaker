using System.Text.Json;

namespace Bastion.EndToEnd.Running;

/// <summary>
/// The small file the host script reads to follow a run: what the runner is doing, what
/// it needs (a restart or a sign-out) and the counts so far.
/// </summary>
public static class RunStatus
{
    #region Static Fields
    private static readonly JsonSerializerOptions options = new JsonSerializerOptions { WriteIndented = true };
    #endregion

    #region Static Methods
    public static void Write(RunPaths paths, string state, string? request, string step, int index, int total, RunState run)
    {
        Dictionary<string, object?> status = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["state"] = state,
            ["request"] = request,
            ["step"] = step,
            ["index"] = index,
            ["total"] = total,
            ["passed"] = run.Results.Count(result => result.Outcome == Enums.StepOutcome.Passed),
            ["failed"] = run.Results.Count(result => result.Outcome == Enums.StepOutcome.Failed),
            ["findings"] = run.Results.Count(result => result.Outcome == Enums.StepOutcome.Finding),
            ["updatedUtc"] = DateTime.UtcNow,
        };

        string temporary = paths.StatusPath + ".tmp";
        File.WriteAllText(temporary, JsonSerializer.Serialize(status, options));
        File.Move(temporary, paths.StatusPath, true);
    }
    #endregion
}
