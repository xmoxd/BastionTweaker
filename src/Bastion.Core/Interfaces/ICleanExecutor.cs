using Bastion.Core.Models;

namespace Bastion.Core.Interfaces;

/// <summary>
/// Applies a clean plan. Every item is checked again when it is deleted; anything that
/// no longer meets the rules is skipped and recorded instead.
/// </summary>
public interface ICleanExecutor
{
    /// <summary>
    /// Deletes what the plan lists and returns the record of the run. A plan older than
    /// ten minutes is refused without deleting anything. Nothing inside the plan's
    /// exclusions, the given ones or the kept exclusion list is deleted. Review items (NuGet
    /// package versions, unconfirmed build output) are deleted only when
    /// <paramref name="allowReviewItems"/> is true, which only the app's own clean passes,
    /// after a person chose them; a plan file can never bring them in.
    /// </summary>
    public Task<CleanRun> ApplyAsync(CleanPlan plan, IReadOnlyList<string> exclusions, bool allowReviewItems, CancellationToken cancellationToken);
}
