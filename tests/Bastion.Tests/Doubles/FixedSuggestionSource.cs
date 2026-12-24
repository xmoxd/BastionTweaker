using Bastion.Core.Interfaces;
using Bastion.Core.Models;

namespace Bastion.Tests.Doubles;

/// <summary>
/// Suggestions with fixed counts; when Failure is set, reading them throws it instead.
/// </summary>
public sealed class FixedSuggestionSource : ISuggestionSource
{
    #region Properties
    public SuggestionCounts Counts { get; set; } = new SuggestionCounts(0, 0, 0);

    public Exception? Failure { get; set; }
    #endregion

    #region Public Methods
    public SuggestionCounts Read()
    {
        if (Failure != null)
            throw Failure;

        return Counts;
    }
    #endregion
}
