using Bastion.Core.Interfaces;
using Bastion.Core.Models;

namespace Bastion.Tests.Doubles;

public sealed class FixedWindowsVersion : IWindowsVersionSource
{
    #region Properties
    public WindowsVersion Version { get; set; } = new WindowsVersion(26100, "Professional");
    #endregion

    #region Public Methods
    public WindowsVersion Read()
    {
        return Version;
    }
    #endregion
}
