using System.Globalization;
using Bastion.Core.Enums;
using Bastion.Core.Models;
using Bastion.Core.Services;
using Bastion.Presentation.Constants;
using Bastion.Presentation.Enums;
using Bastion.Presentation.Services;
using Bastion.Presentation.ViewModels;
using Bastion.Tests.Doubles;
using Bastion.Tests.Fixtures;
using Bastion.Windows.Diagnostics;

namespace Bastion.Tests.Diagnostics;

/// <summary>
/// What Bastion keeps and shows after something went wrong: crash records with no personal
/// folder or secret in them, optional parts that fail on their own, and the notices at the
/// top of the window with their Copy details button.
/// </summary>
public sealed class CrashNoticeTests : IDisposable
{
    #region Fields
    private readonly string root = Path.Join(Path.GetTempPath(), "bastion-crash-" + Guid.NewGuid().ToString("N"));
    private readonly ResourceFileStrings strings = new ResourceFileStrings();
    #endregion

    public CrashNoticeTests()
    {
        Directory.CreateDirectory(root);
    }

    #region Public Methods
    [Fact]
    public void AProfileFolderBecomesAPlaceholder()
    {
        string scrubbed = CrashTextScrubber.Scrub(@"Could not open C:\Users\alex\Documents\notes.txt or \\?\D:\Users\alex\AppData\x.dat");

        Assert.DoesNotContain("alex", scrubbed, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(@"%USERPROFILE%\Documents\notes.txt", scrubbed, StringComparison.Ordinal);
        Assert.Contains(@"%USERPROFILE%\AppData\x.dat", scrubbed, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(@"   at Bastion.App.App.OnLaunched() in D:\a\BastionTweaker\BastionTweaker\src\Bastion.App\App.xaml.cs:line 203")]
    [InlineData(@"   at Bastion.App.App.OnLaunched() in C:\Users\alex\source\repos\BastionTweaker\src\Bastion.App\App.xaml.cs:line 203")]
    public void ASourcePathKeepsOnlyItsPartInTheRepository(string line)
    {
        string scrubbed = CrashTextScrubber.Scrub(line);

        Assert.Equal(@"   at Bastion.App.App.OnLaunched() in src\Bastion.App\App.xaml.cs:line 203", scrubbed);
    }

    [Fact]
    public void EmailAddressesTokensAndKeysAreRemoved()
    {
        string token = "AK" + "IA" + new string('X', 16);
        string scrubbed = CrashTextScrubber.Scrub($"Sync for alex@contoso.com failed with {token}{Environment.NewLine}-----BEGIN RSA PRIVATE KEY-----");

        Assert.DoesNotContain("contoso.com", scrubbed, StringComparison.Ordinal);
        Assert.DoesNotContain(token, scrubbed, StringComparison.Ordinal);
        Assert.DoesNotContain("BEGIN RSA", scrubbed, StringComparison.Ordinal);
        Assert.Contains("[email address removed]", scrubbed, StringComparison.Ordinal);
        Assert.Contains("[AWS access key removed]", scrubbed, StringComparison.Ordinal);
        Assert.Contains("[private key removed]", scrubbed, StringComparison.Ordinal);
    }

    [Fact]
    public void ACrashIsTakenOnceAndKeptUnderItsTime()
    {
        DateTimeOffset at = new DateTimeOffset(2026, 12, 23, 9, 30, 0, TimeSpan.Zero);
        CrashReportFiles.WriteCrash(root, at, "0x80004003\nSystem.NullReferenceException");
        CrashReportFiles files = CreateFiles();

        CrashReport? report = files.TakeLast();

        Assert.NotNull(report);
        Assert.Equal(at, report.At);
        Assert.StartsWith("0x80004003", report.Details, StringComparison.Ordinal);
        Assert.False(File.Exists(Path.Join(root, CrashReportFiles.CrashFileName)));
        Assert.True(File.Exists(Path.Join(root, "crashes", "crash-20261223T093000Z.txt")));
        Assert.Null(files.TakeLast());
    }

    [Fact]
    public void TheCrashRecordOf050IsRead()
    {
        // 0.5.0 wrote the local time, the code and the exception, unscrubbed.
        File.WriteAllText(Path.Join(root, CrashReportFiles.CrashFileName), "2026-12-22T18:04:11.5120000+04:00\r\n0x80004003\r\nSystem.NullReferenceException: Object reference not set to an instance of an object.\r\n   at Bastion.Core.Services.GameSessionModeManager.StartForApp() in C:\\Users\\alex\\src\\Bastion.Core\\Services\\GameSessionModeManager.cs:line 61");

        CrashReport? report = CreateFiles().TakeLast();

        Assert.NotNull(report);
        Assert.Equal(new DateTimeOffset(2026, 12, 22, 18, 4, 11, 512, TimeSpan.FromHours(4)), report.At);
        Assert.Contains("NullReferenceException", report.Details, StringComparison.Ordinal);
    }

    [Fact]
    public void OnlyTheTenNewestCrashesAreKept()
    {
        CrashReportFiles files = CreateFiles();

        for (int minute = 0; minute < 12; minute++)
        {
            CrashReportFiles.WriteCrash(root, new DateTimeOffset(2026, 12, 23, 9, minute, 0, TimeSpan.Zero), "0x1");
            Assert.NotNull(files.TakeLast());
        }

        Assert.Equal(10, Directory.GetFiles(Path.Join(root, "crashes"), "crash-*.txt").Length);
    }

    [Fact]
    public void AProblemIsOneLineInProblemsFile()
    {
        CreateFiles().RecordProblem("GameSessions: failed\r\n   at somewhere");

        string[] lines = File.ReadAllLines(Path.Join(root, "crashes", "problems.txt"));

        string line = Assert.Single(lines);
        Assert.Contains("GameSessions: failed |    at somewhere", line, StringComparison.Ordinal);
    }

    [Fact]
    public void AnOptionalPartThatThrowsIsRecordedAndTheRestCarriesOn()
    {
        MemoryCrashReports reports = new MemoryCrashReports();
        OptionalFeatureRunner runner = new OptionalFeatureRunner(reports);
        int changes = 0;
        runner.Changed += (sender, e) => changes++;

        bool failed = runner.Run(OptionalFeature.GameSessions, () => throw new InvalidOperationException(@"C:\Users\alex\settings"));
        bool again = runner.Run(OptionalFeature.GameSessions, () => throw new InvalidOperationException("twice"));
        bool fine = runner.Run(OptionalFeature.TweakChecks, () => { });

        Assert.False(failed);
        Assert.False(again);
        Assert.True(fine);
        OptionalFeatureFailureAssert(runner, OptionalFeature.GameSessions);
        Assert.Equal(2, reports.Problems.Count);
        Assert.All(reports.Problems, problem => Assert.DoesNotContain("alex", problem, StringComparison.Ordinal));
        Assert.Equal(1, changes);
    }

    [Fact]
    public async Task AnOptionalPartThatFailsOffTheUiThreadIsRecordedAsync()
    {
        OptionalFeatureRunner runner = new OptionalFeatureRunner(new MemoryCrashReports());

        bool started = await runner.RunAsync(OptionalFeature.HealthSnapshots, () => throw new IOException("disk"), TestContext.Current.CancellationToken);

        Assert.False(started);
        OptionalFeatureFailureAssert(runner, OptionalFeature.HealthSnapshots);
    }

    [Fact]
    public void TheCrashNoticeComesFirstAndCopiesScrubbedDetails()
    {
        MemoryCrashReports reports = new MemoryCrashReports { Last = new CrashReport(new DateTimeOffset(2026, 12, 22, 18, 4, 0, TimeSpan.Zero), @"0x80004003 at C:\Users\alex\x.cs") };
        MemoryTextClipboard clipboard = new MemoryTextClipboard();
        DataResetLog resets = new DataResetLog(true);
        resets.Report(Reset(DataKind.Settings));
        StartupNoticesViewModel notices = CreateNotices(resets, reports, new OptionalFeatureRunner(reports), clipboard, new ImmediateUiDispatcher());

        notices.Start();

        Assert.Equal(2, notices.Notices.Count);
        StartupNoticeViewModel crash = notices.Notices[0];
        Assert.Equal(StartupNoticeKind.Crash, crash.Kind);
        Assert.True(crash.HasDetails);
        Assert.Equal(strings.GetString(StringKeys.NoticeCrashTitle), crash.Title);
        crash.CopyDetailsCommand.Execute(null);
        Assert.NotNull(clipboard.Text);
        Assert.DoesNotContain("alex", clipboard.Text, StringComparison.Ordinal);
        Assert.Contains("0x80004003", clipboard.Text, StringComparison.Ordinal);
    }

    [Fact]
    public void TheResetNoticeNamesEachPartOnceAndWhatItMeans()
    {
        DataResetLog resets = new DataResetLog(true);
        resets.Report(Reset(DataKind.TweakState));
        resets.Report(Reset(DataKind.StartupHistory));
        resets.Report(Reset(DataKind.ServiceHistory));
        resets.Report(Reset(DataKind.Exclusions));
        resets.Report(Reset(DataKind.VaultState));
        StartupNoticesViewModel notices = CreateNotices(resets);

        notices.Start();

        StartupNoticeViewModel notice = Assert.Single(notices.Notices);
        Assert.Equal(StartupNoticeKind.DataReset, notice.Kind);
        Assert.False(notice.HasDetails);
        string list = strings.GetString(StringKeys.DataTweakState) + ", " + strings.GetString(StringKeys.DataHistory) + strings.GetString(StringKeys.NoticeAnd) + strings.GetString(StringKeys.DataExclusions);
        Assert.StartsWith(string.Format(CultureInfo.CurrentCulture, strings.GetString(StringKeys.NoticeResetText), list), notice.Message, StringComparison.Ordinal);
        Assert.Contains(strings.GetString(StringKeys.NoticeResetTweaks), notice.Message, StringComparison.Ordinal);
        Assert.Contains(strings.GetString(StringKeys.NoticeResetCleaningOff), notice.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void TheVaultIsNeverListedAsReset()
    {
        DataResetLog resets = new DataResetLog(true);
        resets.Report(Reset(DataKind.VaultState));
        resets.Report(Reset(DataKind.VaultSettings));
        StartupNoticesViewModel notices = CreateNotices(resets);

        notices.Start();

        Assert.Empty(notices.Notices);
    }

    [Fact]
    public void AResetFoundLaterFromAnotherThreadWaitsForTheUiThread()
    {
        DataResetLog resets = new DataResetLog(true);
        ImmediateUiDispatcher dispatcher = new ImmediateUiDispatcher();
        MemoryCrashReports reports = new MemoryCrashReports();
        StartupNoticesViewModel notices = CreateNotices(resets, reports, new OptionalFeatureRunner(reports), new MemoryTextClipboard(), dispatcher);
        notices.Start();
        dispatcher.HasThreadAccess = false;

        resets.Report(Reset(DataKind.HealthSnapshots));

        Assert.Empty(notices.Notices);
        dispatcher.RunQueued();
        Assert.Contains(strings.GetString(StringKeys.DataHealthSnapshots), Assert.Single(notices.Notices).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AClosedResetNoticeComesBackOnlyForDataResetLater()
    {
        DataResetLog resets = new DataResetLog(true);
        resets.Report(Reset(DataKind.Settings));
        StartupNoticesViewModel notices = CreateNotices(resets);
        notices.Start();

        notices.Dismiss(notices.Notices[0]);
        resets.Report(Reset(DataKind.CleanPlan));

        StartupNoticeViewModel notice = Assert.Single(notices.Notices);
        Assert.DoesNotContain(strings.GetString(StringKeys.DataSettings), notice.Message, StringComparison.Ordinal);
        Assert.Contains(strings.GetString(StringKeys.DataCleanPlan), notice.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void APartThatDidNotStartIsShownOnceWithItsName()
    {
        MemoryCrashReports reports = new MemoryCrashReports();
        OptionalFeatureRunner runner = new OptionalFeatureRunner(reports);
        StartupNoticesViewModel notices = CreateNotices(new DataResetLog(true), reports, runner, new MemoryTextClipboard(), new ImmediateUiDispatcher());
        notices.Start();

        runner.Run(OptionalFeature.GameSessions, () => throw new InvalidOperationException());

        StartupNoticeViewModel notice = Assert.Single(notices.Notices);
        Assert.Equal(StartupNoticeKind.FeatureFailed, notice.Kind);
        Assert.Equal(string.Format(CultureInfo.CurrentCulture, strings.GetString(StringKeys.NoticeFeatureTitle), strings.GetString(StringKeys.FeatureGameSessions)), notice.Title);
        Assert.True(notice.HasDetails);

        notices.Dismiss(notice);
        runner.Run(OptionalFeature.HealthSnapshots, () => throw new IOException());

        Assert.Equal(StartupNoticeKind.FeatureFailed, Assert.Single(notices.Notices).Kind);
        Assert.NotEqual(notice.Key, notices.Notices[0].Key);
    }

    [Fact]
    public void NothingIsShownAfterAQuietStart()
    {
        StartupNoticesViewModel notices = CreateNotices(new DataResetLog(true));

        notices.Start();

        Assert.Empty(notices.Notices);
    }

    public void Dispose()
    {
        Directory.Delete(root, true);
    }
    #endregion

    #region Private Methods
    private CrashReportFiles CreateFiles()
    {
        return new CrashReportFiles(new FixedAppDataFolder(root), new FixedTimeProvider(new DateTimeOffset(2026, 12, 23, 10, 0, 0, TimeSpan.Zero)));
    }

    private StartupNoticesViewModel CreateNotices(DataResetLog resets)
    {
        MemoryCrashReports reports = new MemoryCrashReports();
        return CreateNotices(resets, reports, new OptionalFeatureRunner(reports), new MemoryTextClipboard(), new ImmediateUiDispatcher());
    }

    private StartupNoticesViewModel CreateNotices(DataResetLog resets, MemoryCrashReports reports, OptionalFeatureRunner runner, MemoryTextClipboard clipboard, ImmediateUiDispatcher dispatcher)
    {
        return new StartupNoticesViewModel(resets, reports, runner, strings, clipboard, dispatcher);
    }

    private static void OptionalFeatureFailureAssert(OptionalFeatureRunner runner, OptionalFeature feature)
    {
        Assert.Equal(feature, Assert.Single(runner.Failures).Feature);
    }

    private static DataReset Reset(DataKind kind)
    {
        return new DataReset { Kind = kind, FilePath = "data.json", SetAsidePath = "data.json.unreadable-20261223T100000Z" };
    }
    #endregion
}
