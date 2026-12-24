namespace Bastion.Core.Interfaces;

/// <summary>
/// When Windows last saw a program run, by its file name.
/// </summary>
public interface IProgramRunHistory
{
    /// <summary>
    /// The latest run of any of the programs, or null when none is known.
    /// </summary>
    public DateTimeOffset? LastRunOf(IReadOnlyCollection<string> executableNames);
}
