using Bastion.Presentation.Enums;
using Bastion.Presentation.Services;

namespace Bastion.Tests.Install;

/// <summary>
/// bastion-tweaker: links (addition 3): only a page name from a fixed list is read, and
/// anything else, however it is built, opens Bastion at Home without an error and without
/// any other argument counting.
/// </summary>
public sealed class LaunchRequestTests
{
    #region Public Methods
    [Theory]
    [InlineData("bastion-tweaker:open", AppPage.Home)]
    [InlineData("bastion-tweaker:startup", AppPage.Startup)]
    [InlineData("bastion-tweaker://startup", AppPage.Startup)]
    [InlineData("bastion-tweaker://startup/", AppPage.Startup)]
    [InlineData("BASTION-TWEAKER:Settings", AppPage.Settings)]
    [InlineData("bastion-tweaker:vault", AppPage.Vault)]
    public void AKnownPageNameOpensThatPage(string link, AppPage page)
    {
        LaunchRequest request = LaunchRequest.Parse(["--link", link]);

        Assert.True(request.IsLink);
        Assert.Equal(page, request.Page);
    }

    [Fact]
    public void EveryPageHasAName()
    {
        foreach (AppPage page in Enum.GetValues<AppPage>())
            Assert.Contains(LaunchRequest.PageNames, name => LaunchRequest.ReadPage(LaunchRequest.Scheme + name) == page);
    }

    [Theory]
    [InlineData("")]
    [InlineData("bastion-tweaker:")]
    [InlineData("bastion-tweaker://")]
    [InlineData("bastion-tweaker:unknown")]
    [InlineData("bastion-tweaker:3")]
    [InlineData("bastion-tweaker:Home,Clean")]
    [InlineData("bastion-tweaker:startup?x=1")]
    [InlineData("bastion-tweaker:startup#top")]
    [InlineData("bastion-tweaker:startup/clean")]
    [InlineData("bastion-tweaker:..\\..\\Windows\\System32\\cmd.exe")]
    [InlineData("bastion-tweaker:C:\\Windows\\System32\\cmd.exe")]
    [InlineData("bastion-tweaker://%2e%2e/%2e%2e/evil")]
    [InlineData("bastion-tweaker:--sample-data")]
    [InlineData("bastion-tweaker:startup --sample-data")]
    [InlineData("bastion-tweaker:startup\" --sample-data \"")]
    [InlineData("bastion-tweaker:start\u0000up")]
    [InlineData("bastion-tweaker:st\u0430rtup")]
    [InlineData("bastion-tweaker:\u202Epukrats")]
    [InlineData("bastion-tweaker:startup\r\nclean")]
    [InlineData("bastion-tweaker:\\\\server\\share\\file")]
    [InlineData("bastion-tweaker:file:///C:/Windows/win.ini")]
    [InlineData("https://bastion-tweaker/startup")]
    [InlineData("startup")]
    [InlineData("C:\\Users\\alex\\evil.exe")]
    [InlineData("--sample-data")]
    public void AnythingElseOpensHomeWithoutAnError(string link)
    {
        LaunchRequest request = LaunchRequest.Parse(["--link", link]);

        Assert.True(request.IsLink);
        Assert.Null(request.Page);
    }

    [Fact]
    public void ALongLinkIsIgnored()
    {
        Assert.Null(LaunchRequest.Parse(["--link", LaunchRequest.Scheme + new string('a', 100_000)]).Page);
        Assert.Null(LaunchRequest.Parse(["--link", LaunchRequest.Scheme + "startup" + new string('/', 60)]).Page);
    }

    [Fact]
    public void ALinkThatBrokeOutOfItsQuotesCountsForNothing()
    {
        // "bastion-tweaker:startup" --sample-data: Windows split the link into two arguments.
        LaunchRequest split = LaunchRequest.Parse(["--link", "bastion-tweaker:startup", "--sample-data"]);
        LaunchRequest late = LaunchRequest.Parse(["--sample-data", "--link", "bastion-tweaker:startup"]);
        LaunchRequest alone = LaunchRequest.Parse(["--link"]);

        Assert.True(split.IsLink);
        Assert.Null(split.Page);
        Assert.True(late.IsLink);
        Assert.Null(late.Page);
        Assert.True(alone.IsLink);
        Assert.Null(alone.Page);
    }

    [Fact]
    public void WithoutALinkNothingIsRead()
    {
        LaunchRequest request = LaunchRequest.Parse(["--sample-data", "bastion-tweaker:startup"]);

        Assert.False(request.IsLink);
        Assert.Null(request.Page);
    }
    #endregion
}
