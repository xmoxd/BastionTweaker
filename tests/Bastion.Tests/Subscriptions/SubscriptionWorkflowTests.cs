using System.Text;
using Bastion.Core.Enums;
using Bastion.Core.Models;
using Bastion.Core.Services;

namespace Bastion.Tests.Subscriptions;

/// <summary>
/// Subscriptions from adding one to its reminders: cycle arithmetic across month ends and
/// leap years, paying, skipping and cancelling, price history, totals that normalise every
/// cycle, reminders, card numbers refused, and CSV and file round trips.
/// </summary>
public sealed class SubscriptionWorkflowTests
{
    #region Static Fields
    private static readonly DateOnly today = new DateOnly(2027, 1, 20);
    #endregion

    #region Public Methods
    [Theory]
    [InlineData("2027-01-31", "2027-02-28", "2027-03-31")]
    [InlineData("2028-01-31", "2028-02-29", "2028-03-31")]
    [InlineData("2027-01-30", "2027-02-28", "2027-03-30")]
    [InlineData("2027-05-15", "2027-06-15", "2027-07-15")]
    public void AMonthlyChargeKeepsItsDayAcrossShortMonths(string first, string second, string third)
    {
        DateOnly start = DateOnly.Parse(first, System.Globalization.CultureInfo.InvariantCulture);
        DateOnly next = CycleCalculator.Next(start, BillingCycle.Monthly, start.Day);

        Assert.Equal(DateOnly.Parse(second, System.Globalization.CultureInfo.InvariantCulture), next);
        Assert.Equal(DateOnly.Parse(third, System.Globalization.CultureInfo.InvariantCulture), CycleCalculator.Next(next, BillingCycle.Monthly, start.Day));
    }

    [Fact]
    public void AYearlyChargeOnTheLeapDayFallsOnTheTwentyEighthAndComesBack()
    {
        DateOnly leap = new DateOnly(2028, 2, 29);
        DateOnly next = CycleCalculator.Next(leap, BillingCycle.Yearly, 29);
        DateOnly later = leap;

        for (int year = 0; year < 4; year++)
            later = CycleCalculator.Next(later, BillingCycle.Yearly, 29);

        Assert.Equal(new DateOnly(2029, 2, 28), next);
        Assert.Equal(new DateOnly(2032, 2, 29), later);
    }

    [Theory]
    [InlineData(CycleUnit.Day, 10, "2027-01-31", "2027-02-10")]
    [InlineData(CycleUnit.Week, 1, "2027-12-29", "2028-01-05")]
    [InlineData(CycleUnit.Week, 2, "2027-01-31", "2027-02-14")]
    [InlineData(CycleUnit.Month, 3, "2027-11-30", "2028-02-29")]
    [InlineData(CycleUnit.Month, 6, "2027-08-31", "2028-02-29")]
    [InlineData(CycleUnit.Year, 2, "2027-03-01", "2029-03-01")]
    public void EveryCycleMovesTheDueDateByItsLength(CycleUnit unit, int every, string from, string expected)
    {
        DateOnly start = DateOnly.Parse(from, System.Globalization.CultureInfo.InvariantCulture);

        Assert.Equal(DateOnly.Parse(expected, System.Globalization.CultureInfo.InvariantCulture), CycleCalculator.Next(start, new BillingCycle(unit, every), start.Day));
    }

    [Fact]
    public void MarkAsPaidAndSkipAreRecordedAndMoveTheNextChargeOn()
    {
        Subscription music = Music() with { NextDue = new DateOnly(2027, 1, 31), AnchorDay = 31 };

        Subscription paid = SubscriptionLedger.MarkPaid(music, today);
        Subscription skipped = SubscriptionLedger.Skip(paid, today);

        Assert.Equal(new DateOnly(2027, 2, 28), paid.NextDue);
        Assert.Equal(new DateOnly(2027, 3, 31), skipped.NextDue);
        Assert.Equal([PaymentKind.Paid, PaymentKind.Skipped], skipped.Payments.Select(payment => payment.Kind));
        Assert.Equal(10.99m, skipped.Payments[0].Amount);
        Assert.Equal(0m, skipped.Payments[1].Amount);
        Assert.Equal(new DateOnly(2027, 1, 31), skipped.Payments[0].DueOn);
        Assert.Empty(music.Payments);
    }

