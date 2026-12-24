using Bastion.Core.Enums;
using Bastion.Core.Models;
using Bastion.Presentation.Constants;

namespace Bastion.Presentation.Services;

/// <summary>
/// The badge label and the reason line for a recommendation, worded for a service or an
/// app.
/// </summary>
public sealed class RecommendationTexts
{
    #region Static Fields
    private static readonly Dictionary<Recommendation, string> labelKeys = new Dictionary<Recommendation, string>
    {
        [Recommendation.YourChoice] = StringKeys.RecommendationYourChoice,
        [Recommendation.Keep] = StringKeys.RecommendationKeep,
        [Recommendation.StartWhenNeeded] = StringKeys.RecommendationStartWhenNeeded,
        [Recommendation.SafeToTurnOff] = StringKeys.RecommendationSafeToTurnOff,
        [Recommendation.SuggestedToRemove] = StringKeys.RecommendationSuggestedToRemove
    };
    #endregion

    #region Fields
    private readonly DisplayFormatter formatter;
    #endregion

    public RecommendationTexts(DisplayFormatter formatter)
    {
        this.formatter = formatter;
    }

    #region Public Methods
    public string Label(Recommendation recommendation)
    {
        return formatter.GetString(labelKeys[recommendation]);
    }

    public string Reason(RecommendationResult result, CatalogTarget target)
    {
        return result.Reason switch
        {
            RecommendationReason.Catalog => result.Detail ?? string.Empty,
            RecommendationReason.WindowsComponent => formatter.GetString(StringKeys.RecommendationWindowsComponent),
            RecommendationReason.HardwareAbsent => formatter.Format(StringKeys.RecommendationHardwareAbsent, result.Detail ?? string.Empty),
            RecommendationReason.NeededByRunningService => formatter.Format(StringKeys.RecommendationNeededBy, result.Detail ?? string.Empty),
            RecommendationReason.NotUsedRecently => formatter.GetString(StringKeys.RecommendationNotUsedRecently),
            RecommendationReason.UsedRecently => formatter.GetString(StringKeys.RecommendationUsedRecently),
            RecommendationReason.NoUsageInformation => formatter.GetString(StringKeys.RecommendationNoUsageInformation),
            _ => formatter.GetString(target == CatalogTarget.App ? StringKeys.RecommendationNoInformationApp : StringKeys.RecommendationNoInformationService)
        };
    }
    #endregion
}
