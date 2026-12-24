using Bastion.Core.Models;

namespace Bastion.Core.Interfaces;

/// <summary>
/// Keeps game sessions, repairs, moves and Recycle Bin actions for History, in Bastion's
/// protected data folder.
/// </summary>
public interface IActivityJournal
{
    public void Write(ActivityRecord record);

    public IReadOnlyList<ActivityRecord> ReadAll();
}
