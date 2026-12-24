using Bastion.Core.Enums;

namespace Bastion.Core.Persistence;

public sealed class DataReadResult<T> where T : class
{
    #region Properties
    public DataReadOutcome Outcome { get; }

    /// <summary>
    /// The contents, when the outcome is <see cref="DataReadOutcome.Loaded"/> or
    /// <see cref="DataReadOutcome.Upgraded"/>.
    /// </summary>
    public T? Value { get; }

    /// <summary>
    /// The format version found in the file; 0 for files written before formats were
    /// versioned.
    /// </summary>
    public int FileVersion { get; }

    /// <summary>
    /// Why the file could not be used, in plain words, without its contents.
    /// </summary>
    public string? Problem { get; }

    public bool IsUsable
    {
        get
        {
            return Value != null;
        }
    }
    #endregion

    public DataReadResult(DataReadOutcome outcome, T? value, int fileVersion, string? problem)
    {
        Outcome = outcome;
        Value = value;
        FileVersion = fileVersion;
        Problem = problem;
    }

}