    [Fact]
    public void ADueDateThatPassedAdvancesOnItsOwnAcrossTheMonthEnd()
    {
        Subscription music = Music() with { NextDue = new DateOnly(2026, 12, 31), AnchorDay = 31 };

        Subscription refreshed = SubscriptionLedger.Refresh(music, new DateOnly(2027, 3, 1));

        Assert.Equal(new DateOnly(2027, 3, 31), refreshed.NextDue);
        Assert.Equal([new DateOnly(2026, 12, 31), new DateOnly(2027, 1, 31), new DateOnly(2027, 2, 28)], refreshed.Payments.Select(payment => payment.DueOn));
        Assert.All(refreshed.Payments, payment => Assert.Equal(PaymentKind.Renewed, payment.Kind));
    }

    [Fact]
    public void APausedOrManualSubscriptionDoesNotAdvanceOnItsOwn()
    {
        Subscription paused = Music() with { NextDue = new DateOnly(2027, 1, 1), Status = SubscriptionStatus.Paused };
        Subscription manual = Music() with { NextDue = new DateOnly(2027, 1, 1), RenewsAutomatically = false };

        Assert.Equal(paused, SubscriptionLedger.Refresh(paused, today));
        Assert.Equal(new DateOnly(2027, 1, 1), SubscriptionLedger.Refresh(manual, today).NextDue);
        Assert.Equal(-19, SubscriptionLedger.DaysUntilDue(manual, today));
    }

    [Fact]
    public void CancellingKeepsItUntilThePaidPeriodEndsThenItExpires()
    {
        Subscription music = Music() with { NextDue = new DateOnly(2027, 2, 5) };

        Subscription cancelled = SubscriptionLedger.Cancel(music, today);

        Assert.Equal(SubscriptionStatus.Cancelled, cancelled.Status);
        Assert.False(cancelled.RenewsAutomatically);
        Assert.Equal(SubscriptionStatus.Cancelled, SubscriptionLedger.Refresh(cancelled, new DateOnly(2027, 2, 4)).Status);
        Assert.Equal(SubscriptionStatus.Expired, SubscriptionLedger.Refresh(cancelled, new DateOnly(2027, 2, 5)).Status);
        Assert.Empty(SubscriptionLedger.Refresh(cancelled, new DateOnly(2027, 6, 1)).Payments);
    }

    [Fact]
    public void AFreeTrialBecomesActiveOrExpiresWhenItEnds()
    {
        Subscription trial = Music() with { Status = SubscriptionStatus.FreeTrial, TrialEndsOn = new DateOnly(2027, 1, 25), NextDue = new DateOnly(2027, 1, 25) };

        Assert.Equal(SubscriptionStatus.FreeTrial, SubscriptionLedger.Refresh(trial, new DateOnly(2027, 1, 25)).Status);
        Assert.Equal(SubscriptionStatus.Active, SubscriptionLedger.Refresh(trial, new DateOnly(2027, 1, 26)).Status);
        Assert.Equal(SubscriptionStatus.Expired, SubscriptionLedger.Refresh(trial with { RenewsAutomatically = false }, new DateOnly(2027, 1, 26)).Status);
    }

    [Fact]
    public void AFreeTrialsFirstChargeIsUpcomingOnTheDayTheTrialEnds()
    {
        Subscription trial = Music() with { Status = SubscriptionStatus.FreeTrial, TrialEndsOn = new DateOnly(2027, 1, 25), NextDue = new DateOnly(2027, 1, 25), AnchorDay = 25 };

        IReadOnlyList<(DateOnly Day, Subscription Subscription)> charges = SubscriptionTotals.Upcoming([trial], today, 30);

        Assert.Equal([new DateOnly(2027, 1, 25)], charges.Select(charge => charge.Day));
    }

