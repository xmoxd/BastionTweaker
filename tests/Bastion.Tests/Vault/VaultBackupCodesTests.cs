using Bastion.Vault.Enums;
using Bastion.Vault.Format;
using Bastion.Vault.Model;
using Bastion.Vault.Services;

namespace Bastion.Tests.Vault;

/// <summary>
/// Backup codes in the vault: reading them from pasted text and saved files, keeping each
/// one with the date it was used, replacing a set while keeping the old one, and items
/// without codes staying readable by earlier versions.
/// </summary>
public sealed class VaultBackupCodesTests : IDisposable
{
    #region Fields
    private readonly VaultFixture vault = new VaultFixture();
    #endregion

    #region Public Methods
    [Fact]
    public void CodesAreReadOnePerLineAndPerWideGroup()
    {
        string pasted = "4f9k-2m7q  h3xp-81vd\nq7rt-55ke\th2zb-9wqa\r\nc8nd-4tfy\n\n  x6ua-3hjp  ";

        Assert.Equal(["4f9k-2m7q", "h3xp-81vd", "q7rt-55ke", "h2zb-9wqa", "c8nd-4tfy", "x6ua-3hjp"], VaultBackupCodes.Parse(pasted));
    }

    /// <summary>
    /// The WinUI text box ends each line with a lone carriage return, both for pasted codes
    /// and for a file's text shown in it.
    /// </summary>
    [Fact]
    public void CodesSplitByCarriageReturnsAloneAreRead()
    {
        string pasted = "4f9k-2m7q\rh3xp-81vd\rq7rt-55ke\r";

        Assert.Equal(["4f9k-2m7q", "h3xp-81vd", "q7rt-55ke"], VaultBackupCodes.Parse(pasted));
    }

    [Fact]
    public void ASavedFileKeepsCodesWithASpaceAndSkipsItsWords()
    {
        string saved = "SAMPLE BACKUP CODES\nKeep these codes somewhere safe but accessible.\n\n1. 4412 8735    5. 2265 4519\n2. 7830 1146    6. 9921 0473\n\n* You can only use each backup code once.\nGenerated on 3 Nov 2026 for alex@contoso.example\n4412 8735";

        Assert.Equal(["4412 8735", "2265 4519", "7830 1146", "9921 0473"], VaultBackupCodes.Parse(saved));
    }

    [Fact]
    public void AtMostAHundredCodesAreRead()
    {
        string many = string.Join("\n", Enumerable.Range(1000, 150).Select(number => "code-" + number));

        Assert.Equal(VaultBackupCodes.MaximumCount, VaultBackupCodes.Parse(many).Count);
    }

    [Theory]
    [InlineData(2, 10, true)]
    [InlineData(3, 10, false)]
    [InlineData(3, 16, true)]
    [InlineData(0, 1, true)]
    [InlineData(0, 0, false)]
    public void FewCodesLeftIsTwoOrAFifth(int left, int total, bool low)
    {
        Assert.Equal(low, VaultBackupCodes.IsLow(left, total));
    }

    [Fact]
    public void CodesAndTheirUsedDatesAreKeptWhenTheVaultOpensAgain()
    {
        vault.Create();
        VaultIndexEntry entry = vault.AddPassword("GitHub", "alex", "Sample-Pass-1180");
        DateTimeOffset used = vault.Time.GetUtcNow();

        using (VaultItem item = vault.Store.Open(entry.Id))
        {
            VaultBackupCodes.Replace(item, ["4f9k-2m7q", "h3xp-81vd", "q7rt-55ke"], used);
            item.Fields.Single(field => field.Value.Reveal() == "h3xp-81vd").UsedAt = used;
            vault.Store.Save(item);
        }

        using VaultStore reopened = vault.Reopen();
        reopened.Unlock(VaultFixture.Password);
        using VaultItem read = reopened.Open(entry.Id);
        List<VaultField> codes = VaultBackupCodes.Codes(read);

        Assert.Equal(["4f9k-2m7q", "h3xp-81vd", "q7rt-55ke"], codes.Select(field => field.Value.Reveal()));
        Assert.All(codes, field => Assert.Equal(VaultFieldKind.BackupCode, field.Kind));
        Assert.Equal([null, used, null], codes.Select(field => field.UsedAt));
        Assert.Equal(2, VaultBackupCodes.Left(read));
        Assert.Equal("Sample-Pass-1180", read.Field(VaultFieldNames.Password)!.Value.Reveal());
    }

    [Fact]
    public void ReplacingCodesKeepsTheOldSetInTheHistory()
    {
        DateTimeOffset now = vault.Time.GetUtcNow();
        using VaultItem item = new VaultItem { Id = Guid.NewGuid(), Type = VaultItemType.Password, Title = "GitHub" };
        VaultBackupCodes.Replace(item, ["4f9k-2m7q", "h3xp-81vd"], now);

        VaultBackupCodes.Replace(item, ["c8nd-4tfy", "x6ua-3hjp", "p1ve-7rcm"], now.AddDays(30));

        Assert.Equal(["c8nd-4tfy", "x6ua-3hjp", "p1ve-7rcm"], VaultBackupCodes.Codes(item).Select(field => field.Value.Reveal()));
        Assert.Equal(["backupCode1", "backupCode2", "backupCode3"], VaultBackupCodes.Codes(item).Select(field => field.Name));
        VaultHistoryEntry earlier = Assert.Single(item.History);
        Assert.Equal((VaultFieldNames.BackupCodes, "4f9k-2m7q\nh3xp-81vd", now.AddDays(30)), (earlier.FieldName, earlier.Value.Reveal(), earlier.ChangedAt));
    }

    [Fact]
    public void AnItemWithoutCodesIsStillWrittenInTheFormatEarlierVersionsRead()
    {
        using VaultItem plain = new VaultItem { Id = Guid.NewGuid(), Type = VaultItemType.Password, Title = "Contoso" };
        using VaultItem withCodes = new VaultItem { Id = Guid.NewGuid(), Type = VaultItemType.Password, Title = "GitHub" };
        VaultBackupCodes.Replace(withCodes, ["4f9k-2m7q"], vault.Time.GetUtcNow());

        Assert.Equal(2, Written(plain)[0]);
        Assert.Equal(3, Written(withCodes)[0]);
    }

    [Fact]
    public void AUsedDateForAFieldThatIsNotThereIsRefused()
    {
        using VaultItem item = new VaultItem { Id = Guid.NewGuid(), Type = VaultItemType.Password, Title = "GitHub" };
        VaultBackupCodes.Replace(item, ["4f9k-2m7q"], vault.Time.GetUtcNow());
        item.Fields[0].UsedAt = vault.Time.GetUtcNow();
        byte[] bytes = Written(item);

        // The last ten bytes are the used date's field number and time; point it past the end.
        bytes[^10] = 7;

        Assert.Throws<VaultFormatException>(() => ItemCodec.Read(item.Id, bytes));
    }

    public void Dispose()
    {
        vault.Dispose();
    }
    #endregion

    #region Static Methods
    private static byte[] Written(VaultItem item)
    {
        ByteWriter writer = new ByteWriter(256);
        ItemCodec.Write(item, writer);
        return writer.ToArray();
    }
    #endregion
}
