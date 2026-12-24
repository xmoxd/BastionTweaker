using Bastion.Core.Models;
using Bastion.Core.Services;

namespace Bastion.Tests.Storage;

public sealed class CheckpointMatcherTests
{
    #region Static Fields
    private static readonly DateTimeOffset moment = new DateTimeOffset(2026, 12, 10, 18, 0, 0, TimeSpan.Zero);
    #endregion

    #region Public Methods
    [Fact]
    public void TheFileStartedAtACheckpointBelongsToIt()
    {
        List<VirtualCheckpointInfo> checkpoints = [Checkpoint("Lab", "First", moment.AddDays(-3), @"D:\VMs\Lab"), Checkpoint("Lab", "Second", moment, @"D:\VMs\Lab")];

        Assert.Equal("Second", CheckpointMatcher.Match(@"D:\VMs\Lab\Lab_1.avhdx", moment.AddSeconds(5), checkpoints)?.Name);
        Assert.Equal("First", CheckpointMatcher.Match(@"D:\VMs\Lab\Lab_0.avhdx", moment.AddDays(-3).AddSeconds(-30), checkpoints)?.Name);
        Assert.Null(CheckpointMatcher.Match(@"D:\VMs\Lab\Lab_2.avhdx", moment.AddHours(1), checkpoints));
    }

    [Fact]
    public void CheckpointsMadeAtTheSameMomentAreToldApartByTheMachinesDiskFolder()
    {
        List<VirtualCheckpointInfo> checkpoints = [Checkpoint("Web", "Nightly", moment, @"E:\Web"), Checkpoint("Build", "Nightly", moment.AddSeconds(10), @"E:\Build\Disks")];

        Assert.Equal("Build", CheckpointMatcher.Match(@"E:\Build\Disks\Build_9.avhdx", moment, checkpoints)?.MachineName);
        Assert.Equal("Web", CheckpointMatcher.Match(@"E:\Web\Web_9.avhdx", moment.AddSeconds(10), checkpoints)?.MachineName);
    }
    #endregion

    #region Static Methods
    private static VirtualCheckpointInfo Checkpoint(string machine, string name, DateTimeOffset created, string folder)
    {
        return new VirtualCheckpointInfo { MachineName = machine, Name = name, CreatedAt = created, DiskFolders = [folder] };
    }
    #endregion
}
