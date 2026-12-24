using System.Security.AccessControl;
using System.Security.Principal;
using System.Text.RegularExpressions;
using Bastion.Tests.Doubles;
using Bastion.Tests.Fixtures;
using Bastion.Windows.Security;

namespace Bastion.Tests.Windows;

/// <summary>
/// Rule 1: what an elevated run reads back lives in a folder only administrators and
/// SYSTEM can change, the folder is checked on every start, and Bastion refuses it when
/// anyone else could write to it.
/// </summary>
public sealed partial class TrustedStorageWorkflowTests
{
    #region Static Fields
    private static readonly SecurityIdentifier administrators = new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
    private static readonly SecurityIdentifier users = new SecurityIdentifier(WellKnownSidType.BuiltinUsersSid, null);
    private static readonly SecurityIdentifier creatorOwner = new SecurityIdentifier(WellKnownSidType.CreatorOwnerSid, null);
    private static readonly SecurityIdentifier guests = new SecurityIdentifier(WellKnownSidType.BuiltinGuestsSid, null);
    #endregion

    #region Public Methods
    [Fact]
    public void TheAccessListBastionCreatesLetsOnlyAdministratorsAndSystemWrite()
    {
        SkipUnlessElevated();
        using TemporaryFolder folder = new TemporaryFolder();

        DirectorySecurity security = CreateRealFolder(folder, "data", _ => { });

        Assert.Null(AdministratorsOnlyPolicy.FindProblem(security));
        Assert.True(security.AreAccessRulesProtected);
        Assert.Equal(administrators, security.GetOwner(typeof(SecurityIdentifier)));
        TrustedDataFolder.Verify(folder.PathOf("data"));
    }

