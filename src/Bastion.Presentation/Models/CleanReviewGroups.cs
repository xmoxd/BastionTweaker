using Bastion.Presentation.ViewModels;

namespace Bastion.Presentation.Models;

/// <summary>
/// The Clean page's review groups, with the two whose caption follows the clean mode: NuGet
/// package versions and build output without restore files. Either is null when the scan
/// found nothing for it.
/// </summary>
public sealed record CleanReviewGroups(IReadOnlyList<CategoryGroupViewModel> Groups, CategoryGroupViewModel? Packages, CategoryGroupViewModel? UnverifiedBuildOutput);
