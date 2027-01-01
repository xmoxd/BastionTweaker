using Bastion.Core.Interfaces;
using Bastion.Core.Enums;
using Bastion.Core.Models;
using Bastion.Core.Services;
using Bastion.Presentation.Enums;
using Bastion.Presentation.Services;
using Bastion.Presentation.ViewModels;
using Bastion.Tests.Doubles;
using Bastion.Tests.Fixtures;
using Bastion.Vault.Crypto;
using Bastion.Vault.Enums;
using Bastion.Vault.Model;
using Bastion.Vault.Services;
using Bastion.Windows.Personal;
using Bastion.Windows.Settings;
using Bastion.Windows.Subscriptions;
using Bastion.Windows.Unlock;
using Bastion.Windows.UserFiles;

namespace Bastion.Tests.Subscriptions;

/// <summary>
/// The Subscriptions page as the user works it: adding one, a card number refused, paying,
/// skipping and cancelling, a price change, totals per currency and in a home currency,
/// the calendar and insights, CSV out and back in, a file that cannot be read, a charge
/// renewed across a month end, and the link to a vault item. Each step is checked in the
/// page and in what Bastion saved.
/// </summary>
public sealed class SubscriptionsPageTests : IDisposable
{
    #region Static Fields
    private static readonly DateOnly today = new DateOnly(2026, 12, 19);
    #endregion

    #region Fields
    private readonly TemporaryFolder folder = new TemporaryFolder();
    private readonly FixedTimeProvider time = new FixedTimeProvider(new DateTimeOffset(2026, 12, 19, 12, 0, 0, TimeSpan.Zero));
    private readonly MemoryVaultStorage vaultStorage = new MemoryVaultStorage();
    private readonly ScriptedFolderPicker picker = new ScriptedFolderPicker();
    private readonly ScriptedDialogService dialogs = new ScriptedDialogService();
    private readonly RecordingShellLauncher shell = new RecordingShellLauncher();
    private readonly MemoryTextClipboard clipboard = new MemoryTextClipboard();
    private readonly FixedHomeRegion region = new FixedHomeRegion();
    private readonly IDataResetLog resets = TestResets.SetAside();
    private readonly ProtectedSubscriptionStore store;
    private readonly ProtectedPersonalJournal journal;
    private readonly ReminderPublisher reminders;
    private readonly VaultStore vault;
    #endregion

    public SubscriptionsPageTests()
    {
        CurrentUserRights rights = new CurrentUserRights();
        store = new ProtectedSubscriptionStore(rights, resets, folder.PathOf(@"Local\Bastion\Subscriptions"));
        journal = new ProtectedPersonalJournal(rights, TestResets.SetAside(), folder.PathOf(@"Local\Bastion\History"));
        FixedAppDataFolder appData = new FixedAppDataFolder(folder.CreateFolder("ProgramData"));
        AutoScanManager autoScan = new AutoScanManager(new SettingsStore(appData, TestResets.SetAside()), new FakeAutoScanScheduler(), new FakeUnlockMachine(), new PendingDeleteStore(appData, TestResets.SetAside()));
        reminders = new ReminderPublisher(store, vaultStorage, autoScan, new ResourceFileStrings(), time);
        vault = new VaultStore(vaultStorage, time, () => KdfParameters.Minimum);
    }

