using Bastion.Core.Enums;

namespace Bastion.Core.Models;

/// <summary>
/// One vault or subscription action for History. Subject is the item's title or the
/// subscription's name and nothing more.
/// </summary>
public sealed record PersonalChange
{
    #region Properties
    public required string Id { get; init; }

    public PersonalArea Area { get; init; }

    public PersonalAction Action { get; init; }

    public required string Subject { get; init; }

    public DateTimeOffset At { get; init; }
    #endregion
}
