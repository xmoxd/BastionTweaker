using Bastion.Core.Enums;

namespace Bastion.Core.Models;

/// <summary>
/// The result of one automatic scan run; the summary is there when it ran.
/// </summary>
public sealed record AutoScanRun(AutoScanRunResult Result, AutoScanSummary? Summary);
