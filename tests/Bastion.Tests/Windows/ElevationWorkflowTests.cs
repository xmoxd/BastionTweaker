using System.Security.Principal;
using Bastion.Windows.Security;

namespace Bastion.Tests.Windows;

/// <summary>
/// The elevation check goes through real Win32 calls. It must agree with the .NET
/// view of the same token, whether the tests run elevated (as in CI) or not.
/// </summary>
public sealed class ElevationWorkflowTests
{
    #region Public Methods
    [Fact]
    public void TheElevationCheckAgreesWithTheProcessToken()
    {
        ElevationService service = new ElevationService();
        using WindowsIdentity identity = WindowsIdentity.GetCurrent();
        WindowsPrincipal principal = new WindowsPrincipal(identity);

        bool isElevated = service.IsProcessElevated();

        Assert.Equal(principal.IsInRole(WindowsBuiltInRole.Administrator), isElevated);
    }
    #endregion
}
