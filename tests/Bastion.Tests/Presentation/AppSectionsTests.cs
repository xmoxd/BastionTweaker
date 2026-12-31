using Bastion.Presentation.Enums;
using Bastion.Presentation.Services;

namespace Bastion.Tests.Presentation;

/// <summary>
/// The app's structure: which navigation item each page selects, which tabs it is one of,
/// and Health keeping Home selected because it opens from Home's trends.
/// </summary>
public sealed class AppSectionsTests
{
    #region Public Methods
    [Theory]
    [InlineData(AppPage.Unlock, AppPage.Clean)]
    [InlineData(AppPage.Startup, AppPage.Apps)]
    [InlineData(AppPage.BuiltInApps, AppPage.Apps)]
    [InlineData(AppPage.Services, AppPage.Tweaks)]
    [InlineData(AppPage.Gaming, AppPage.Tweaks)]
    [InlineData(AppPage.Memory, AppPage.Tweaks)]
    [InlineData(AppPage.Health, AppPage.Home)]
    [InlineData(AppPage.Vault, AppPage.Vault)]
    [InlineData(AppPage.History, AppPage.History)]
    public void EachPageSelectsTheItemItBelongsTo(AppPage page, AppPage item)
    {
        Assert.Equal(item, AppSections.NavigationItem(page));
    }

    [Theory]
    [InlineData(AppPage.Clean, AppSection.Clean)]
    [InlineData(AppPage.Unlock, AppSection.Clean)]
    [InlineData(AppPage.Apps, AppSection.Apps)]
    [InlineData(AppPage.Startup, AppSection.Apps)]
    [InlineData(AppPage.BuiltInApps, AppSection.Apps)]
    [InlineData(AppPage.Tweaks, AppSection.Optimize)]
    [InlineData(AppPage.Services, AppSection.Optimize)]
    [InlineData(AppPage.Gaming, AppSection.Optimize)]
    [InlineData(AppPage.Memory, AppSection.Optimize)]
    [InlineData(AppPage.Health, AppSection.None)]
    [InlineData(AppPage.Home, AppSection.None)]
    [InlineData(AppPage.Subscriptions, AppSection.None)]
    public void PagesThatBelongTogetherAreTabsOfOneItem(AppPage page, AppSection section)
    {
        Assert.Equal(section, AppSections.Section(page));
    }

    [Fact]
    public void SixItemsRemainInTheMainList()
    {
        AppPage[] main = [.. Enum.GetValues<AppPage>().Where(page => page != AppPage.History && page != AppPage.Settings).Select(AppSections.NavigationItem).Distinct()];

        Assert.Equal([AppPage.Home, AppPage.Clean, AppPage.Apps, AppPage.Tweaks, AppPage.Vault, AppPage.Subscriptions], main);
    }
    #endregion
}
