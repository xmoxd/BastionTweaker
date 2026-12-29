using Bastion.Core.Enums;

namespace Bastion.Core.Models;

/// <summary>
/// A Windows app in the built-in apps list, matched by its exact package name.
/// </summary>
/// <param name="PackageName">The package name, such as Clipchamp.Clipchamp, without the publisher id.</param>
/// <param name="Name">The product name shown on the page.</param>
/// <param name="Group">Where the page lists it.</param>
/// <param name="StoreId">The Microsoft Store product id, used to install it again; null when the Store has no page for it.</param>
public sealed record BuiltInAppDefinition(string PackageName, string Name, BuiltInAppGroup Group, string? StoreId);