    [Fact]
    public void ResumingAPausedSubscriptionMovesItsDateWithoutChargingForThePause()
    {
        Subscription paused = SubscriptionLedger.ChangeStatus(Music(), SubscriptionStatus.Paused, new DateOnly(2026, 11, 10));
        Assert.Equal((SubscriptionStatus.Paused, new DateOnly(2026, 11, 10)), (paused.Status, paused.PausedOn));
        Assert.Same(paused, SubscriptionLedger.Refresh(paused, today));

        Subscription resumed = SubscriptionLedger.ChangeStatus(paused with { NextDue = new DateOnly(2026, 12, 1) }, SubscriptionStatus.Active, today);

        Assert.Equal((SubscriptionStatus.Active, (DateOnly?)null, new DateOnly(2027, 2, 1)), (resumed.Status, resumed.PausedOn, resumed.NextDue));
        Assert.Empty(resumed.Payments);
        Assert.Equal(SubscriptionStatus.Cancelled, SubscriptionLedger.ChangeStatus(Music(), SubscriptionStatus.Cancelled, today).Status);
    }

    [Fact]
    public void TheCalendarShowsRecordedChargesBeforeTheDueDateAndCyclesAfterIt()
    {
        Subscription music = SubscriptionLedger.Skip(SubscriptionLedger.MarkPaid(Music() with { NextDue = new DateOnly(2027, 1, 1) }, today), today);
        Subscription ending = SubscriptionLedger.Cancel(Music() with { Id = Guid.NewGuid(), Name = "Video", NextDue = new DateOnly(2027, 1, 15) }, today);
        Subscription paused = Music() with { Id = Guid.NewGuid(), Name = "Radio", Status = SubscriptionStatus.Paused };

        IReadOnlyList<CalendarCharge> charges = SubscriptionCalendar.ChargesBetween([music, ending, paused], new DateOnly(2027, 1, 1), new DateOnly(2027, 4, 30));

        Assert.Equal([
            (new DateOnly(2027, 1, 1), "Music", ChargeKind.Paid),
            (new DateOnly(2027, 1, 15), "Video", ChargeKind.Ends),
            (new DateOnly(2027, 2, 1), "Music", ChargeKind.Skipped),
            (new DateOnly(2027, 3, 1), "Music", ChargeKind.Renewal),
            (new DateOnly(2027, 4, 1), "Music", ChargeKind.Renewal)], charges.Select(charge => (charge.Day, charge.Subscription.Name, charge.Kind)));
    }

    [Fact]
    public void ChangingTheAmountRecordsAPriceChange()
    {
        Subscription music = SubscriptionLedger.ChangeAmount(Music(), 12.99m, today);
        Subscription again = SubscriptionLedger.ChangeAmount(music, 12.99m, today);

        SubscriptionPriceChange change = Assert.Single(again.PriceChanges);
        Assert.Equal((10.99m, 12.99m, today), (change.From, change.To, change.ChangedOn));
        Assert.Equal(12.99m, again.Amount);
    }

    [Fact]
    public void TotalsNormaliseEveryCycleAndStayPerCurrency()
    {
        SubscriptionBook book = new SubscriptionBook
        {
            Subscriptions =
            [
                Music(),
                new Subscription { Name = "Cloud", Amount = 120m, Currency = "EUR", Cycle = BillingCycle.Yearly, NextDue = today.AddDays(3) },
                new Subscription { Name = "Gym", Amount = 30m, Currency = "EUR", Cycle = BillingCycle.Quarterly, NextDue = today.AddDays(40) },
                new Subscription { Name = "Paper", Amount = 5m, Currency = "GBP", Cycle = BillingCycle.Weekly, NextDue = today.AddDays(7) },
                new Subscription { Name = "Old", Amount = 99m, Currency = "EUR", Status = SubscriptionStatus.Cancelled, NextDue = today.AddDays(2) }
            ]
        };

        SubscriptionSummary summary = SubscriptionTotals.Summarise(book, today);

        CurrencyTotal euro = Assert.Single(summary.PerCurrency, total => total.Currency == "EUR");
        Assert.Equal(10.99m + 10m + 10m, euro.Monthly);
        Assert.Equal(131.88m + 120m + 120m, euro.Yearly);
        CurrencyTotal pound = Assert.Single(summary.PerCurrency, total => total.Currency == "GBP");
        Assert.Equal(260.89m, pound.Yearly);
        Assert.Equal(4, summary.ActiveCount);
        Assert.Equal(2, summary.DueWithinSevenDays);
        Assert.Null(summary.HomeMonthly);

        SubscriptionSummary home = SubscriptionTotals.Summarise(book with { HomeCurrency = "EUR", Rates = new Dictionary<string, decimal> { ["GBP"] = 1.2m } }, today);
        Assert.Equal(decimal.Round(371.88m + 260.89m * 1.2m, 2), home.HomeYearly);
        Assert.Empty(home.MissingRates);

        SubscriptionSummary missing = SubscriptionTotals.Summarise(book with { HomeCurrency = "USD" }, today);
        Assert.Equal(["EUR", "GBP"], missing.MissingRates);
        Assert.Equal(0m, missing.HomeYearly);
    }