    [Fact]
    public void AFolderUsersCanWriteToIsRefused()
    {
        SkipUnlessElevated();
        using TemporaryFolder folder = new TemporaryFolder();

        CreateRealFolder(folder, "data", security => security.AddAccessRule(new FileSystemAccessRule(users, FileSystemRights.Modify, AccessControlType.Allow)));

        TrustedStorageException exception = Assert.Throws<TrustedStorageException>(() => TrustedDataFolder.Verify(folder.PathOf("data")));
        Assert.Contains("can change it", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AFolderWhereUsersMayOnlyAddFilesIsRefused()
    {
        SkipUnlessElevated();
        using TemporaryFolder folder = new TemporaryFolder();

        CreateRealFolder(folder, "data", security => security.AddAccessRule(new FileSystemAccessRule(users, FileSystemRights.CreateFiles, AccessControlType.Allow)));

        Assert.Throws<TrustedStorageException>(() => TrustedDataFolder.Verify(folder.PathOf("data")));
    }

    [Fact]
    public void AnEntryThatOnlyAppliesToNewFilesStillCounts()
    {
        SkipUnlessElevated();
        using TemporaryFolder folder = new TemporaryFolder();

        CreateRealFolder(folder, "data", security => security.AddAccessRule(new FileSystemAccessRule(creatorOwner, FileSystemRights.FullControl, InheritanceFlags.ObjectInherit, PropagationFlags.InheritOnly, AccessControlType.Allow)));

        Assert.Throws<TrustedStorageException>(() => TrustedDataFolder.Verify(folder.PathOf("data")));
    }

    [Fact]
    public void AWriteEntryInheritedFromTheParentFolderIsRefused()
    {
        SkipUnlessElevated();
        using TemporaryFolder folder = new TemporaryFolder();
        const InheritanceFlags inheritance = InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit;
        CreateRealFolder(folder, "parent", security => security.AddAccessRule(new FileSystemAccessRule(users, FileSystemRights.Modify, inheritance, PropagationFlags.None, AccessControlType.Allow)));
        string child = folder.CreateFolder(@"parent\child");
        DirectoryInfo childFolder = new DirectoryInfo(child);
        DirectorySecurity owned = childFolder.GetAccessControl(AccessControlSections.Owner);
        owned.SetOwner(administrators);
        childFolder.SetAccessControl(owned);

        DirectorySecurity read = childFolder.GetAccessControl(AccessControlSections.Owner | AccessControlSections.Access);

        Assert.Contains(read.GetAccessRules(false, true, typeof(SecurityIdentifier)).OfType<FileSystemAccessRule>(), rule => users.Equals(rule.IdentityReference));
        Assert.Throws<TrustedStorageException>(() => TrustedDataFolder.Verify(child));
    }

    [Fact]
    public void AFolderOwnedByAnotherAccountIsRefused()
    {
        using TemporaryFolder folder = new TemporaryFolder();
        string own = folder.CreateFolder("data");
        SecurityIdentifier me = WindowsIdentity.GetCurrent().User!;
        DirectorySecurity read = new DirectoryInfo(own).GetAccessControl(AccessControlSections.Owner | AccessControlSections.Access);

        if (!me.Equals(read.GetOwner(typeof(SecurityIdentifier))))
            Assert.Skip("An elevated run creates folders owned by the Administrators group.");

        Assert.Contains("owned by", AdministratorsOnlyPolicy.FindProblem(read), StringComparison.Ordinal);
        Assert.Throws<TrustedStorageException>(() => TrustedDataFolder.Verify(own));
    }

    [Fact]
    public void ALinkIsRefusedWhereverItPoints()
    {
        using TemporaryFolder folder = new TemporaryFolder();
        string target = folder.CreateFolder("target");
        string link = folder.CreateJunction("linked", target);

        TrustedStorageException exception = Assert.Throws<TrustedStorageException>(() => TrustedDataFolder.Verify(link));

        Assert.Contains("link", exception.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ADenyEntryDoesNotMakeAFolderUntrusted()
    {
        SkipUnlessElevated();
        using TemporaryFolder folder = new TemporaryFolder();

        DirectorySecurity security = CreateRealFolder(folder, "data", security => security.AddAccessRule(new FileSystemAccessRule(guests, FileSystemRights.Write, AccessControlType.Deny)));

        Assert.Contains(security.GetAccessRules(true, true, typeof(SecurityIdentifier)).OfType<FileSystemAccessRule>(), rule => rule.AccessControlType == AccessControlType.Deny);
        TrustedDataFolder.Verify(folder.PathOf("data"));
    }

    [Fact]
    public void AnExistingFolderTheUserOwnsIsRefusedBeforeAnythingIsRead()
    {
        using TemporaryFolder folder = new TemporaryFolder();
        string root = folder.CreateFolder("Bastion Tweaker");
        folder.WriteText(@"Bastion Tweaker\settings\settings.json", "{}");
        TrustedDataFolder data = new TrustedDataFolder(root, null, new FixedElevationService(true));

        TrustedStorageException exception = Assert.Throws<TrustedStorageException>(() => data.GetFolder("settings"));

        Assert.Equal(root, exception.FolderPath);
    }

    [Fact]
    public void WithoutAdministratorRightsTheFolderIsNeverCreated()
    {
        using TemporaryFolder folder = new TemporaryFolder();
        string root = folder.PathOf("Bastion Tweaker");
        TrustedDataFolder data = new TrustedDataFolder(root, null, new FixedElevationService(false));

        string settings = data.GetFolder("settings");

        Assert.Equal(Path.Join(root, "settings"), settings);
        Assert.False(Directory.Exists(root));
    }

    [Fact]
    public void AFolderNameCannotLeaveTheDataFolder()
    {
        using TemporaryFolder folder = new TemporaryFolder();
        TrustedDataFolder data = new TrustedDataFolder(folder.PathOf("Bastion Tweaker"), null, new FixedElevationService(false));

        Assert.Throws<ArgumentException>(() => data.GetFolder(@"..\elsewhere"));
        Assert.Throws<ArgumentException>(() => data.GetFolder(@"journal\..\..\elsewhere"));
        Assert.Throws<ArgumentException>(() => data.GetFolder(@"C:\elsewhere"));
        Assert.Throws<ArgumentException>(() => data.GetFolder(@"journal\\startup"));
    }

    [Fact]
    public void AJournalFolderTwoLevelsDownIsHandedOutLikeAnyOther()
    {
        using TemporaryFolder folder = new TemporaryFolder();
        string root = folder.PathOf("Bastion Tweaker");
        TrustedDataFolder data = new TrustedDataFolder(root, null, new FixedElevationService(false));

        Assert.Equal(Path.Join(root, "journal", "startup"), data.GetFolder(@"journal\startup"));
        Assert.False(Directory.Exists(root));
    }

    [Fact]
    public void ElevatedTheFolderIsCreatedWithItsAccessListBeforeAnythingIsWritten()
    {
        if (!new ElevationService().IsProcessElevated())
            Assert.Skip("Creating an administrators-only folder needs an elevated test run.");

        using TemporaryFolder folder = new TemporaryFolder();
        string root = folder.PathOf("Bastion Tweaker");
        folder.WriteText(@"Bastion\journal\clean-1.json", "{\"id\":1}");
        TrustedDataFolder data = new TrustedDataFolder(root, folder.PathOf("Bastion"), new FixedElevationService(true));

        string journal = data.GetFolder("journal");
        string startup = data.GetFolder(@"journal\startup");

        Assert.Null(AdministratorsOnlyPolicy.FindProblem(new DirectoryInfo(root).GetAccessControl()));
        Assert.Null(AdministratorsOnlyPolicy.FindProblem(new DirectoryInfo(journal).GetAccessControl()));
        Assert.Null(AdministratorsOnlyPolicy.FindProblem(new DirectoryInfo(startup).GetAccessControl()));
        Assert.Equal("{\"id\":1}", File.ReadAllText(Path.Join(journal, "clean-1.json")));
        Assert.False(Directory.Exists(folder.PathOf(@"Bastion\journal")));
    }

    [Fact]
    public void OldDataIsMovedOnceAndNeverOverwritesNewerData()
    {
        using TemporaryFolder folder = new TemporaryFolder();
        string legacy = folder.CreateFolder("Bastion");
        folder.WriteText(@"Bastion\exclusions\exclusions.json", "old");
        folder.WriteText(@"Bastion\plans\plan-a.json", "plan");
        folder.WriteText(@"Trusted\exclusions\exclusions.json", "new");
        string outside = folder.CreateFolder("Outside");
        folder.WriteText(@"Outside\secret.txt", "secret");
        folder.CreateJunction(@"Bastion\linked", outside);
        List<string> verified = [];

        int copied = LegacyDataMigration.Move(legacy, folder.PathOf("Trusted"), verified.Add);

        Assert.Equal(1, copied);
        Assert.Equal("new", File.ReadAllText(folder.PathOf(@"Trusted\exclusions\exclusions.json")));
        Assert.Equal("plan", File.ReadAllText(folder.PathOf(@"Trusted\plans\plan-a.json")));
        Assert.False(Directory.Exists(folder.PathOf(@"Trusted\linked")));
        Assert.True(File.Exists(folder.PathOf(@"Outside\secret.txt")));
        Assert.False(Directory.Exists(folder.PathOf(@"Bastion\exclusions")));
        Assert.False(Directory.Exists(folder.PathOf(@"Bastion\plans")));
        Assert.Equal(2, verified.Count);
    }

    /// <summary>
    /// The move runs again whenever its marker is gone, as after the uninstaller removed the
    /// settings and history. It once took the whole folder, vault and subscriptions with it.
    /// </summary>
    [Fact]
    public void TheVaultSubscriptionsAndPersonalHistoryNeverMove()
    {
        using TemporaryFolder folder = new TemporaryFolder();
        string legacy = folder.CreateFolder("Bastion");
        folder.WriteText(@"Bastion\Vault\vault.bastion", "vault");
        folder.WriteText(@"Bastion\Vault\state.dat", "state");
        folder.WriteText(@"Bastion\Vault\backups\vault-1.bastion", "backup");
        folder.WriteText(@"Bastion\Vault\attachments\file.bin", "attachment");
        folder.WriteText(@"Bastion\Subscriptions\subscriptions.dat", "subscriptions");
        folder.WriteText(@"Bastion\History\history.dat", "history");
        folder.WriteText(@"Bastion\journal\clean-1.json", "{\"id\":1}");
        List<string> verified = [];

        int copied = LegacyDataMigration.Move(legacy, folder.PathOf("Trusted"), verified.Add);

        Assert.Equal(1, copied);
        Assert.Equal("vault", File.ReadAllText(folder.PathOf(@"Bastion\Vault\vault.bastion")));
        Assert.Equal("state", File.ReadAllText(folder.PathOf(@"Bastion\Vault\state.dat")));
        Assert.Equal("backup", File.ReadAllText(folder.PathOf(@"Bastion\Vault\backups\vault-1.bastion")));
        Assert.Equal("attachment", File.ReadAllText(folder.PathOf(@"Bastion\Vault\attachments\file.bin")));
        Assert.Equal("subscriptions", File.ReadAllText(folder.PathOf(@"Bastion\Subscriptions\subscriptions.dat")));
        Assert.Equal("history", File.ReadAllText(folder.PathOf(@"Bastion\History\history.dat")));
        Assert.False(Directory.Exists(folder.PathOf(@"Trusted\Vault")));
        Assert.False(Directory.Exists(folder.PathOf(@"Trusted\Subscriptions")));
        Assert.False(Directory.Exists(folder.PathOf(@"Trusted\History")));
        Assert.Equal("{\"id\":1}", File.ReadAllText(folder.PathOf(@"Trusted\journal\clean-1.json")));
        Assert.False(Directory.Exists(folder.PathOf(@"Bastion\journal")));
        Assert.True(Directory.Exists(legacy));
    }

    /// <summary>
    /// Every store that keeps a person's data in %LOCALAPPDATA%\Bastion is one the move
    /// leaves alone.
    /// </summary>
    [Fact]
    public void EveryPersonalFolderIsOneTheMoveLeavesAlone()
    {
        string root = ResourceFileStrings.FindRepositoryRoot();
        string separator = Path.DirectorySeparatorChar.ToString();
        List<string> used = [.. Directory.EnumerateFiles(Path.Join(root, "src"), "*.cs", SearchOption.AllDirectories)
            .Where(path => !path.Contains($"{separator}obj{separator}", StringComparison.Ordinal) && !path.Contains($"{separator}bin{separator}", StringComparison.Ordinal))
            .SelectMany(path => PersonalFolder().Matches(File.ReadAllText(path)).Select(match => match.Groups["name"].Value))
            .Distinct(StringComparer.Ordinal)];

        Assert.NotEmpty(used);
        Assert.All(used, name => Assert.Contains(name, LegacyDataMigration.PersonalFolderNames));
    }
    #endregion

    #region Private Methods
    /// <summary>
    /// Creates a real folder with Bastion's access list plus the given change, then reads
    /// the owner and access list back from the disk, as the app does.
    /// </summary>
    private static DirectorySecurity CreateRealFolder(TemporaryFolder folder, string name, Action<DirectorySecurity> change)
    {
        DirectorySecurity wanted = AdministratorsOnlyPolicy.CreateSecurity();
        change(wanted);
        DirectoryInfo directory = new DirectoryInfo(folder.PathOf(name));
        directory.Create(wanted);
        return directory.GetAccessControl(AccessControlSections.Owner | AccessControlSections.Access);
    }

    private static void SkipUnlessElevated()
    {
        if (!new ElevationService().IsProcessElevated())
            Assert.Skip("Giving a folder to the Administrators group needs an elevated test run; CI and the end-to-end machine run it.");
    }
    #endregion

    #region Static Methods
    [GeneratedRegex(@"KnownFolders\.LocalAppData\), ""Bastion"", ""(?<name>[^""]+)""", RegexOptions.None, 1000)]
    private static partial Regex PersonalFolder();
    #endregion
}
