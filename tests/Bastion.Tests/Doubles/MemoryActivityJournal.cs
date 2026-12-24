using Bastion.Core.Interfaces;
using Bastion.Core.Models;

namespace Bastion.Tests.Doubles;

/// <summary>
/// Keeps History's activity records in memory.
/// </summary>
public sealed class MemoryActivityJournal : IActivityJournal
{
    #region Properties
    public List<ActivityRecord> Records { get; } = [];
    #endregion

    #region Public Methods
    public void Write(ActivityRecord record)
    {
        Records.Add(record);
    }

    public IReadOnlyList<ActivityRecord> ReadAll()
    {
        return Records.ToList();
    }
    #endregion
}
