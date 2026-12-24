using Bastion.Core.Enums;

namespace Bastion.Presentation.Models;

/// <summary>
/// A part of Bastion that did not start, with scrubbed details for a report.
/// </summary>
public sealed record OptionalFeatureFailure(OptionalFeature Feature, string Details);