    [Fact]
    public void RemindersComeOnTheChosenDaysAndAFreeTrialIsRemindedOfItsEnd()
    {
        Subscription music = Music() with { NextDue = new DateOnly(2027, 1, 27), AnchorDay = 27, Reminders = [7, 1, 0] };
        Subscription trial = new Subscription { Name = "Video", Amount = 8m, Currency = "EUR", Status = SubscriptionStatus.FreeTrial, TrialEndsOn = new DateOnly(2027, 1, 23), NextDue = new DateOnly(2027, 1, 23), Reminders = [3, 1] };

        List<PlannedReminder> reminders = ReminderPlanner.Plan([music, trial], [], today, 10);

        Assert.Equal([new DateOnly(2027, 1, 20), new DateOnly(2027, 1, 20), new DateOnly(2027, 1, 22), new DateOnly(2027, 1, 26), new DateOnly(2027, 1, 27)], reminders.Select(reminder => reminder.ShowOn));
        Assert.Equal([new DateOnly(2027, 1, 20), new DateOnly(2027, 1, 22)], reminders.Where(reminder => reminder.Kind == ReminderKind.TrialEnd).Select(reminder => reminder.ShowOn));
        Assert.All(reminders.Where(reminder => reminder.Kind == ReminderKind.Renewal), reminder => Assert.Equal("Music", reminder.SubscriptionName));
        Assert.Equal(reminders.Count, reminders.Select(reminder => reminder.Id).Distinct().Count());
    }

    [Fact]
    public void VaultExpiryRemindersCountItemsAndNameNone()
    {
        DateOnly expiry = today.AddDays(30);

        List<PlannedReminder> reminders = ReminderPlanner.Plan([], [expiry, expiry, today.AddDays(7)], today, 40);

        PlannedReminder first = reminders[0];
        Assert.Equal((today, ReminderKind.VaultExpiry, 2, 30), (first.ShowOn, first.Kind, first.Count, first.DaysBefore));
        Assert.Contains(reminders, reminder => reminder.ShowOn == today && reminder.DaysBefore == 7 && reminder.Count == 1);
        Assert.All(reminders, reminder => Assert.Equal(string.Empty, reminder.SubscriptionName));
    }

    [Theory]
    [InlineData("4242 4242 4242 4242", true)]
    [InlineData("4242-4242-4242-4242", true)]
    [InlineData("Visa 4111111111111111", true)]
    [InlineData("Visa ending 4242", false)]
    [InlineData("4242 4242 4242 4241", false)]
    [InlineData("Work card", false)]
    [InlineData("Order 2027 01 20", false)]
    public void APaymentMethodThatLooksLikeACardNumberIsRefused(string label, bool refused)
    {
        Assert.Equal(refused, CardNumberGuard.LooksLikeCardNumber(label));
        List<string> problems = SubscriptionRules.Problems(Music() with { PaymentMethod = label });
        Assert.Equal(refused, problems.Any(problem => problem.Contains("card number", StringComparison.Ordinal)));
    }