    #region Public Methods
    [Fact]
    public async Task AddingTheFirstSubscriptionTotalsItAndPlansItsReminderAsync()
    {
        SubscriptionsViewModel page = Page();
        await page.LoadAsync();
        Assert.Equal(SubscriptionsScreen.Empty, page.Screen);

        page.AddCommand.Execute(null);
        SubscriptionEditorViewModel editor = page.Editor!;
        Assert.Equal("Add subscription", editor.Title);
        editor.Name = "Contoso Stream";
        editor.AmountText = "12.99";
        editor.Currency = "usd";
        editor.NextDue = new DateTimeOffset(2026, 12, 21, 0, 0, 0, TimeSpan.Zero);
        editor.Category = "Entertainment";
        editor.PaymentMethod = "Personal Visa";
        editor.RemindOneDay = true;
        await page.SaveEditorCommand.ExecuteAsync(null);

        Assert.Equal(SubscriptionsScreen.Overview, page.Screen);
        SubscriptionRowViewModel row = Assert.Single(page.Rows);
        Assert.Equal(("Contoso Stream", "Personal Visa", "12.99 USD", "Monthly", "21 Dec 2026", "in 2 days", false), (row.Name, row.PaymentText, row.AmountText, row.CycleText, row.DateText, row.DueText, row.ShowStatus));
        Assert.Equal(("12.99 USD", "155.88 USD", "1 renewal", "12.99 USD", "1"), (page.MonthlyText, page.YearlyText, page.DueSoonText, page.DueSoonDetail, page.ActiveText));
        Assert.Equal("1 subscription", page.CountText);

        Subscription saved = Assert.Single(store.Load(out _)!.Subscriptions);
        Assert.Equal(("USD", 21), (saved.Currency, saved.AnchorDay));
        Assert.Equal([3, 1], saved.Reminders);
        Assert.Contains(store.LoadReminders(), reminder => reminder.Title == "Contoso Stream renews tomorrow" && reminder.ShowOn == new DateOnly(2026, 12, 20));
        Assert.Contains(journal.ReadAll(), change => change.Area == PersonalArea.Subscription && change.Action == PersonalAction.Created && change.Subject == "Contoso Stream");
    }

    [Fact]
    public async Task AWholeCardNumberIsRefusedAsItIsTypedAndNothingIsSavedAsync()
    {
        Seed(Contoso());
        SubscriptionsViewModel page = await LoadedAsync();
        page.OpenSubscription(Contoso().Id);
        page.EditCommand.Execute(null);
        SubscriptionEditorViewModel editor = page.Editor!;
        Assert.Equal("Edit Contoso Stream", editor.Title);

        editor.PaymentMethod = "4111 " + "1111 " + "1111 " + "1111";

        Assert.True(editor.HasPaymentError);
        Assert.False(editor.CanSave);
        Assert.Equal("That looks like a full card number, so Bastion won’t keep it. Use a label such as “Personal Visa” or “Card ending 1111”.", editor.PaymentError);
        await page.SaveEditorCommand.ExecuteAsync(null);
        Assert.Equal(SubscriptionsScreen.Editor, page.Screen);
        Assert.Equal("Personal Visa", Assert.Single(store.Load(out _)!.Subscriptions).PaymentMethod);

        editor.PaymentMethod = "Card ending 1111";
        Assert.True(editor.CanSave);
    }

    [Fact]
    public async Task MarkingPaidSkippingAndCancellingAreRecordedInThePaymentHistoryAsync()
    {
        Seed(Contoso());
        SubscriptionsViewModel page = await LoadedAsync();
        page.OpenSubscription(Contoso().Id);
        Assert.Equal(("12.99 USD a month", "Next charge 21 Dec 2026 · in 2 days", "Active"), (page.Detail!.AmountLine, page.Detail.NextLine, page.Detail.StatusText));

        await page.MarkPaidCommand.ExecuteAsync(null);
        Assert.Equal("Marked as paid. The next charge is on 21 Jan 2027.", page.StatusMessage);
        await page.SkipCommand.ExecuteAsync(null);
        Assert.Equal("Next charge 21 Feb 2027 · in 64 days", page.Detail.NextLine);

        Assert.Equal([("21 Jan 2027", "Skipped", "—"), ("21 Dec 2026", "Paid", "12.99 USD")], page.Detail.Payments.Select(payment => (payment.DateText, payment.Text, payment.AmountText)));

        page.PrepareCancel();
        Assert.Equal("Cancel Contoso Stream?", page.CancelTitle);
        Assert.Equal("It stays in your list as Cancelled until 21 Feb 2027, the end of the period you’ve paid for. After that it moves to Expired and Bastion stops reminding you.", page.CancelText);
        Assert.Equal("This only updates Bastion. To stop the charges, cancel with Contoso Stream too.", page.CancelNote);
        await page.ConfirmCancelAsync();

        Subscription saved = Assert.Single(store.Load(out _)!.Subscriptions);
        Assert.Equal((SubscriptionStatus.Cancelled, new DateOnly(2027, 2, 21), false), (saved.Status, saved.NextDue, saved.RenewsAutomatically));
        Assert.Equal("Ends 21 Feb 2027 · in 64 days", page.Detail.NextLine);
        Assert.False(page.Detail.CanMarkPaid);
        Assert.Equal([PersonalAction.MarkedPaid, PersonalAction.Skipped, PersonalAction.Cancelled], journal.ReadAll().Select(change => change.Action).Order());

        page.OpenManagePageCommand.Execute(null);
        Assert.Equal(["https://contoso.example/account"], shell.WebPages);
    }

