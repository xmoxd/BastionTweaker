namespace Bastion.Core.Models;

/// <summary>
/// What a CSV, or rows pasted from a spreadsheet, gave for the import preview: a draft for
/// each row, or a <see cref="Problem"/> when the text as a whole cannot be read.
/// </summary>
public sealed record CsvDraftResult(IReadOnlyList<SubscriptionDraft> Drafts, string? Problem);
