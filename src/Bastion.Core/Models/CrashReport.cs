namespace Bastion.Core.Models;

/// <summary>
/// What Bastion left behind when it last closed unexpectedly: when, and the details it
/// wrote then, already free of personal folders and secrets.
/// </summary>
public sealed record CrashReport(DateTimeOffset At, string Details);
