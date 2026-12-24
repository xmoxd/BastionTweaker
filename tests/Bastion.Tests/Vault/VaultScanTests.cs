using System.Reflection;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using Bastion.Tests.Doubles;
using Bastion.Vault.Crypto;
using Bastion.Vault.Enums;
using Bastion.Vault.Interfaces;
using Bastion.Vault.Model;
using Bastion.Vault.Services;

namespace Bastion.Tests.Vault;

/// <summary>
/// The exposed-secret scan, Quick add's type guess, the certificate reader, the generators
/// and the calibration. The token-shaped values are made while the test runs so the
/// repository itself holds nothing a secret scanner would report.
/// </summary>
public sealed class VaultScanTests
{
    #region Constants
    private const string Root = @"C:\Users\alex\Documents";
    #endregion

    #region Public Methods
    [Fact]
    public void TheScanReportsKeyFilesAndTokenFilesByTypeAndPathOnly()
    {
        string token = FakeGitHubToken();
        FakeScanSource source = new FakeScanSource();
        source.Add(@"C:\Users\alex\Documents\deploy.pfx", "binary");
        source.Add(@"C:\Users\alex\Documents\server.KEY", "binary");
        source.Add(@"C:\Users\alex\Documents\project\.env", $"GITHUB_TOKEN={token}\n");
        source.Add(@"C:\Users\alex\Documents\notes.txt", "-----BEGIN OPENSSH PRIVATE KEY-----\nAAAA\n");
        source.Add(@"C:\Users\alex\Documents\shopping.txt", "milk, eggs, bread");
        source.Add(@"C:\Users\alex\Documents\photo.jpg", token);

        List<ExposedSecretFinding> findings = new ExposedSecretScanner(source).Scan([Root], new HashSet<string>(), null, TestContext.Current.CancellationToken);

        Assert.Equal(4, findings.Count);
        Assert.Contains(findings, finding => finding.Path.EndsWith("deploy.pfx", StringComparison.Ordinal) && finding.Kind == ExposedSecretKind.KeyOrCertificateFile);
        Assert.Contains(findings, finding => finding.Path.EndsWith("server.KEY", StringComparison.Ordinal) && finding.Kind == ExposedSecretKind.KeyOrCertificateFile);
        Assert.Contains(findings, finding => finding.Path.EndsWith(".env", StringComparison.Ordinal) && finding.Kind == ExposedSecretKind.Token && finding.TokenKind == "GitHub token");
        Assert.Contains(findings, finding => finding.Path.EndsWith("notes.txt", StringComparison.Ordinal) && finding.Kind == ExposedSecretKind.PrivateKeyInText);
        Assert.All(findings, finding => Assert.DoesNotContain(token, finding.ToString(), StringComparison.Ordinal));
        Assert.All(findings, finding => Assert.Equal(Root, finding.Root));
        Assert.DoesNotContain(@"C:\Users\alex\Documents\photo.jpg", source.Read);
    }

    [Fact]
    public void AnIgnoredFindingIsNotReportedAgain()
    {
        FakeScanSource source = new FakeScanSource();
        source.Add(@"C:\Users\alex\Documents\old.pem", "binary");
        source.Add(@"C:\Users\alex\Documents\new.pem", "binary");

        List<ExposedSecretFinding> findings = new ExposedSecretScanner(source).Scan([Root], new HashSet<string>([@"C:\Users\alex\Documents\old.pem"]), null, TestContext.Current.CancellationToken);

        ExposedSecretFinding finding = Assert.Single(findings);
        Assert.EndsWith("new.pem", finding.Path, StringComparison.Ordinal);
    }

    [Theory]
    [MemberData(nameof(TokenSamples))]
    public void EachTokenFormatIsRecognised(string kind, string sample)
    {
        Assert.Equal(kind, SecretPatterns.FindTokenKind($"export KEY={sample}"));
        Assert.Equal(VaultItemType.AccessToken, SecretPatterns.Suggest(sample));
    }

