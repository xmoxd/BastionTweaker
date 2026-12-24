using Bastion.Core.Enums;

namespace Bastion.Core.Models;

/// <summary>
/// Describes a system object that Bastion inspects, such as a cache folder,
/// a service or a startup entry. Items are what tweaks and reports talk about.
/// </summary>
public sealed class ItemDefinition
{
    #region Properties
    /// <summary>
    /// Stable identifier in dotted lowercase form, such as "storage.nuget-cache".
    /// </summary>
    public required string Id { get; init; }

    /// <summary>
    /// Short English name shown in lists.
    /// </summary>
    public required string Name { get; init; }

    /// <summary>
    /// One or two English sentences that explain what the item is.
    /// </summary>
    public required string Description { get; init; }

    /// <summary>
    /// The kind of object the target refers to.
    /// </summary>
    public ItemKind Kind { get; init; }

    /// <summary>
    /// Where to find the object. For folders and files this is a path that may
    /// contain environment variables such as %USERPROFILE%; for services it is the
    /// service name; for scheduled tasks it is the full task path.
    /// </summary>
    public required string Target { get; init; }
    #endregion
}
