namespace Bastion.Core.Models;

/// <summary>
/// The most the page files have been used since Windows started, and the fixed size the
/// fixed page file tweak would set from it.
/// </summary>
public sealed record PageFileMeasurement(long PeakBytes, long FixedBytes);