    [Fact]
    public async Task TheCurrencyAndCategoryBoxesShowTheSavedChoiceWhenEditingAsync()
    {
        Seed(Contoso(), Adatum());
        SubscriptionsViewModel page = await LoadedAsync();
        page.OpenSubscription(Contoso().Id);
        page.EditCommand.Execute(null);
        SubscriptionEditorViewModel editor = page.Editor!;

        Assert.Equal("USD", editor.CurrencyChoices[editor.CurrencyIndex]);
        Assert.Equal("Entertainment", editor.CategoryChoices[editor.CategoryIndex]);

        editor.CurrencyIndex = editor.CurrencyChoices.ToList().IndexOf("EUR");
        Assert.Equal("EUR", editor.Currency);
        editor.CurrencyIndex = -1;
        Assert.Equal("EUR", editor.Currency);
        editor.Currency = "XYZ";
        Assert.Equal(-1, editor.CurrencyIndex);

        page.PrepareHomeCurrency();
        Assert.Equal(page.HomeCurrency, page.HomeCurrencyChoices[page.HomeCurrencyIndex]);
        page.HomeCurrencyIndex = page.HomeCurrencyChoices.IndexOf("USD");
        Assert.Equal("USD", page.HomeCurrency);
    }

    [Fact]
    public async Task ChangingTheAmountShowsAPriceChangeAsync()
    {
        Seed(Contoso() with { Amount = 11.99m });
        SubscriptionsViewModel page = await LoadedAsync();
        page.OpenSubscription(Contoso().Id);
        page.EditCommand.Execute(null);
        page.Editor!.AmountText = "12.99";
        await page.SaveEditorCommand.ExecuteAsync(null);

        Assert.Equal(SubscriptionsScreen.Detail, page.Screen);
        Assert.Equal([("19 Dec 2026", "11.99 USD → 12.99 USD"), ("21 Mar 2025", "Started at 11.99 USD")], page.Detail!.PriceChanges.Select(change => (change.DateText, change.Text)));
        Assert.Contains(journal.ReadAll(), change => change.Action == PersonalAction.Changed && change.Subject == "Contoso Stream");
    }

    [Fact]
    public async Task TotalsArePerCurrencyAndInTheHomeCurrencyOnlyWithTypedRatesAsync()
    {
        Seed(Contoso(), Adatum(), Fabrikam() with { Status = SubscriptionStatus.Active, TrialEndsOn = null });
        SubscriptionsViewModel page = await LoadedAsync();

        Assert.Equal(("36.26 EUR", "and 12.99 USD"), (page.MonthlyText, page.MonthlyDetail));
        Assert.Equal("In EUR. Subscriptions in USD are left out until you choose a home currency and its rates.", page.CategoryNote);

        page.PrepareHomeCurrency();
        Assert.Equal("EUR", page.HomeCurrency);
        CurrencyRateViewModel rate = Assert.Single(page.Rates);
        Assert.Equal("1 USD =", rate.Label);
        page.HomeEnabled = true;
        rate.RateText = "nothing";
        Assert.False(await page.SaveHomeCurrencyAsync());
        Assert.True(page.HasHomeError);

        rate.RateText = "0.92";
        Assert.True(await page.SaveHomeCurrencyAsync());

        Assert.Equal(("48.21 EUR", "Includes 12.99 USD at 0.92"), (page.MonthlyText, page.MonthlyDetail));
        Assert.Equal("In EUR, using the rate you entered: 1 USD = 0.92 EUR.", page.CategoryNote);
        Assert.Equal([("News", "28.26 EUR"), ("Entertainment", "11.95 EUR"), ("Health and fitness", "8.00 EUR")], page.CategorySpend.Select(bar => (bar.Name, bar.AmountText)));
        Assert.Equal("48.21 EUR", page.CategoryTotal);
        SubscriptionBook saved = store.Load(out _)!;
        Assert.Equal(("EUR", 0.92m), (saved.HomeCurrency, saved.Rates["USD"]));
    }

