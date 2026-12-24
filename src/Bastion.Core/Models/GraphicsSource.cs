namespace Bastion.Core.Models;

/// <summary>
/// Where a recommendation comes from: Nvidia's or Microsoft's own guidance.
/// </summary>
public sealed class GraphicsSource
{
    #region Properties
    public required string Publisher { get; init; }

    public required string Title { get; init; }

    public required string Url { get; init; }
    #endregion
}
