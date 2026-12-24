using Bastion.Core.Enums;

namespace Bastion.Core.Models;

/// <summary>
/// What the catalog knows about a service or an app: how to recognise it, what Bastion
/// suggests and why.
///
/// A service matches by its service name first (a trailing * matches any ending), then
/// by its publisher; an app matches by a name its own name contains, then by its
/// publisher. Name matches win over publisher matches. The lists are settable so that
/// one the JSON leaves out stays empty when it is read.
/// </summary>
public sealed class CatalogRecommendation
{
    #region Properties
    public required string Id { get; init; }

    /// <summary>
    /// What the entry is about, such as "ASUS Armoury Crate".
    /// </summary>
    public required string Name { get; init; }

    public CatalogTarget AppliesTo { get; init; }

    public IReadOnlyList<string> ServiceNames { get; set; } = [];

    public IReadOnlyList<string> AppNames { get; set; } = [];

    public IReadOnlyList<string> Publishers { get; set; } = [];

    /// <summary>
    /// The heading of a group of services that belong together, or null.
    /// </summary>
    public string? Group { get; init; }

    public Recommendation Recommendation { get; init; }

    /// <summary>
    /// One short English sentence, shown under the badge.
    /// </summary>
    public required string Reason { get; init; }

    /// <summary>
    /// The hardware it is made for, or null when it is not tied to any.
    /// </summary>
    public HardwareRequirement? Hardware { get; init; }
    #endregion
}
