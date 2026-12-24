namespace Bastion.Presentation.Models;

/// <summary>
/// The Windows accent colour and the six shades Windows derives from it, darkest first.
/// </summary>
public sealed record AccentShades(RgbColor Dark3, RgbColor Dark2, RgbColor Dark1, RgbColor Accent, RgbColor Light1, RgbColor Light2, RgbColor Light3)
{
    #region Properties
    /// <summary>
    /// The seven colours, darkest first.
    /// </summary>
    public IReadOnlyList<RgbColor> Ordered
    {
        get
        {
            return [Dark3, Dark2, Dark1, Accent, Light1, Light2, Light3];
        }
    }
    #endregion
}
