namespace Bastion.Tests.Fixtures;

/// <summary>
/// Tests that measure how long something takes run on their own, not next to the rest of
/// the suite, so the time measured is the app's and not the test machine's load.
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class TimingGroup
{
    #region Constants
    public const string Name = "Timing";
    #endregion
}
