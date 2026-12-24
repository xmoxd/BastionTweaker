using System.Diagnostics;
using Bastion.Core.Enums;
using Bastion.Core.Models;
using Bastion.Tests.Fixtures;
using Bastion.Windows.Unlock;

namespace Bastion.Tests.Windows;

/// <summary>
/// How quickly the real holder finder answers, measured on its own.
/// </summary>
[Collection(TimingGroup.Name)]
public sealed class HolderFinderTimingTests
{
    #region Public Methods
    /// <summary>
    /// The case from the bug report: a text file nothing holds, as after Notepad has read it.
    /// </summary>
    [Fact]
    public async Task AFileNothingHoldsIsAnsweredWithinTwoSecondsAsync()
    {
        using TemporaryFolder folder = new TemporaryFolder();
        string path = folder.WriteText("notes.txt", "read by an editor that has closed it again");
        Stopwatch elapsed = Stopwatch.StartNew();

        HolderSearch search = await new WindowsHolderFinder().FindAsync(path, false, TestContext.Current.CancellationToken);

        Assert.True(elapsed.Elapsed < TimeSpan.FromSeconds(2), $"The answer took {elapsed.Elapsed.TotalSeconds:0.0} s.");
        Assert.Equal(HolderSearchStatus.Complete, search.Status);
        Assert.Empty(search.Holders);
    }
    #endregion
}
