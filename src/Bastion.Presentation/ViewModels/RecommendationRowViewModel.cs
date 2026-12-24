using Bastion.Core.Enums;
using CommunityToolkit.Mvvm.Input;

namespace Bastion.Presentation.ViewModels;

/// <summary>
/// One graphics recommendation: what it is now, what is suggested, why, where the advice
/// comes from, and the button that opens the place to change it, when there is one.
/// </summary>
public sealed class RecommendationRowViewModel
{
    #region Properties
    public required string Id { get; init; }

    public required string Title { get; init; }

    public required AdviceConfidence Confidence { get; init; }

    public required string ConfidenceText { get; init; }

    public required string NowText { get; init; }

    public required string SuggestedText { get; init; }

    public required string Reason { get; init; }

    public required string SourceText { get; init; }

    public string ActionText { get; init; } = string.Empty;

    public IRelayCommand? OpenCommand { get; init; }

    public bool HasAction
    {
        get
        {
            return OpenCommand != null;
        }
    }
    #endregion
}
