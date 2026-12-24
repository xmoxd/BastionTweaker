namespace Bastion.Core.Models;

/// <summary>
/// What a CSV gave: the subscriptions that could be read, and a plain reason for each line
/// that could not, by its line number in the file.
/// </summary>
public sealed record CsvImportResult(IReadOnlyList<Subscription> Subscriptions, IReadOnlyList<(int Line, string Problem)> Problems);