    [Fact]
    public void CsvRoundTripsEveryFieldAndDefusesFormulas()
    {
        Subscription formula = Music() with { Name = "=HYPERLINK(\"http://example.invalid\")", Notes = "line one\nline two, with \"quotes\"", Category = "+cmd", ManageUrl = "https://music.example/account", Reminders = [7, 0], StartDate = new DateOnly(2025, 3, 1) };
        Subscription trial = new Subscription { Name = "Video", Amount = 8m, Currency = "GBP", Cycle = new BillingCycle(CycleUnit.Day, 45), Status = SubscriptionStatus.FreeTrial, TrialEndsOn = today.AddDays(5), NextDue = today.AddDays(5), AnchorDay = today.AddDays(5).Day, RenewsAutomatically = false, Reminders = [] };

        string csv = SubscriptionCsv.Export([formula, trial]);
        CsvImportResult back = SubscriptionCsv.Import(csv);

        Assert.Empty(back.Problems);
        Assert.DoesNotContain("\n=HYPERLINK", csv, StringComparison.Ordinal);
        Assert.Contains("\"'=HYPERLINK", csv, StringComparison.Ordinal);
        Assert.Contains(",'+cmd,", csv, StringComparison.Ordinal);
        Assert.Equal(2, back.Subscriptions.Count);
        Assert.Equal(Comparable(formula), Comparable(back.Subscriptions[0]));
        Assert.Equal(Comparable(trial), Comparable(back.Subscriptions[1]));
    }

    [Fact]
    public void ACsvLineThatCannotBeReadIsReportedByLineAndTheRestAreKept()
    {
        string csv = "Name,Amount,Currency,NextDue,PaymentMethod\r\nMusic,10.99,EUR,2027-02-01,Visa ending 4242\r\nBad,ten,EUR,2027-02-01,\r\nCard,5,EUR,2027-02-01,4242 4242 4242 4242\r\n\"Multi\nline\",1,usd,2027-02-01,\r\nLate,1,EUR,31/01/2027,\r\n";

        CsvImportResult result = SubscriptionCsv.Import(csv);

        Assert.Equal(["Music", "Multi\nline"], result.Subscriptions.Select(subscription => subscription.Name));
        Assert.Equal("USD", result.Subscriptions[1].Currency);
        Assert.Equal([3, 4, 7], result.Problems.Select(problem => problem.Line));
        Assert.Contains("card number", result.Problems[1].Problem, StringComparison.Ordinal);
        Assert.Single(SubscriptionCsv.Import("Name,Amount\r\nA,1\r\n").Problems);
        Assert.Single(SubscriptionCsv.Import("Name,Amount,Currency,NextDue\r\n\"open,1,EUR,2027-01-01").Problems);
    }

    [Fact]
    public void DraftsAcceptAnEmptyAmountOrDueDateAndNameEveryOtherMistake()
    {
        string csv = "Name,Amount,Currency,Cycle,Next due\r\nContoso Stream,12.99,USD,month,2027-01-15\r\nNorthwind Cloud,4.99,USD,month,\r\nFabrikam Fitness,,EUR,year,2027-03-01\r\nWoodgrove Domain,15,dollars,year,2027-05-01\r\n\r\n";

        CsvDraftResult result = SubscriptionCsv.ReadDrafts(csv);

        Assert.Null(result.Problem);
        Assert.Equal(["Contoso Stream", "Northwind Cloud", "Fabrikam Fitness", "Woodgrove Domain"], result.Drafts.Select(draft => draft.Subscription.Name));
        Assert.Equal([(false, false), (false, true), (true, false), (false, false)], result.Drafts.Select(draft => (draft.NeedsAmount, draft.NeedsNextDue)));
        Assert.Equal([null, null, null, "The currency must be a three-letter code such as EUR or USD."], result.Drafts.Select(draft => draft.Problem));
        Assert.Equal(5, result.Drafts[3].Line);
        Assert.Equal(new DateOnly(2027, 1, 15), result.Drafts[0].Subscription.NextDue);
        Assert.NotNull(SubscriptionCsv.ReadDrafts("Name,Amount\r\nA,1\r\n").Problem);
        Assert.NotNull(SubscriptionCsv.ReadDrafts("Name,Currency\r\n").Problem);
    }

