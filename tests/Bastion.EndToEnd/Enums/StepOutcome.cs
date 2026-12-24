namespace Bastion.EndToEnd.Enums;

public enum StepOutcome
{
    Passed,

    Failed,

    /// <summary>
    /// The app did what it should, but Windows behaves differently from what the step
    /// expects, for example on a preview build. Reported, not forced to pass.
    /// </summary>
    Finding,

    Skipped
}
