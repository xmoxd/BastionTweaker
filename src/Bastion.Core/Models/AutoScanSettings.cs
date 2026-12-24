namespace Bastion.Core.Models;

/// <summary>
/// The automatic scan choices. All are off until the user turns them on.
/// </summary>
public sealed record AutoScanSettings(bool ScanAtSignIn, bool ScanWeekly, bool CleanSafeItems);
