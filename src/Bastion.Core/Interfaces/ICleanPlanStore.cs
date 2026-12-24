using Bastion.Core.Models;

namespace Bastion.Core.Interfaces;

/// <summary>
/// Keeps clean plans between "clean storage --plan" and "clean storage --apply".
/// </summary>
public interface ICleanPlanStore
{
    public void Save(CleanPlan plan);

    /// <summary>
    /// Returns the plan with the identifier, or null when there is none.
    /// </summary>
    public CleanPlan? Load(string id);

    /// <summary>
    /// Returns the most recently made plan, or null when there is none.
    /// </summary>
    public CleanPlan? LoadLatest();
}
