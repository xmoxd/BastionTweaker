using Bastion.Core.Interfaces;
using Bastion.Core.Models;

namespace Bastion.Tests.Doubles;

public sealed class MemoryCrashReports : ICrashReports
{
    #region Properties
    public CrashReport? Last { get; set; }

    public List<string> Problems { get; } = [];
    #endregion

    #region Public Methods
    public CrashReport? TakeLast()
    {
        CrashReport? last = Last;
        Last = null;
        return last;
    }

    public void RecordProblem(string text)
    {
        Problems.Add(text);
    }
    #endregion
}