    [Fact]
    public async Task TotalsAreInTheWindowsRegionsCurrencyWithItsFixedRateAsync()
    {
        region.Currency = "AED";
        Seed(Contoso(), Contoso() with { Id = new Guid("44444444-4444-4444-4444-444444444444"), Name = "Northwind Music", Amount = 29.00m, Currency = "AED", NextDue = new DateOnly(2026, 12, 23), AnchorDay = 23 });
        SubscriptionsViewModel page = await LoadedAsync();

        Assert.Equal(("76.71 AED", "Includes 12.99 USD at 3.6725"), (page.MonthlyText, page.MonthlyDetail));
        Assert.Equal(("2 renewals", "76.71 AED"), (page.DueSoonText, page.DueSoonDetail));

        page.PrepareHomeCurrency();
        Assert.Equal(("AED", true), (page.HomeCurrency, page.HomeEnabled));
        Assert.Equal("3.6725", Assert.Single(page.Rates).RateText);

        page.HomeEnabled = false;
        Assert.True(await page.SaveHomeCurrencyAsync());
        Assert.Equal(("29.00 AED", "and 12.99 USD"), (page.MonthlyText, page.MonthlyDetail));
        Assert.True(store.Load(out _)!.KeepCurrenciesApart);
    }

    [Fact]
    public async Task TheCalendarShowsATrialsFirstChargeAndTheTimelineNamesItAsync()
    {
        Seed(Contoso(), Fabrikam());
        SubscriptionsViewModel page = await LoadedAsync();

        Assert.Equal("December 2026", page.MonthTitle);
        Assert.Equal(35, page.CalendarDays.Count);
        Assert.Equal(new DateOnly(2026, 11, 30), page.CalendarDays[0].Date);
        Assert.True(page.CalendarDays.Single(day => day.Date == today).IsToday);
        CalendarDayViewModel trialDay = page.CalendarDays.Single(day => day.Date == new DateOnly(2026, 12, 24));
        Assert.True(Assert.Single(trialDay.Chips).IsFirstCharge);

        page.SelectDayCommand.Execute(trialDay);
        Assert.Equal("Thursday 24 December", page.SelectedDayTitle);
        CalendarChargeViewModel charge = Assert.Single(page.DayCharges);
        Assert.Equal(("Free trial ends. First charge 24.00 EUR, then every 3 months.", "PayPal · renews automatically"), (charge.Description, charge.Detail));
        Assert.Equal("Nothing else is due this day.", page.DayEmptyText);

        page.NextMonthCommand.Execute(null);
        page.NextMonthCommand.Execute(null);
        page.NextMonthCommand.Execute(null);
        Assert.Equal("March 2027", page.MonthTitle);
        Assert.Equal(ChargeKind.Renewal, page.CalendarDays.Single(day => day.Date == new DateOnly(2027, 3, 24)).Chips.Single().Kind);

        Assert.Equal([("21 Dec", "Contoso Stream", "12.99 USD"), ("24 Dec", "Fabrikam Fitness, first charge", "24.00 EUR")], page.Timeline.Select(entry => (entry.DateText, entry.Name, entry.AmountText)));
        Assert.Equal("24.00 EUR · 12.99 USD", page.NextThirtyTotal);
        Assert.Equal([("Contoso Stream · 12.99 USD", "in 2 days", false), ("Fabrikam Fitness trial ends", "in 5 days", true)], (await page.DueSoonAsync()).Select(entry => (entry.Title, entry.When, entry.IsTrial)));
    }

