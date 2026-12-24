using Bastion.Core.Models;

namespace Bastion.Core.Interfaces;

/// <summary>
/// The record of every clean run, kept in Bastion's data folder.
/// </summary>
public interface ICleanJournal
{
    /// <summary>
    /// Adds the record of one run.
    /// </summary>
    public void Write(CleanRun run);

    /// <summary>
    /// Returns every readable record, newest first. Records that cannot be read are
    /// left out.
    /// </summary>
    public IReadOnlyList<CleanRun> ReadAll();
}
