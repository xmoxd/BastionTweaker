using Bastion.Core.Enums;
using Bastion.Core.Models;

namespace Bastion.Core.Services;

/// <summary>
/// Narrows a plan to what one clean mode takes. It only ever removes items, so a selection
/// can never add anything the planner did not offer: a protected item is never in a plan
/// and so can never be selected, whatever paths are ticked.
///
/// Quick keeps the safe items. Full adds the review items the planner suggests. Custom
/// keeps exactly the ticked items, safe or review.
/// </summary>
public static class CleanSelector
{
    #region Static Methods
    public static CleanPlan Select(CleanPlan plan, CleanSelection selection)
    {
        HashSet<string> ticked = new HashSet<string>(selection.TickedPaths.Select(Trim), StringComparer.OrdinalIgnoreCase);
        List<CleanPlanItem> items = plan.Items.Where(item => IsSelected(item, selection.Mode, ticked)).ToList();

        return new CleanPlan
        {
            Id = plan.Id,
            CreatedAt = plan.CreatedAt,
            BuildRoots = plan.BuildRoots,
            Exclusions = plan.Exclusions,
            Items = items,
            TotalSizeOnDisk = items.Sum(item => item.SizeOnDisk),
            TotalFileCount = items.Sum(item => item.FileCount)
        };
    }

    public static bool IsSelected(CleanPlanItem item, CleanSelectionMode mode, IReadOnlySet<string> tickedPaths)
    {
        return mode switch
        {
            CleanSelectionMode.Quick => !CleanRules.IsReviewKind(item.Kind),
            CleanSelectionMode.Full => !CleanRules.IsReviewKind(item.Kind) || (item.Kind == CleanItemKind.PackageVersion && item.IsSuggested),
            _ => tickedPaths.Contains(Trim(item.Path))
        };
    }

    private static string Trim(string path)
    {
        return path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
    }
    #endregion
}