    [Fact]
    public async Task PaymentsListEachPeriodWithEarlierChargesWorkedOutFromTheStartDateAsync()
    {
        Seed(Contoso());
        SubscriptionsViewModel page = await LoadedAsync();
        page.ViewIndex = 2;

        Assert.Equal((true, false), (page.IsPaymentsView, page.ShowsSummary));
        Assert.Equal([("Today", "0.00 USD", "No payments"), ("Last 7 days", "0.00 USD", "No payments"), ("Last 30 days", "12.99 USD", "1 payment"), ("This year", "142.89 USD", "11 payments"), ("Everything", "272.79 USD", "21 payments")], page.PaymentPeriods.Select(period => (period.Title, period.TotalText, period.CountText)));
        Assert.Equal("Last 30 days", page.PaymentPeriods.Single(period => period.IsSelected).Title);
        PaymentGroupViewModel group = Assert.Single(page.PaymentGroups);
        Assert.Equal(("November 2026", "12.99 USD"), (group.Title, group.TotalText));
        PaymentRowViewModel row = Assert.Single(group.Rows);
        Assert.Equal(("Contoso Stream", "21 Nov 2026", "Estimated", "12.99 USD"), (row.Name, row.DateText, row.OriginText, row.AmountText));
        Assert.True(page.HasEstimates);

        page.SelectPeriodCommand.Execute(page.PaymentPeriods[4]);
        Assert.Equal(21, page.PaymentGroups.Count);
        Assert.Equal("272.79 USD", Assert.Single(page.PaymentShares).AmountText);

        Assert.Equal(12, page.PaymentMonths.Count);
        page.SelectPaymentMonthCommand.Execute(page.PaymentMonths[9]);
        Assert.Equal(("October 2026", "12.99 USD", true), (page.PaymentsTitle, page.PaymentsTotal, page.PaymentMonths[9].IsSelected));
        Assert.DoesNotContain(page.PaymentPeriods, period => period.IsSelected);
        page.SelectPaymentMonthCommand.Execute(page.PaymentMonths[9]);
        Assert.Equal("Everything", page.PaymentsTitle);

        page.PaymentSearch = "litware";
        Assert.Empty(page.PaymentGroups);
        Assert.Equal("No payment matches that name.", page.PaymentsEmptyText);
        page.PaymentSearch = "contoso";
        page.OpenPaymentCommand.Execute(page.PaymentGroups[0].Rows[0]);
        Assert.Equal(SubscriptionsScreen.Detail, page.Screen);
    }

    [Fact]
    public async Task BarsCountPaymentsWhenARateIsMissingAsync()
    {
        Seed(Contoso(), Adatum() with { StartDate = new DateOnly(2026, 11, 20) });
        SubscriptionsViewModel page = await LoadedAsync();

        Assert.Equal("Bars count payments, because a currency rate is missing", page.PaymentChartHint);
        Assert.Equal(["1", "2", "3"], page.PaymentMonths.TakeLast(3).Select(month => month.ValueText));
        Assert.Equal(1d, page.PaymentMonths[11].Share);
        Assert.Equal(2, page.PaymentShares.Count);
        Assert.All(page.PaymentShares, share => Assert.True(share.Share > 0));
    }

    [Fact]
    public async Task AChargeDueTodayCountsWhenItRenewsItselfAndWaitsForAnAnswerWhenItDoesNotAsync()
    {
        Seed(Contoso() with { NextDue = today, AnchorDay = 19, StartDate = null }, Adatum() with { NextDue = today, AnchorDay = 19, RenewsAutomatically = false, Currency = "USD" });
        SubscriptionsViewModel page = await LoadedAsync();

        Assert.Equal(("12.99 USD", "1 payment"), (page.PaymentPeriods[0].TotalText, page.PaymentPeriods[0].CountText));
        Assert.Equal(PaymentOrigin.Today, page.PaymentGroups[0].Rows[0].Origin);
        PaymentWaitingViewModel waiting = Assert.Single(page.PaymentsWaiting);
        Assert.Equal(("Adatum News", "Mark Adatum News as paid"), (waiting.Name, waiting.ButtonName));

        await page.ConfirmWaitingCommand.ExecuteAsync(waiting);
        Assert.Empty(page.PaymentsWaiting);
        Assert.False(page.HasWaiting);
        Assert.Equal(("19.49 USD", "2 payments"), (page.PaymentPeriods[0].TotalText, page.PaymentPeriods[0].CountText));
        Assert.Equal(["Paid", "Renews today"], page.PaymentGroups[0].Rows.Select(row => row.OriginText));
        Assert.Equal(new DateOnly(2026, 12, 26), store.Load(out _)!.Subscriptions.Single(subscription => subscription.Name == "Adatum News").NextDue);
    }

