namespace Bastion.Presentation.Models;

/// <summary>
/// One of the busiest background programs during the last session, with the catalog's
/// suggestion for it.
/// </summary>
public sealed record SessionSummaryLine(string Name, string ProcessorText, string DiskText, string Suggestion);
