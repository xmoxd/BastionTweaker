namespace Bastion.Presentation.Models;

/// <summary>
/// Whether the component store's cleanup could run, whether it is ticked, and the space it
/// would reclaim.
/// </summary>
public sealed record ComponentStoreChoice(bool CanSelect, bool IsSelected, long SizeOnDisk);