    [Fact]
    public async Task TheCalendarMarksWhatIsPaidAndFitsMoreOnTallerDaysAsync()
    {
        Seed(Contoso() with { NextDue = new DateOnly(2026, 12, 22), AnchorDay = 22 }, Adatum(), Fabrikam() with { NextDue = new DateOnly(2026, 12, 22), TrialEndsOn = new DateOnly(2026, 12, 22), AnchorDay = 22 });
        SubscriptionsViewModel page = await LoadedAsync();
        CalendarDayViewModel busy = page.CalendarDays.Single(day => day.Date == new DateOnly(2026, 12, 22));
        Assert.Equal((2, "+1 more"), (busy.Chips.Count, busy.MoreText));
        Assert.Equal(string.Empty, busy.Chips[0].AmountText);

        page.FitCalendar(200, 180);
        busy = page.CalendarDays.Single(day => day.Date == new DateOnly(2026, 12, 22));
        Assert.Equal((3, false), (busy.Chips.Count, busy.HasMore));
        Assert.Contains(busy.Chips, chip => chip.AmountText == "12.99 USD");

        page.PreviousMonthCommand.Execute(null);
        Assert.True(page.CalendarDays.Single(day => day.Date == new DateOnly(2026, 11, 22)).Chips.Single().IsPaid);
        Assert.Equal((1d, "1 of 1 payments done", "12.99 USD this month"), (page.MonthProgress, page.MonthProgressText, page.MonthTotal));
    }

    [Fact]
    public async Task SubscriptionsGoOutToCsvAndComeBackWithBrokenRowsNamedAsync()
    {
        Seed(Contoso(), Adatum());
        SubscriptionsViewModel page = await LoadedAsync();
        string path = folder.PathOf("subscriptions.csv");
        picker.SaveFiles.Enqueue(path);
        await page.ExportCsvAsync();
        Assert.Equal("Exported 2 subscriptions to subscriptions.csv.", page.StatusMessage);
        Assert.Equal(("subscriptions", ".csv"), Assert.Single(picker.SaveRequests));

        File.AppendAllText(path, "Broken,abc,USD,month,1,2027-01-01,,Active,,,,true,3,,\r\n");
        File.Delete(Path.Join(store.Folder, "subscriptions.dat"));
        SubscriptionsViewModel fresh = Page();
        await fresh.LoadAsync();
        fresh.StartImport();
        picker.Files.Enqueue(path);
        await fresh.ChooseImportFileAsync();

        Assert.Equal(["Ready", "Ready", "Line 4: The amount is not a number such as 9.99."], fresh.Import.Rows.Select(row => row.Note));
        Assert.Equal([true, true, false], fresh.Import.Rows.Select(row => row.IsIncluded));
        Assert.Equal("Read from subscriptions.csv: 3 rows. 2 ready and 1 can't be read.", fresh.Import.Summary);
        Assert.Equal("Import 2 subscriptions", fresh.Import.ImportText);
        Assert.True(await fresh.FinishImportAsync());
        Assert.Equal("Imported 2 subscriptions from subscriptions.csv.", fresh.StatusMessage);
        Assert.Equal(["Contoso Stream", "Adatum News"], fresh.Rows.Select(row => row.Name));
        Assert.Equal(SubscriptionsScreen.Overview, fresh.Screen);
        Assert.Equal(2, store.Load(out _)!.Subscriptions.Count);
    }

    [Fact]
    public async Task PastedRowsWaitForTheMissingDetailsBeforeTheyAreAddedAsync()
    {
        Seed(Contoso());
        SubscriptionsViewModel page = await LoadedAsync();
        page.StartImport();
        await page.PasteImportRowsAsync();
        Assert.True(page.Import.HasError);

        clipboard.Text = "Name\tAmount\tCurrency\tCycle\tNext due\r\nNorthwind Cloud\t4.99\tUSD\tmonth\t\r\nFabrikam Fitness\t\tEUR\tyear\t2027-03-01\r\nLitware VPN\t6\tUSD\tmonth\t2027-01-05\r\n";
        await page.PasteImportRowsAsync();

        Assert.False(page.Import.HasError);
        Assert.Equal(["Needs the next due date", "Needs the amount", "Ready"], page.Import.Rows.Select(row => row.Note));
        Assert.Equal("Read from the pasted rows: 3 rows. 1 ready and 2 need details.", page.Import.Summary);
        Assert.Equal("Fill in or untick the 2 rows that need details. Subscriptions you already have stay as they are.", page.Import.Hint);
        Assert.False(page.Import.CanImport);
        Assert.False(await page.FinishImportAsync());

        page.Import.Rows[0].NextDue = new DateTimeOffset(2027, 1, 20, 0, 0, 0, TimeSpan.Zero);
        page.Import.Rows[1].IsIncluded = false;

        Assert.True(page.Import.CanImport);
        Assert.Equal("Import 2 subscriptions", page.Import.ImportText);
        Assert.True(await page.FinishImportAsync());
        Assert.Equal(["Contoso Stream", "Litware VPN", "Northwind Cloud"], page.Rows.Select(row => row.Name).Order());
        Subscription northwind = store.Load(out _)!.Subscriptions.Single(subscription => subscription.Name == "Northwind Cloud");
        Assert.Equal((4.99m, new DateOnly(2027, 1, 20), 20), (northwind.Amount, northwind.NextDue, northwind.AnchorDay));
    }

