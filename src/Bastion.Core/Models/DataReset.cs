using Bastion.Core.Enums;

namespace Bastion.Core.Models;

/// <summary>
/// A data file Bastion could not read: it was set aside under <see cref="SetAsidePath"/>
/// and that part of Bastion started again from its defaults.
/// </summary>
public sealed record DataReset
{
    #region Properties
    public required DataKind Kind { get; init; }

    public required string FilePath { get; init; }

    public required string SetAsidePath { get; init; }

    public string Problem { get; init; } = string.Empty;

    public DateTimeOffset At { get; init; }
    #endregion
}
