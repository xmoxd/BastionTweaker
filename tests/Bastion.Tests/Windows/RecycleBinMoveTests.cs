using Bastion.Windows.Unlock;

namespace Bastion.Tests.Windows;

/// <summary>
/// The shell says "no rights" in more than one way; each must offer the permanent delete.
/// </summary>
public sealed class RecycleBinMoveTests
{
    #region Constants
    private const int SharingViolation = unchecked((int)0x80070020);
    #endregion

    #region Public Methods
    [Theory]
    [InlineData(unchecked((int)0x80070005))]
    [InlineData(unchecked((int)0x80270021))]
    [InlineData(unchecked((int)0x80270002))]
    public void EveryWayTheShellSaysNoRightsOffersThePermanentDelete(int result)
    {
        Assert.Equal(RecycleBinMove.ExitNoRights, RecycleBinMove.ExitForFailure(result, true));
    }

    [Fact]
    public void AFailureForAnotherReasonIsNoRightsOnlyWhenTheUserMayNotDeleteTheFile()
    {
        Assert.Equal(RecycleBinMove.ExitFailed, RecycleBinMove.ExitForFailure(SharingViolation, true));
        Assert.Equal(RecycleBinMove.ExitNoRights, RecycleBinMove.ExitForFailure(SharingViolation, false));
        Assert.Equal(RecycleBinMove.ExitNoRights, RecycleBinMove.ExitForFailure(null, false));
        Assert.Equal(RecycleBinMove.ExitFailed, RecycleBinMove.ExitForFailure(null, true));
    }
    #endregion
}