    [Fact]
    public async Task TheTemplateIsSavedWhereThePersonPicksAsync()
    {
        SubscriptionsViewModel page = await LoadedAsync();
        string path = folder.PathOf("subscriptions-template.csv");
        picker.SaveFiles.Enqueue(path);

        await page.SaveTemplateAsync();

        Assert.Equal(("subscriptions-template", ".csv"), Assert.Single(picker.SaveRequests));
        Assert.Equal(SubscriptionCsv.Template(), File.ReadAllText(path));
        Assert.Equal("Saved the template to subscriptions-template.csv. Fill it in, then import it.", page.Import.Message);
    }

    [Fact]
    public async Task AFileThatCannotBeReadIsSetAsideAndAnEmptyListStartsAsync()
    {
        Seed(Contoso());
        string file = Path.Join(store.Folder, "subscriptions.dat");
        byte[] damaged = [.. File.ReadAllBytes(file).Select(value => (byte)(value ^ 0x5A))];
        File.WriteAllBytes(file, damaged);

        SubscriptionsViewModel page = await LoadedAsync();

        Assert.Equal(SubscriptionsScreen.Empty, page.Screen);
        Assert.False(File.Exists(file));
        DataReset reset = Assert.Single(resets.Resets);
        Assert.Equal(DataKind.Subscriptions, reset.Kind);
        Assert.StartsWith(file + ".unreadable-", reset.SetAsidePath, StringComparison.Ordinal);
        Assert.Equal(damaged, File.ReadAllBytes(reset.SetAsidePath));
        await page.LoadAsync();
        Assert.Single(resets.Resets);
    }

    [Fact]
    public async Task AChargeOnTheLastDayRenewsAcrossShortMonthsWhenThePageOpensAsync()
    {
        Seed(Contoso() with { NextDue = new DateOnly(2026, 10, 31), AnchorDay = 31 });
        SubscriptionsViewModel page = await LoadedAsync();

        Assert.Equal("31 Dec 2026", Assert.Single(page.Rows).DateText);
        Subscription saved = Assert.Single(store.Load(out _)!.Subscriptions);
        Assert.Equal(new DateOnly(2026, 12, 31), saved.NextDue);
        Assert.Equal([new DateOnly(2026, 10, 31), new DateOnly(2026, 11, 30)], saved.Payments.Select(payment => payment.DueOn));
    }

    [Fact]
    public async Task AVaultItemIsLinkedByIdAndNamedOnlyWhileTheVaultIsOpenAsync()
    {
        vault.Create("correct horse battery staple");
        VaultIndexEntry entry;

        using (VaultItem item = new VaultItem { Id = Guid.NewGuid(), Type = VaultItemType.Password, Title = "Contoso account" })
            entry = vault.Save(item);

        Seed(Contoso());
        SubscriptionsViewModel page = await LoadedAsync();
        page.OpenSubscription(Contoso().Id);
        page.EditCommand.Execute(null);
        SubscriptionEditorViewModel editor = page.Editor!;
        Assert.Equal(["None", "Contoso account"], editor.VaultChoices);
        editor.VaultIndex = 1;
        await page.SaveEditorCommand.ExecuteAsync(null);

        Assert.Equal(entry.Id, Assert.Single(store.Load(out _)!.Subscriptions).VaultItemId);
        Assert.Equal("Contoso account", page.Detail!.VaultItemText);

        vault.Lock();
        page.OpenSubscription(Contoso().Id);
        Assert.Equal("In the vault (unlock it to see the name)", page.Detail.VaultItemText);
        page.EditCommand.Execute(null);
        Assert.Equal(["None", "In the vault (unlock it to see the name)"], page.Editor!.VaultChoices);
        Assert.Equal(1, page.Editor.VaultIndex);
    }