    [Fact]
    public void RowsCopiedFromASpreadsheetAreReadWithTabs()
    {
        string pasted = "Name\tAmount\tCurrency\tNext due\r\nAdatum News, daily\t8.50\tUSD\t2027-02-03\r\nLitware VPN\t\tUSD\t\r\n";

        CsvDraftResult drafts = SubscriptionCsv.ReadDrafts(pasted);
        CsvImportResult strict = SubscriptionCsv.Import(pasted);

        Assert.Equal(["Adatum News, daily", "Litware VPN"], drafts.Drafts.Select(draft => draft.Subscription.Name));
        Assert.Equal(8.50m, drafts.Drafts[0].Subscription.Amount);
        Assert.True(drafts.Drafts[1].NeedsAmount && drafts.Drafts[1].NeedsNextDue);
        Assert.Equal("Adatum News, daily", Assert.Single(strict.Subscriptions).Name);
        Assert.Equal(3, Assert.Single(strict.Problems).Line);
    }

    [Fact]
    public void TheTemplateImportsAsItsOneExampleRow()
    {
        string template = SubscriptionCsv.Template();

        CsvImportResult result = SubscriptionCsv.Import(template);

        Assert.StartsWith("Name,Amount,Currency,Cycle,Every,NextDue,", template, StringComparison.Ordinal);
        Assert.Empty(result.Problems);
        Subscription example = Assert.Single(result.Subscriptions);
        Assert.Equal(("Contoso Stream", 9.99m, "USD", new DateOnly(2027, 1, 31)), (example.Name, example.Amount, example.Currency, example.NextDue));
    }

    [Fact]
    public void TheStoredFileRoundTripsAndAChangedOrHostileFileIsRefusedWhole()
    {
        SubscriptionBook book = new SubscriptionBook { HomeCurrency = "EUR", Rates = new Dictionary<string, decimal> { ["GBP"] = 1.18m }, Subscriptions = [SubscriptionLedger.MarkPaid(Music(), today)] };
        byte[] bytes = SubscriptionBookCodec.Serialize(book);

        SubscriptionBook? back = SubscriptionBookCodec.Parse(bytes, out string? problem);

        Assert.Null(problem);
        Assert.Equal(Comparable(book.Subscriptions[0]), Comparable(back!.Subscriptions[0]));
        Assert.Single(back.Subscriptions[0].Payments);
        Assert.Equal(1.18m, back.Rates["GBP"]);

        string json = Encoding.UTF8.GetString(bytes);
        Assert.Null(SubscriptionBookCodec.Parse(Encoding.UTF8.GetBytes(json.Replace("Visa ending 4242", "4242 4242 4242 4242", StringComparison.Ordinal)), out problem));
        Assert.NotNull(problem);
        Assert.Null(SubscriptionBookCodec.Parse(Encoding.UTF8.GetBytes(json.Replace("\"EUR\"", "\"EURO\"", StringComparison.Ordinal)), out _));
        Assert.Null(SubscriptionBookCodec.Parse(Encoding.UTF8.GetBytes(json.Replace("\"Active\"", "7", StringComparison.Ordinal)), out _));
        Assert.Null(SubscriptionBookCodec.Parse(Encoding.UTF8.GetBytes(json.Replace("\"Version\":1", "\"Version\":2", StringComparison.Ordinal)), out _));
        Assert.Null(SubscriptionBookCodec.Parse(Encoding.UTF8.GetBytes(new string('[', 100) + new string(']', 100)), out _));
        Assert.Null(SubscriptionBookCodec.Parse(new byte[SubscriptionBookCodec.MaximumBytes + 1], out problem));
        Assert.Contains("larger", problem, StringComparison.Ordinal);
        // A part left out or null takes its default, as in every data file.
        Assert.Empty(SubscriptionBookCodec.Parse("{\"Subscriptions\":null}"u8, out _)!.Subscriptions);
    }

    [Fact]
    public void TheReminderListKeepsOnlyCleanTextWithinItsLimits()
    {
        List<ScheduledReminder> reminders = [new ScheduledReminder("a", today, "Music renews\u0007 tomorrow", new string('x', 1000)), new ScheduledReminder("b", today, "Video trial ends", "Ends on 23 January")];

        List<ScheduledReminder> back = ReminderListCodec.Parse(ReminderListCodec.Serialize(reminders));

        Assert.Equal("Music renews tomorrow", back[0].Title);
        Assert.Equal(ReminderListCodec.MaximumBodyLength, back[0].Body.Length);
        Assert.Equal("Ends on 23 January", back[1].Body);
        Assert.Empty(ReminderListCodec.Parse("not json"u8));
        Assert.Empty(ReminderListCodec.Parse("[{\"Id\":null}]"u8));
    }

