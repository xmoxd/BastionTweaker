using Bastion.Core.Enums;
using Bastion.Core.Interfaces;

namespace Bastion.Core.Models;

/// <summary>
/// The holders found for a path and whether the search finished.
/// </summary>
public sealed record HolderSearch(IReadOnlyList<IHeldProcess> Holders, HolderSearchStatus Status);
