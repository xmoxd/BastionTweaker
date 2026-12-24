namespace Bastion.Core.Models;

/// <summary>
/// What a finished child process returned.
/// </summary>
public sealed class ProcessResult
{
    #region Properties
    public int ExitCode { get; init; }

    public string Output { get; init; } = string.Empty;

    public string ErrorOutput { get; init; } = string.Empty;
    #endregion
}
