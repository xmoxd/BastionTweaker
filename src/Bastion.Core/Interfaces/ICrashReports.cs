using Bastion.Core.Models;

namespace Bastion.Core.Interfaces;

/// <summary>
/// The crash and problem records in Bastion's data folder, which only administrators can
/// read or change. The text given here must already be scrubbed.
/// </summary>
public interface ICrashReports
{
    /// <summary>
    /// The crash recorded since the last start, if any. It is kept under a dated name, so
    /// it is reported once.
    /// </summary>
    public CrashReport? TakeLast();

    /// <summary>
    /// Adds a problem that did not close the app, such as a part that did not start.
    /// </summary>
    public void RecordProblem(string text);
}
