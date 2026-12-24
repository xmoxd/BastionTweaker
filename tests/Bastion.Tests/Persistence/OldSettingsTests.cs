using Bastion.Core.Models;
using Bastion.Tests.Doubles;
using Bastion.Tests.Fixtures;
using Bastion.Windows.Settings;

namespace Bastion.Tests.Persistence;

public sealed class OldSettingsTests : IDisposable
{
    #region Fields
    private readonly TemporaryFolder folder = new TemporaryFolder();
    #endregion

    #region Public Methods
    [Fact]
    public void SettingsWrittenBeforeGameSessionsLoadWithEveryDefault()
    {
        folder.WriteText(@"settings\app.json", "{ \"buildFolders\": [], \"theme\": \"system\" }");
        SettingsStore store = new SettingsStore(new FixedAppDataFolder(folder.Root), TestResets.SetAside());

        AppSettings settings = store.Load();

        Assert.NotNull(settings.Gaming);
        Assert.True(settings.Gaming.HoldBackPrograms);
        Assert.NotNull(settings.Gaming.AddedGames);
    }
    #endregion

    #region Interface Implementations
    void IDisposable.Dispose()
    {
        ((IDisposable)folder).Dispose();
    }
    #endregion
}
