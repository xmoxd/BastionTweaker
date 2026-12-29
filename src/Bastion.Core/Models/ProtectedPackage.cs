namespace Bastion.Core.Models;

/// <summary>
/// A package Windows or other apps depend on, which Bastion never removes.
/// </summary>
/// <param name="PackageName">The exact package name.</param>
/// <param name="Name">The product name shown in the never-removed note.</param>
public sealed record ProtectedPackage(string PackageName, string Name);