    [Fact]
    public async Task FiltersAndSortingNarrowTheListAsync()
    {
        Seed(Contoso(), Adatum(), Fabrikam(), Contoso() with { Id = Guid.NewGuid(), Name = "Litware VPN", Amount = 4.99m, Category = "Utilities", Status = SubscriptionStatus.Paused, PausedOn = new DateOnly(2026, 12, 1), NextDue = new DateOnly(2027, 1, 5) });
        SubscriptionsViewModel page = await LoadedAsync();

        Assert.Equal(["Contoso Stream", "Adatum News", "Fabrikam Fitness", "Litware VPN"], page.Rows.Select(row => row.Name));
        SubscriptionRowViewModel paused = page.Rows[3];
        Assert.Equal(("—", "paused since 1 Dec", "Paused"), (paused.DateText, paused.DueText, paused.StatusText));
        Assert.Equal("trial ends in 5 days", page.Rows[2].DueText);
        Assert.Equal(("4", "1 trial · 1 paused"), (page.ActiveText, page.ActiveDetail));

        page.SortIndex = 2;
        Assert.Equal(["Adatum News", "Contoso Stream", "Fabrikam Fitness", "Litware VPN"], page.Rows.Select(row => row.Name));

        page.StatusIndex = 1 + (int)SubscriptionStatus.FreeTrial;
        Assert.Equal(["Fabrikam Fitness"], page.Rows.Select(row => row.Name));

        page.StatusIndex = 0;
        page.CategoryIndex = page.Categories.IndexOf("News");
        Assert.Equal(["Adatum News"], page.Rows.Select(row => row.Name));
        Assert.Equal("1 subscription", page.CountText);
    }

    public void Dispose()
    {
        vault.Dispose();
        ((IDisposable)folder).Dispose();
    }
    #endregion

    #region Private Methods
    private SubscriptionsViewModel Page()
    {
        return new SubscriptionsViewModel(store, reminders, journal, shell, picker, clipboard, dialogs, vault, region, new ResourceFileStrings(), time);
    }

    private async Task<SubscriptionsViewModel> LoadedAsync()
    {
        SubscriptionsViewModel page = Page();
        await page.LoadAsync();
        return page;
    }

    private void Seed(params Subscription[] subscriptions)
    {
        store.Save(new SubscriptionBook { Subscriptions = subscriptions });
    }
    #endregion

    #region Static Methods
    private static Subscription Contoso()
    {
        return new Subscription { Id = new Guid("11111111-1111-1111-1111-111111111111"), Name = "Contoso Stream", Amount = 12.99m, Currency = "USD", NextDue = new DateOnly(2026, 12, 21), AnchorDay = 21, StartDate = new DateOnly(2025, 3, 21), Category = "Entertainment", PaymentMethod = "Personal Visa", ManageUrl = "https://contoso.example/account", Reminders = [3, 1] };
    }

    private static Subscription Adatum()
    {
        return new Subscription { Id = new Guid("22222222-2222-2222-2222-222222222222"), Name = "Adatum News", Amount = 6.50m, Currency = "EUR", Cycle = BillingCycle.Weekly, NextDue = new DateOnly(2026, 12, 22), AnchorDay = 22, Category = "News" };
    }

    private static Subscription Fabrikam()
    {
        return new Subscription { Id = new Guid("33333333-3333-3333-3333-333333333333"), Name = "Fabrikam Fitness", Amount = 24.00m, Currency = "EUR", Cycle = BillingCycle.Quarterly, NextDue = new DateOnly(2026, 12, 24), AnchorDay = 24, Status = SubscriptionStatus.FreeTrial, TrialEndsOn = new DateOnly(2026, 12, 24), Category = "Health and fitness", PaymentMethod = "PayPal" };
    }
    #endregion
}
