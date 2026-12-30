using System.Text.Json.Serialization;

namespace Bastion.Core.Models;

/// <summary>
/// Everything on the Subscriptions page for one Windows user. <see cref="Rates"/> are the
/// exchange rates the person typed in, as units of <see cref="HomeCurrency"/> for one
/// unit of each other currency; Bastion never fetches rates. With no home currency chosen,
/// the Windows region's currency is used unless <see cref="KeepCurrenciesApart"/> is set.
/// </summary>
public sealed record SubscriptionBook
{
    #region Constants
    public const int CurrentVersion = 1;
    #endregion

    #region Properties
    public int Version { get; init; } = CurrentVersion;

    public string? HomeCurrency { get; init; }

    /// <summary>
    /// The person turned the home currency off: totals stay per currency.
    /// </summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public bool KeepCurrenciesApart { get; init; }

    public IReadOnlyDictionary<string, decimal> Rates { get; init; } = new Dictionary<string, decimal>();

    public IReadOnlyList<Subscription> Subscriptions { get; init; } = [];
    #endregion
}
