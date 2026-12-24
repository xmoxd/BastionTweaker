using Bastion.Core.Enums;

namespace Bastion.Core.Models;

/// <summary>
/// A graphics card as Windows reports it.
/// </summary>
public sealed class GraphicsCard
{
    #region Properties
    public required string Name { get; init; }

    public GpuVendor Vendor { get; init; }

    /// <summary>
    /// The version as the vendor shows it, such as 566.14 for Nvidia.
    /// </summary>
    public string? DriverVersion { get; init; }

    public DateOnly? DriverDate { get; init; }

    /// <summary>
    /// True for cards that run DLSS Frame Generation (GeForce RTX 40 and 50 series).
    /// </summary>
    public bool SupportsFrameGeneration { get; init; }
    #endregion
}
