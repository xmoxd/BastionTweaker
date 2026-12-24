using Bastion.Core.Enums;

namespace Bastion.Core.Models;

/// <summary>
/// One tweak as data: its name and explanation (string keys), where it is listed, how it
/// is labelled, where it applies and the changes it makes. Detecting, applying and undoing
/// are the same for every tweak and work only from <see cref="Operations"/>.
/// </summary>
public sealed class TweakDefinition
{
    #region Properties
    /// <summary>
    /// Stable identifier in dotted lowercase form, such as "privacy.advertising-id". It
    /// never changes once published, because saved state refers to it.
    /// </summary>
    public required string Id { get; init; }

    public required string NameKey { get; init; }

    public required string ExplanationKey { get; init; }

    public TweakGroup Group { get; init; }

    public TweakRisk Risk { get; init; }

    public bool RequiresRestart { get; init; }

    public TweakApplicability AppliesTo { get; set; } = new TweakApplicability();

    /// <summary>
    /// A measurement shown with the tweak, such as pageFile for the page file's peak use.
    /// </summary>
    public string? Measurement { get; init; }

    public required IReadOnlyList<TweakOperation> Operations { get; init; }
    #endregion
}
