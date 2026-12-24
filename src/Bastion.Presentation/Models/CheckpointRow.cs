namespace Bastion.Presentation.Models;

/// <summary>
/// One Hyper-V checkpoint under its machine: its name, when it was made and its size.
/// </summary>
public sealed record CheckpointRow(string Name, string Detail, string SizeText, long SizeOnDisk);
