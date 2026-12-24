namespace Bastion.Presentation.Models;

/// <summary>
/// One snapshot in the Health page's list: when it was taken and the change it followed.
/// </summary>
public sealed record HealthSnapshotRow(string WhenText, string DetailText);
