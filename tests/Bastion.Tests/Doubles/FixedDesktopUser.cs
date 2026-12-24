using Bastion.Core.Interfaces;
using Bastion.Core.Models;

namespace Bastion.Tests.Doubles;

/// <summary>
/// A desktop user chosen by the test, or none.
/// </summary>
public sealed class FixedDesktopUser : IDesktopUser
{
    #region Constants
    public const string AlexSid = "S-1-5-21-1004336348-1177238915-682003330-1001";
    #endregion

    #region Properties
    public DesktopAccount? Account { get; set; } = new DesktopAccount(AlexSid, @"CONTOSO\alex", @"C:\Users\alex\AppData\Roaming\Microsoft\Windows\Start Menu\Programs\Startup");
    #endregion

    #region Public Methods
    public DesktopAccount? Find()
    {
        return Account;
    }
    #endregion
}
