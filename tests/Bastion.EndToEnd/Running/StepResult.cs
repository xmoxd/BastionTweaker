using Bastion.EndToEnd.Enums;

namespace Bastion.EndToEnd.Running;

public sealed record StepResult(int Index, string Id, string Area, string Title, StepOutcome Outcome, string Message, double Seconds, string? Screenshot, DateTime StartedUtc);
