using Bastion.Core.Enums;

namespace Bastion.Core.Models;

/// <summary>
/// A recommendation with its reason. Detail is the catalog's sentence, the missing
/// hardware or the dependent service's name, as the reason needs.
/// </summary>
public sealed record RecommendationResult(Recommendation Recommendation, RecommendationReason Reason, string? Detail);
