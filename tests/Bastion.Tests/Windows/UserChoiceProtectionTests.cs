using Bastion.Core.Enums;
using Bastion.Tests.Doubles;
using Bastion.Windows.Startup;

namespace Bastion.Tests.Windows;

/// <summary>
/// The User Choice Protection Driver refuses the Widgets policy value to every program but
/// Windows' own, although the key opens for writing. "Turn off Widgets" is listed only where
/// a write could succeed.
/// </summary>
public sealed class UserChoiceProtectionTests
{
    #region Constants
    private const string WidgetsKey = @"SOFTWARE\Policies\Microsoft\Dsh";
    private const string WidgetsValue = "AllowNewsAndInterests";
    #endregion

    #region Public Methods
    [Fact]
    public void WhileTheDriverRunsTheWidgetsPolicyValueIsGuarded()
    {
        UserChoiceProtection protection = new UserChoiceProtection(() => true);

        Assert.True(protection.Guards(RegistryRoot.LocalMachine, WidgetsKey, WidgetsValue));
    }

    [Fact]
    public void WithoutTheDriverTheWidgetsPolicyValueIsNotGuarded()
    {
        UserChoiceProtection protection = new UserChoiceProtection(() => false);

        Assert.False(protection.Guards(RegistryRoot.LocalMachine, WidgetsKey, WidgetsValue));
    }

    [Fact]
    public void OtherValuesAndOtherRootsAreNotGuarded()
    {
        UserChoiceProtection protection = new UserChoiceProtection(() => true);

        Assert.False(protection.Guards(RegistryRoot.LocalMachine, WidgetsKey, "SomethingElse"));
        Assert.False(protection.Guards(RegistryRoot.CurrentUser, WidgetsKey, WidgetsValue));
        Assert.False(protection.Guards(RegistryRoot.LocalMachine, @"SOFTWARE\Policies\Microsoft\Windows\Explorer", WidgetsValue));
    }

    [Fact]
    public void AGuardedValueIsNotWritableWhateverTheKeySays()
    {
        int driverChecks = 0;
        WindowsRegistryAccess registry = new WindowsRegistryAccess(new FixedDesktopUser(), new UserChoiceProtection(() => ++driverChecks > 0));

        Assert.False(registry.CanWrite(RegistryRoot.LocalMachine, WidgetsKey, WidgetsValue));
        Assert.Equal(1, driverChecks);
    }
    #endregion
}