    [Fact]
    public void EarlierChargesFollowTheStartDateTheTrialAndThePriceOfTheirTime()
    {
        DateOnly day = new DateOnly(2027, 5, 15);
        Subscription monthEnd = new Subscription { Name = "Bravo", Amount = 12m, Currency = "EUR", NextDue = new DateOnly(2027, 5, 31), AnchorDay = 31, StartDate = new DateOnly(2027, 1, 10), TrialEndsOn = new DateOnly(2027, 1, 31), PriceChanges = [new SubscriptionPriceChange(new DateOnly(2027, 3, 15), 10m, 12m)] };

        Assert.Equal([(new DateOnly(2027, 4, 30), 12m), (new DateOnly(2027, 3, 31), 12m), (new DateOnly(2027, 2, 28), 10m), (new DateOnly(2027, 1, 31), 10m)], PaymentHistory.Estimated(monthEnd, day).Select(entry => (entry.Day, entry.Amount)));
        Assert.Empty(PaymentHistory.Estimated(monthEnd with { StartDate = null }, day));
        Assert.Empty(PaymentHistory.Estimated(monthEnd with { Status = SubscriptionStatus.FreeTrial }, day));
        Assert.Equal(new DateOnly(2027, 3, 31), PaymentHistory.Estimated(monthEnd with { Status = SubscriptionStatus.Paused, PausedOn = new DateOnly(2027, 4, 1) }, day)[0].Day);

        // A recorded payment takes the place of the estimate for its day.
        Subscription recorded = monthEnd with { Payments = [new SubscriptionPayment(new DateOnly(2027, 4, 30), new DateOnly(2027, 5, 2), 12m, "EUR", PaymentKind.Paid)] };
        IReadOnlyList<PaymentEntry> entries = PaymentHistory.Entries([recorded], day);
        Assert.Equal((4, PaymentOrigin.Paid, new DateOnly(2027, 5, 2)), (entries.Count, entries[0].Origin, entries[0].Day));
    }

    [Fact]
    public void SortingByDueDateAmountAndName()
    {
        Subscription a = new Subscription { Name = "Bravo", Amount = 1, Currency = "EUR", NextDue = today.AddDays(9) };
        Subscription b = new Subscription { Name = "alpha", Amount = 50, Currency = "EUR", Cycle = BillingCycle.Yearly, NextDue = today.AddDays(2) };
        Subscription c = new Subscription { Name = "Charlie", Amount = 20, Currency = "EUR", NextDue = today.AddDays(1), Status = SubscriptionStatus.Cancelled };

        Assert.Equal(["alpha", "Bravo", "Charlie"], SubscriptionTotals.Sort([a, b, c], SubscriptionSort.DueDate).Select(item => item.Name));
        Assert.Equal(["Charlie", "alpha", "Bravo"], SubscriptionTotals.Sort([a, b, c], SubscriptionSort.Amount).Select(item => item.Name));
        Assert.Equal(["alpha", "Bravo", "Charlie"], SubscriptionTotals.Sort([a, b, c], SubscriptionSort.Name).Select(item => item.Name));
    }
    #endregion

    #region Static Methods
    private static Subscription Music()
    {
        return new Subscription { Name = "Music", Amount = 10.99m, Currency = "EUR", NextDue = new DateOnly(2027, 2, 1), AnchorDay = 1, Category = "Entertainment", PaymentMethod = "Visa ending 4242" };
    }

    /// <summary>
    /// The fields CSV and the file keep, with lists turned into text so records compare by value.
    /// </summary>
    private static string Comparable(Subscription subscription)
    {
        return string.Join('|', subscription.Name, subscription.Amount.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture), subscription.Currency, subscription.Cycle, subscription.NextDue, subscription.AnchorDay, subscription.StartDate, subscription.Status, subscription.TrialEndsOn, subscription.Category, subscription.PaymentMethod, subscription.RenewsAutomatically, string.Join(';', subscription.Reminders), subscription.ManageUrl, subscription.Notes);
    }
    #endregion
}
