using System.Runtime.InteropServices;
using Bastion.Windows.Signing;
using Bastion.Tests.Fixtures;

namespace Bastion.Tests.Windows;

/// <summary>
/// A publisher comes from a signature only when Windows verifies it: the runtime's own
/// signed files name Microsoft, and an unsigned file names no one.
/// </summary>
public sealed class AuthenticodeSignerTests : IDisposable
{
    #region Constants
    private const string RuntimeLibrary = "coreclr.dll";
    #endregion

    #region Fields
    private readonly TemporaryFolder folder = new TemporaryFolder();
    #endregion

    #region Public Methods
    [Fact]
    public void AVerifiedSignatureNamesItsOrganisation()
    {
        string signed = Path.Combine(RuntimeEnvironment.GetRuntimeDirectory(), RuntimeLibrary);

        Assert.Equal("Microsoft Corporation", AuthenticodeSigner.GetVerifiedPublisher(signed));
    }

    [Fact]
    public void AnUnsignedFileNamesNoPublisher()
    {
        string unsigned = folder.CreateFile("tool.exe", 4096);

        Assert.Null(AuthenticodeSigner.GetVerifiedPublisher(unsigned));
    }
    #endregion

    #region Interface Implementations
    void IDisposable.Dispose()
    {
        ((IDisposable)folder).Dispose();
    }
    #endregion
}