    [Theory]
    [InlineData("hunter2-but-longer", VaultItemType.Password)]
    [InlineData("Meeting notes\nSecond line", VaultItemType.SecureNote)]
    [InlineData("a sentence with spaces in it", VaultItemType.SecureNote)]
    [InlineData("-----BEGIN CERTIFICATE-----\nMIIB\n-----END CERTIFICATE-----", VaultItemType.Certificate)]
    [InlineData("-----BEGIN RSA PRIVATE KEY-----\nMIIB\n-----END RSA PRIVATE KEY-----", VaultItemType.Certificate)]
    public void QuickAddSuggestsATypeForPastedText(string text, VaultItemType expected)
    {
        Assert.Equal(expected, SecretPatterns.Suggest(text));
    }

    [Theory]
    [InlineData("ordinary text with nothing in it")]
    [InlineData("ghp_short")]
    [InlineData("AKIA lowercase follows")]
    public void OrdinaryTextIsNotTakenForAToken(string text)
    {
        Assert.Null(SecretPatterns.FindTokenKind(text));
    }

    [Fact]
    public void ACertificateIsReadWithoutPuttingAnythingInTheWindowsStore()
    {
        using RSA key = RSA.Create(2048);
        CertificateRequest request = new CertificateRequest("CN=Bastion Test Signing", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        DateTimeOffset notAfter = new DateTimeOffset(2027, 1, 15, 0, 0, 0, TimeSpan.Zero);
        using X509Certificate2 certificate = request.CreateSelfSigned(notAfter.AddYears(-1), notAfter);
        byte[] pfx = certificate.Export(X509ContentType.Pfx, "pfx password");
        string pem = certificate.ExportCertificatePem();
        int before = CountStoreCertificates();

        CertificateDetails fromPfx = CertificateInspector.Inspect(pfx, "signing.pfx", "pfx password");
        CertificateDetails locked = CertificateInspector.Inspect(pfx, "signing.pfx", "wrong");
        CertificateDetails fromPem = CertificateInspector.Inspect(Encoding.UTF8.GetBytes(pem), "signing.pem", null);
        CertificateDetails fromDer = CertificateInspector.Inspect(certificate.RawData, "signing.cer", null);

        Assert.Equal(before, CountStoreCertificates());
        Assert.Equal("CN=Bastion Test Signing", fromPfx.Subject);
        Assert.Equal(fromPfx.Subject, fromPfx.Issuer);
        Assert.Equal(notAfter, fromPfx.NotAfter);
        Assert.Equal(certificate.Thumbprint, fromPfx.Thumbprint);
        Assert.True(fromPfx.HasPrivateKey);
        Assert.True(locked.NeedsPassword);
        Assert.Equal(CertificateFileKind.NotRecognised, locked.Kind);
        Assert.Equal(certificate.Thumbprint, fromPem.Thumbprint);
        Assert.False(fromPem.HasPrivateKey);
        Assert.Equal(certificate.Thumbprint, fromDer.Thumbprint);
    }

    [Fact]
    public void AKeyFileWithoutACertificateIsReportedAsAKey()
    {
        using RSA key = RSA.Create(2048);

        CertificateDetails details = CertificateInspector.Inspect(Encoding.UTF8.GetBytes(key.ExportRSAPrivateKeyPem()), "server.key", null);

        Assert.Equal(CertificateFileKind.PrivateKey, details.Kind);
        Assert.True(details.HasPrivateKey);
    }

    [Fact]
    public void GeneratedPasswordsUseEveryChosenGroupAndNeverRepeat()
    {
        HashSet<string> seen = [];

        for (int round = 0; round < 200; round++)
        {
            string password = SecretGenerator.Password(20, true, true, true);
            Assert.Equal(20, password.Length);
            Assert.Contains(password, char.IsAsciiLetterLower);
            Assert.Contains(password, char.IsAsciiLetterUpper);
            Assert.Contains(password, char.IsAsciiDigit);
            Assert.Contains(password, character => !char.IsAsciiLetterOrDigit(character));
            Assert.True(seen.Add(password));
        }

        Assert.Equal(SecretGenerator.MinimumLength, SecretGenerator.Password(3, false, false, false).Length);
        Assert.All(SecretGenerator.Password(40, false, false, false), character => Assert.True(char.IsAsciiLetterLower(character)));
        Assert.StartsWith("tok_", SecretGenerator.Token(32, "tok_"), StringComparison.Ordinal);
        Assert.Equal(36, SecretGenerator.Token(32, "tok_").Length);
    }

    [Theory]
    [InlineData("short", PasswordStrength.TooShort)]
    [InlineData("elevenchars", PasswordStrength.TooShort)]
    [InlineData("passwordpassword", PasswordStrength.Weak)]
    [InlineData("aaaaaaaaaaaaaaaa", PasswordStrength.Weak)]
    [InlineData("correct horse battery staple", PasswordStrength.Strong)]
    public void TheStrengthMeterRefusesShortPasswordsAndRatesTheRest(string password, PasswordStrength expected)
    {
        Assert.Equal(expected, PasswordStrengthMeter.Measure(password));
    }

    [Fact]
    public void CalibrationRaisesMemoryFirstThenPassesAndNeverGoesBelowTheFloor()
    {
        // A machine where each mebibyte-pass costs a fixed time.
        static TimeSpan Measure(KdfParameters parameters, double microsecondsPerMiBPass)
        {
            return TimeSpan.FromMicroseconds(parameters.MemoryKiB / 1024.0 * parameters.Passes * microsecondsPerMiBPass);
        }

        KdfParameters slow = KdfCalibrator.Calibrate(parameters => Measure(parameters, 10_000), TimeSpan.FromMilliseconds(500));
        KdfParameters fast = KdfCalibrator.Calibrate(parameters => Measure(parameters, 100), TimeSpan.FromMilliseconds(500));
        KdfParameters instant = KdfCalibrator.Calibrate(parameters => TimeSpan.Zero, TimeSpan.FromMilliseconds(500));

        Assert.Equal(KdfParameters.Minimum, slow);
        Assert.Equal(512u * 1024, fast.MemoryKiB);
        Assert.InRange(Measure(fast, 100).TotalMilliseconds, 300, 700);
        Assert.True(instant.MemoryKiB >= KdfParameters.Minimum.MemoryKiB && instant.Passes >= KdfParameters.Minimum.Passes);
        Assert.True(KdfParameters.Minimum.MemoryKiB >= 64 * 1024 && KdfParameters.Minimum.Passes >= 3);
    }

    [Fact]
    public void TheVaultAndItsCryptographyLibraryHaveNoWayToReachTheNetwork()
    {
        Assembly[] assemblies = [typeof(VaultStore).Assembly, typeof(NSec.Cryptography.Key).Assembly];

        foreach (Assembly assembly in assemblies)
        {
            string[] references = [.. assembly.GetReferencedAssemblies().Select(reference => reference.Name ?? string.Empty)];
            Assert.DoesNotContain(references, name => name.StartsWith("System.Net", StringComparison.Ordinal));
            Assert.DoesNotContain(references, name => name.StartsWith("System.Web", StringComparison.Ordinal));
        }
    }

    [Fact]
    public async Task MoveToVaultSavesTheFileBeforeDeletingTheOriginalAsync()
    {
        using VaultFixture vault = new VaultFixture();
        vault.Create();
        string token = FakeGitHubToken();
        FakeScanSource source = new FakeScanSource();
        string path = @"C:\Users\alex\Documents\project\.env";
        source.Add(path, $"GITHUB_TOKEN={token}\n");
        ExposedSecretFinding finding = new ExposedSecretFinding(path, Root, ExposedSecretKind.Token, "GitHub token", 50);

        MoveToVaultResult result = await new ExposedSecretMover(vault.Store, source, vault.Time).MoveAsync(finding, TestContext.Current.CancellationToken);

        Assert.Null(result.DeleteProblem);
        Assert.True(result.RegenerateAdvised);
        Assert.False(source.Has(path));
        Assert.Equal(".env", result.Entry.Title);
        Assert.Contains(ExposedSecretMover.MovedTag, result.Entry.Tags);
        using VaultItem item = vault.Store.Open(result.Entry.Id);
        MemoryStream back = new MemoryStream();
        await vault.Store.ReadAttachmentAsync(Assert.Single(item.Attachments).Id, back, TestContext.Current.CancellationToken);
        Assert.Contains(token, Encoding.UTF8.GetString(back.ToArray()), StringComparison.Ordinal);
        Assert.False(vault.Storage.Vault.AsSpan().IndexOf(Encoding.UTF8.GetBytes(token)) >= 0);
    }

    [Fact]
    public async Task AFileThatCannotBeReadStaysWhereItIsAndNothingIsAddedAsync()
    {
        using VaultFixture vault = new VaultFixture();
        vault.Create();
        FakeScanSource source = new FakeScanSource { FailOpen = true };
        string path = @"C:\Users\alex\Documents\deploy.pem";
        source.Add(path, "binary");

        await Assert.ThrowsAsync<IOException>(() => new ExposedSecretMover(vault.Store, source, vault.Time).MoveAsync(new ExposedSecretFinding(path, Root, ExposedSecretKind.KeyOrCertificateFile, string.Empty, 6), TestContext.Current.CancellationToken));

        Assert.True(source.Has(path));
        Assert.Empty(vault.Store.Session!.Entries);
    }

    [Fact]
    public async Task WhenTheOriginalCannotBeDeletedTheItemIsKeptAndTheReasonGivenAsync()
    {
        using VaultFixture vault = new VaultFixture();
        vault.Create();
        FakeScanSource source = new FakeScanSource { DeleteProblem = "Locked by another program." };
        string path = @"C:\Users\alex\Desktop\server.key";
        source.Add(path, "-----BEGIN PRIVATE KEY-----");

        MoveToVaultResult result = await new ExposedSecretMover(vault.Store, source, vault.Time).MoveAsync(new ExposedSecretFinding(path, @"C:\Users\alex\Desktop", ExposedSecretKind.KeyOrCertificateFile, string.Empty, 27), TestContext.Current.CancellationToken);

        Assert.Equal("Locked by another program.", result.DeleteProblem);
        Assert.False(result.RegenerateAdvised);
        Assert.Equal(VaultItemType.Certificate, result.Entry.Type);
        Assert.Single(vault.Store.Session!.Entries);
    }
    #endregion

    #region Static Methods
    public static TheoryData<string, string> TokenSamples()
    {
        string letters = new string('a', 20) + new string('B', 20);
        return new TheoryData<string, string>
        {
            { "GitHub token", FakeGitHubToken() },
            { "GitLab token", "glpat" + "-" + letters[..20] },
            { "AWS access key", "AK" + "IA" + new string('X', 16) },
            { "Slack token", "xo" + "xb-" + letters[..12] },
            { "Stripe key", "sk" + "_test_" + letters[..24] },
            { "Google API key", "AI" + "za" + new string('Q', 35) },
            { "OpenAI or Anthropic key", "sk" + "-ant-" + letters[..30] },
            { "npm token", "np" + "m_" + letters[..36] },
            { "JSON web token", "ey" + "J" + letters[..12] + ".eyJ" + letters[..12] + "." + letters[..12] }
        };
    }

    private static string FakeGitHubToken()
    {
        return "gh" + "p_" + new string('F', 18) + new string('k', 18);
    }

    private static int CountStoreCertificates()
    {
        using X509Store store = new X509Store(StoreName.My, StoreLocation.CurrentUser);
        store.Open(OpenFlags.ReadOnly | OpenFlags.OpenExistingOnly);
        return store.Certificates.Count;
    }
    #endregion
}
