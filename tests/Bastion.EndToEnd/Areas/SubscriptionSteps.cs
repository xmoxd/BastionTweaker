using System.Globalization;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Bastion.EndToEnd.Machine;
using Bastion.EndToEnd.Running;
using Bastion.EndToEnd.Ui;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.Exceptions;

namespace Bastion.EndToEnd.Areas;

/// <summary>
/// Subscriptions, done in the window and checked against the numbers a person would work
/// out: each cycle, a due date across a month end, payments, price changes, cancelling,
/// totals per currency and with typed-in rates, a refused card number, the calendar and
/// Insights, a CSV round trip, and the protected file on disk. The last step leaves a free
/// trial and a renewal whose reminders are due today, for the notifications after the next
/// sign-in.
/// </summary>
public static class SubscriptionSteps
{
    #region Constants
    public const string Area = "Subscriptions";
    public const string TrialName = "E2E Trial";
    public const string RenewalName = "E2E Renewal";
    private const string StreamName = "E2E Stream";
    private const string SetupName = "E2E Setup";
    private const string MonthEndName = "E2E Month end";
    private const string WeeklyName = "E2E Weekly";
    private const string QuarterlyName = "E2E Quarterly";
    private const string YearlyName = "E2E Yearly";
    private const string TenDaysName = "E2E Every 10 days";
    private const string FortnightName = "E2E Fortnight";
    private const string HalfYearName = "E2E Half year";
    private const double DaysInYear = 365.25;
    private const double Tolerance = 0.06;
    private static readonly TimeSpan PageWait = TimeSpan.FromSeconds(30);
    #endregion

    #region Static Methods
    public static IReadOnlyList<E2EStep> Create()
    {
        return
        [
            new E2EStep("subs-add", Area, "The empty page, then a subscription with every field", AddWithEveryField),
            new E2EStep("subs-cycles", Area, "Weekly, every 3 months, yearly and every N days, weeks and months", EachCycle),
            new E2EStep("subs-totals", Area, "Monthly and yearly totals per currency, and in a home currency with typed-in rates", Totals),
            new E2EStep("subs-card", Area, "A full card number is refused with the reason", CardRefused),
            new E2EStep("subs-month-end", Area, "Paying a charge due on 31 January moves it to 28 February", MonthEnd),
            new E2EStep("subs-history", Area, "Mark as paid and Skip are in the payment history; a new amount records a price change", PaymentsAndPrices),
            new E2EStep("subs-cancel", Area, "Cancel keeps the subscription until the paid period ends", CancelKeeps),
            new E2EStep("subs-calendar", Area, "The calendar's day panel, the payments so far and Insights", CalendarAndInsights),
            new E2EStep("subs-csv", Area, "CSV export, then import into an empty list", CsvRoundTrip),
            new E2EStep("subs-file", Area, "The file on disk is protected with no readable names, and a damaged file is set aside safely", FileOnDisk),
            new E2EStep("subs-reminders", Area, "A free trial ending tomorrow and a renewal in 3 days, each with its reminder due today", RemindersDueToday),
        ];
    }

    public static BastionApp Open(StepContext context)
    {
        BastionApp app = BastionInstall.IsInstalled() ? context.StartAppFrom(BastionInstall.AppExe()) : context.StartApp();
        app.Navigate("NavSubscriptions");
        return app;
    }

    /// <summary>
    /// For the setup steps: the subscriptions listed now, after adding one when the list is
    /// empty.
    /// </summary>
    public static IReadOnlyList<string> EnsureOne(StepContext context, BastionApp app)
    {
        app.Navigate("NavSubscriptions");
        app.WaitUntil(() => app.TryFind("SubsAdd") != null || app.TryFind("SubsEmptyAdd") != null, PageWait, "the Subscriptions page");

        if (RowNames(app).Count == 0)
            AddSimple(context, app, SetupName, "4.00", "USD", () => ChooseCycle(context, app, "Subscriptions_CycleMonthly"), DateTime.Today.AddDays(20));

        return RowNames(app);
    }

    /// <summary>
    /// The subscriptions the page lists, once it has finished loading.
    /// </summary>
    public static IReadOnlyList<string> Listed(BastionApp app)
    {
        app.Navigate("NavSubscriptions");
        app.WaitUntil(() => app.TryFind("SubsAdd") != null || app.TryFind("SubsEmptyAdd") != null, PageWait, "the Subscriptions page");
        app.Settle();
        return RowNames(app);
    }

    private static BastionApp Ready(StepContext context)
    {
        BastionApp app = context.HasApp ? context.App : Open(context);
        app.Navigate("NavSubscriptions");
        BackToList(app);
        return app;
    }

    private static void BackToList(BastionApp app)
    {
        foreach (string back in new[] { "SubsEditorCancel", "SubsDetailBack" })
        {
            AutomationElement? button = app.TryFind(back);

            if (button != null)
            {
                app.Click(button);
                Thread.Sleep(500);
            }
        }
    }

    /// <summary>
    /// The element's name. An ItemsRepeater, as the payment history is, answers E_FAIL when
    /// asked for its own name; its text is in its children.
    /// </summary>
    private static string Name(AutomationElement element)
    {
        try
        {
            return element.Properties.Name.ValueOrDefault ?? string.Empty;
        }
        catch (COMException)
        {
            return string.Empty;
        }
    }

    /// <summary>
    /// The element's name and every text inside it. UI Automation cannot search down from an
    /// ItemsRepeater, as the payment history is, so its texts are found from the window.
    /// </summary>
    private static string AllText(BastionApp app, string id)
    {
        AutomationElement? element = app.TryFind(id);

        if (element == null)
            return string.Empty;

        IEnumerable<string> texts;

        try
        {
            texts = app.Texts(element);
        }
        catch (Exception exception) when (exception is COMException or ElementNotAvailableException)
        {
            texts = app.FindAllInside(id, condition => condition.ByControlType(ControlType.Text)).Select(Name);
        }

        return string.Join(" ", new[] { Name(element) }.Concat(texts));
    }

    private static bool Shows(BastionApp app, string text)
    {
        return app.Texts().Any(shown => shown.Contains(text, StringComparison.Ordinal));
    }

    private static string LongDate(DateTime date)
    {
        return date.ToString("d MMM yyyy", CultureInfo.CurrentCulture);
    }

    private static string Money(double amount)
    {
        return amount.ToString("N2", CultureInfo.CurrentCulture);
    }

    private static List<double> Numbers(string text)
    {
        return Regex.Matches(text, @"\d[\d,]*\.\d{2}").Select(match => double.Parse(match.Value, NumberStyles.Number, CultureInfo.InvariantCulture)).ToList();
    }

    private static List<string> RowNames(BastionApp app)
    {
        return app.Window.FindAllDescendants(condition => condition.ByAutomationId("SubsRow")).Select(Name).Where(name => name.Length > 0).ToList();
    }

    private static void OpenRow(StepContext context, BastionApp app, string name)
    {
        app.Click(app.Find("SubsRow", name, PageWait));
        context.Eventually(() => Name(app.Find("SubsDetailTitle")).Equals(name, StringComparison.Ordinal), PageWait, $"the detail of {name}");
    }

    private static void ClickMenuItem(BastionApp app, string buttonId, string itemId)
    {
        app.ClickId(buttonId);
        app.ClickMenuItem(app.WaitFor(() => app.FindInAnyWindow(window => window.FindFirstDescendant(condition => condition.ByAutomationId(itemId))), PageWait, $"the menu item {itemId}"), itemId);
    }

    private static void StartAdd(BastionApp app)
    {
        app.ClickId(app.TryFind("SubsAdd") != null ? "SubsAdd" : "SubsEmptyAdd");
        app.Find("SubsName", PageWait);
    }

    private static void SetReminders(BastionApp app, bool seven, bool three, bool one, bool sameDay)
    {
        app.SetToggle(app.Find("SubsRemindSeven"), seven);
        app.SetToggle(app.Find("SubsRemindThree"), three);
        app.SetToggle(app.Find("SubsRemindOne"), one);
        app.SetToggle(app.Find("SubsRemindSame"), sameDay);
    }

    /// <summary>
    /// The cycle choice in the editor: one of the named ones, or "Every…" with a number and
    /// a unit.
    /// </summary>
    private static void ChooseCycle(StepContext context, BastionApp app, string cycleKey, int every = 0, string unitKey = "")
    {
        app.Choose(app.Find("SubsCycle"), context.Text(cycleKey));

        if (every <= 0)
            return;

        app.Type(app.Find("SubsEvery", PageWait), every.ToString(CultureInfo.InvariantCulture));
        app.Choose(app.Find("SubsUnit"), context.Text(unitKey));
    }

    private static void Save(StepContext context, BastionApp app, string name)
    {
        app.ClickId("SubsEditorSave");
        app.WaitUntil(() => app.TryFind("SubsEditorSave") == null || app.TryFind("SubsEditorError") != null, PageWait, "the editor to save");
        context.Check(app.TryFind("SubsEditorSave") == null, $"The editor refused to save {name}: {AllText(app, "SubsEditorError")}");
        BackToList(app);
        context.Eventually(() => RowNames(app).Contains(name, StringComparer.Ordinal), PageWait, $"{name} in the list");
    }

    private static void AddSimple(StepContext context, BastionApp app, string name, string amount, string currency, Action chooseCycle, DateTime nextDue)
    {
        StartAdd(app);
        app.Type(app.Find("SubsName"), name);
        app.Type(app.Find("SubsAmount"), amount);
        app.Choose(app.Find("SubsCurrency"), currency);
        chooseCycle();
        DatePicker.Choose(app, "SubsNextDue", nextDue);
        SetReminders(app, false, false, false, false);
        Save(context, app, name);
    }

    private static Task AddWithEveryField(StepContext context)
    {
        context.CloseApp();
        Seed.Remove(PersonalFolders.Subscriptions());
        BastionApp app = Open(context);
        app.Find("SubsEmptyAdd", PageWait);
        app.Find("SubsEmptyImport");
        context.Pass("the empty page offers Add and Import");

        StartAdd(app);
        app.Type(app.Find("SubsName"), StreamName);
        app.Type(app.Find("SubsAmount"), "15.99");
        app.Choose(app.Find("SubsCurrency"), "USD");
        ChooseCycle(context, app, "Subscriptions_CycleMonthly");
        DatePicker.Choose(app, "SubsNextDue", DateTime.Today.AddDays(3));
        DatePicker.Choose(app, "SubsStartDate", DateTime.Today.AddDays(-60));
        app.Choose(app.Find("SubsStatusChoice"), context.Text("Subscriptions_StatusActive"));
        app.Choose(app.Find("SubsCategory"), "Entertainment");
        app.Type(app.Find("SubsPayment"), "Visa ending 4242");
        app.SetToggle(app.Find("SubsRenews"), true);
        SetReminders(app, false, true, false, false);
        app.Type(app.Find("SubsManage"), "https://stream.example.test/account");
        app.Type(app.Find("SubsNotes"), "Added by the E2E runner.");
        AutomationElement vaultItem = app.Find("SubsVaultItem");
        app.Click(vaultItem);
        AutomationElement? mail = app.FindInAnyWindow(window => window.FindAllDescendants(condition => condition.ByControlType(ControlType.ListItem)).FirstOrDefault(item => Name(item).Contains("E2E Mail", StringComparison.Ordinal)));

        if (mail != null)
        {
            app.Click(mail);
            context.Pass("the subscription links to the vault item E2E Mail");
        }
        else
        {
            // The list is already open from the search above, so pick "None" from it.
            string none = context.Text("Subscriptions_VaultNone");
            app.Click(app.WaitFor(() => app.FindInAnyWindow(window => window.FindFirstDescendant(condition => condition.ByControlType(ControlType.ListItem).And(condition.ByName(none)))), null, $"the option '{none}'"));
            context.Note("no vault item to link: the vault is locked or empty");
        }

        Save(context, app, StreamName);
        OpenRow(context, app, StreamName);
        string amount = AllText(app, "SubsDetailAmount");
        context.Check(amount.Contains(Money(15.99), StringComparison.Ordinal) && amount.Contains("USD", StringComparison.Ordinal), $"The detail shows the amount as '{amount}'.");
        string next = AllText(app, "SubsDetailNext");
        context.Check(next.Contains(LongDate(DateTime.Today.AddDays(3)), StringComparison.Ordinal), $"The detail shows the next charge as '{next}'.");
        context.Check(Shows(app, "Visa ending 4242") && Shows(app, "Entertainment"), "The detail does not show the payment label and the category.");
        context.Pass($"the detail shows {amount} and {next}");
        BackToList(app);
        return Task.CompletedTask;
    }

    private static Task EachCycle(StepContext context)
    {
        BastionApp app = Ready(context);
        DateTime soon = DateTime.Today.AddDays(10);
        AddSimple(context, app, WeeklyName, "2.00", "USD", () => ChooseCycle(context, app, "Subscriptions_CycleWeekly"), soon);
        AddSimple(context, app, QuarterlyName, "30.00", "USD", () => ChooseCycle(context, app, "Subscriptions_CycleChoiceQuarterly"), soon);
        AddSimple(context, app, YearlyName, "120.00", "EUR", () => ChooseCycle(context, app, "Subscriptions_CycleYearly"), soon);
        AddSimple(context, app, TenDaysName, "1.00", "USD", () => ChooseCycle(context, app, "Subscriptions_CycleChoiceEvery", 10, "Subscriptions_UnitDays"), soon);
        AddSimple(context, app, FortnightName, "5.00", "USD", () => ChooseCycle(context, app, "Subscriptions_CycleChoiceEvery", 2, "Subscriptions_UnitWeeks"), soon);
        AddSimple(context, app, HalfYearName, "60.00", "EUR", () => ChooseCycle(context, app, "Subscriptions_CycleChoiceEvery", 6, "Subscriptions_UnitMonths"), soon);

        (string Name, string Cycle)[] expected =
        [
            (WeeklyName, context.Text("Subscriptions_CycleWeekly")),
            (QuarterlyName, context.Text("Subscriptions_CycleChoiceQuarterly")),
            (YearlyName, context.Text("Subscriptions_CycleYearly")),
            (TenDaysName, context.Text("Subscriptions_CycleEveryDays", 10)),
            (FortnightName, context.Text("Subscriptions_CycleEveryWeeks", 2)),
            (HalfYearName, context.Text("Subscriptions_CycleEveryMonths", 6)),
        ];

        foreach ((string name, string cycle) in expected)
        {
            string row = string.Join(" ", app.Texts(app.Find("SubsRow", name, PageWait)));
            context.Check(row.Contains(cycle, StringComparison.Ordinal), $"The row of {name} does not say '{cycle}': {row}");
        }

        context.Pass("each cycle shows on its row");
        return Task.CompletedTask;
    }

    private static void ExpectNear(StepContext context, string text, double expected, string what)
    {
        IReadOnlyList<double> numbers = Numbers(text.Replace(CultureInfo.CurrentCulture.NumberFormat.NumberGroupSeparator, string.Empty, StringComparison.Ordinal));
        context.Check(numbers.Any(number => Math.Abs(number - expected) <= Tolerance), $"{what}: expected about {expected:0.00}, the page shows '{text}'.");
        context.Pass($"{what}: {expected:0.00}");
    }

    private static Task Totals(StepContext context)
    {
        BastionApp app = Ready(context);
        double usdMonthly = 15.99 + (2.00 * DaysInYear / 7 / 12) + (30.00 / 3) + (1.00 * DaysInYear / 10 / 12) + (5.00 * DaysInYear / 14 / 12);
        double eurMonthly = (120.00 / 12) + (60.00 / 6);
        string monthly = AllText(app, "SubsMonthly") + " " + AllText(app, "SubsMonthlyDetail");
        string yearly = AllText(app, "SubsYearly");
        context.Note($"monthly: {monthly}; yearly: {yearly}");
        context.Check(monthly.Contains("USD", StringComparison.Ordinal) && monthly.Contains("EUR", StringComparison.Ordinal), $"The monthly total is not shown per currency: '{monthly}'.");
        ExpectNear(context, monthly, usdMonthly, "the monthly total in USD");

        // With a home currency from the Windows region and no EUR rate, the card asks for the
        // rate; without a home currency it lists the EUR total beside the USD one.
        if (monthly.Contains(context.Text("Subscriptions_AddRateForTotal", "EUR"), StringComparison.Ordinal))
            context.Pass("the card asks for the missing EUR rate");
        else
            ExpectNear(context, monthly, eurMonthly, "the monthly total in EUR");

        ExpectNear(context, yearly + " " + monthly, usdMonthly * 12, "the yearly total in USD");
        string active = AllText(app, "SubsActiveCount");
        context.Check(active.Contains('7', StringComparison.Ordinal), $"The number active is shown as '{active}'.");

        context.Note("a home currency with a typed-in rate");
        ClickMenuItem(app, "SubsMore", "SubsHomeCurrency");
        AppDialog dialog = app.WaitForDialog();
        app.SetToggle(app.Find("SubsHomeEnabled"), true);
        app.Choose(app.Find("SubsHomeCurrencyChoice"), "USD");
        app.Type(app.Find("SubsRate", PageWait), "1.10");
        dialog.Confirm();
        string includes = context.Text("Subscriptions_Includes", string.Empty).Trim();
        context.Eventually(() => AllText(app, "SubsMonthlyDetail").Contains(includes, StringComparison.Ordinal), PageWait, "a total in the home currency");
        ExpectNear(context, AllText(app, "SubsMonthly") + " " + AllText(app, "SubsMonthlyDetail"), usdMonthly + (eurMonthly * 1.10), "the monthly total in USD at 1 EUR = 1.10 USD");

        ClickMenuItem(app, "SubsMore", "SubsHomeCurrency");
        dialog = app.WaitForDialog();
        app.SetToggle(app.Find("SubsHomeEnabled"), false);
        dialog.Confirm();
        return Task.CompletedTask;
    }

    private static Task CardRefused(StepContext context)
    {
        BastionApp app = Ready(context);
        StartAdd(app);
        app.Type(app.Find("SubsName"), "E2E Card test");
        app.Type(app.Find("SubsAmount"), "1.00");
        DatePicker.Choose(app, "SubsNextDue", DateTime.Today.AddDays(5));
        string card = string.Join(" ", "41" + "11", "1111", "11" + "11", "1111");
        app.TypeSecret(app.Find("SubsPayment"), card);
        string reason = context.Text("Subscriptions_CardNumber").Split(',')[0];
        context.Eventually(() => AllText(app, "SubsPaymentError").Contains(reason, StringComparison.Ordinal) || Shows(app, reason), PageWait, "the card number to be refused");
        app.ClickId("SubsEditorSave");
        Thread.Sleep(1000);
        context.Check(app.TryFind("SubsEditorSave") != null, "The subscription was saved with a full card number.");
        context.Pass("a full card number is refused and the reason shown");
        app.ClickId("SubsEditorCancel");
        context.Check(!RowNames(app).Contains("E2E Card test", StringComparer.Ordinal), "The refused subscription is in the list.");
        return Task.CompletedTask;
    }

    private static Task MonthEnd(StepContext context)
    {
        BastionApp app = Ready(context);
        int year = DateTime.Today.Month == 1 && DateTime.Today.Day <= 31 ? DateTime.Today.Year : DateTime.Today.Year + 1;
        DateTime lastOfJanuary = new DateTime(year, 1, 31);
        DateTime february = new DateTime(year, 2, DateTime.DaysInMonth(year, 2));
        AddSimple(context, app, MonthEndName, "9.00", "USD", () => ChooseCycle(context, app, "Subscriptions_CycleMonthly"), lastOfJanuary);
        OpenRow(context, app, MonthEndName);
        app.ClickId("SubsMarkPaid");
        string expected = context.Text("Subscriptions_MarkedPaid", LongDate(february));
        context.Eventually(() => AllText(app, "SubsDetailStatus").Contains(expected, StringComparison.Ordinal), PageWait, $"'{expected}'");
        context.Check(AllText(app, "SubsDetailNext").Contains(LongDate(february), StringComparison.Ordinal), $"The next charge shows as '{AllText(app, "SubsDetailNext")}'.");
        context.Pass($"the charge due {LongDate(lastOfJanuary)} moved to {LongDate(february)}");
        BackToList(app);
        return Task.CompletedTask;
    }

    private static Task PaymentsAndPrices(StepContext context)
    {
        BastionApp app = Ready(context);
        OpenRow(context, app, StreamName);
        DateTime due = DateTime.Today.AddDays(3);

        app.ClickId("SubsSkip");
        context.Eventually(() => AllText(app, "SubsDetailStatus").Contains(context.Text("Subscriptions_SkippedCharge", LongDate(due.AddMonths(1))), StringComparison.Ordinal), PageWait, "the skip message");
        app.ClickId("SubsMarkPaid");
        context.Eventually(() => AllText(app, "SubsDetailStatus").Contains(context.Text("Subscriptions_MarkedPaid", LongDate(due.AddMonths(2))), StringComparison.Ordinal), PageWait, "the paid message");
        string payments = AllText(app, "SubsPayments");
        context.Check(payments.Contains(context.Text("Subscriptions_PaymentSkipped"), StringComparison.Ordinal) && payments.Contains(context.Text("Subscriptions_PaymentPaid"), StringComparison.Ordinal), $"The payment history does not list the skip and the payment: '{payments}'.");
        context.Pass("Skip and Mark as paid are in the payment history");

        app.ClickId("SubsEdit");
        app.Type(app.Find("SubsAmount", PageWait), "17.49");
        app.ClickId("SubsEditorSave");
        app.WaitUntil(() => app.TryFind("SubsEditorSave") == null, PageWait, "the editor to save");
        AutomationElement? detail = app.TryFind("SubsDetailTitle");

        if (detail == null)
            OpenRow(context, app, StreamName);

        string prices = AllText(app, "SubsPriceChanges");
        context.Check(prices.Contains(Money(15.99), StringComparison.Ordinal) && prices.Contains(Money(17.49), StringComparison.Ordinal), $"The price history does not show 15.99 to 17.49: '{prices}'.");
        context.Pass("the new amount is recorded as a price change");
        BackToList(app);
        return Task.CompletedTask;
    }

    private static Task CancelKeeps(StepContext context)
    {
        BastionApp app = Ready(context);
        OpenRow(context, app, YearlyName);
        app.ClickId("SubsCancel");
        AppDialog dialog = app.WaitForDialog();
        dialog.Confirm();
        string ends = LongDate(DateTime.Today.AddDays(10));
        context.Eventually(() => AllText(app, "SubsDetailStatus").Contains(context.Text("Subscriptions_CancelledMessage", ends), StringComparison.Ordinal), PageWait, "the cancelled message");
        BackToList(app);
        string row = string.Join(" ", app.Texts(app.Find("SubsRow", YearlyName, PageWait)));
        context.Check(row.Contains(context.Text("Subscriptions_StatusCancelled"), StringComparison.Ordinal), $"The cancelled subscription's row is '{row}'.");
        context.Pass($"the cancelled subscription stays in the list until {ends}");
        return Task.CompletedTask;
    }

    private static Task CalendarAndInsights(StepContext context)
    {
        BastionApp app = Ready(context);
        DateTime due = DateTime.Today.AddDays(10);
        app.ClickId("SubsViewCalendar");
        app.Find("SubsCalendar", PageWait);

        if (due.Month != DateTime.Today.Month)
            app.ClickId("SubsNextMonth");

        string dayName = due.ToString("D", CultureInfo.CurrentCulture);
        app.Click(app.Find("SubsDay", dayName, PageWait));
        context.Eventually(() => Shows(app, WeeklyName) && Shows(app, context.Text("Subscriptions_DayRenewal", "\u0001").Split('\u0001')[0]), PageWait, "the day panel to list the renewals");
        context.Pass($"the day panel for {dayName} lists its renewals");

        // An earlier step marked a charge of this one as paid, so it is among today's.
        app.ClickId("SubsViewPayments");
        app.Click(app.Find("SubsPeriod", context.Text("Subscriptions_PaymentsToday"), PageWait));
        context.Eventually(() => AllText(app, "SubsPaymentsTitle").Contains(context.Text("Subscriptions_PaymentsToday"), StringComparison.Ordinal), PageWait, "today's payments");
        app.Find("SubsPayment", StreamName, PageWait);
        app.Type(app.Find("SubsPaymentSearch"), "no such name");
        context.Eventually(() => AllText(app, "SubsPaymentsEmpty").Contains(context.Text("Subscriptions_PaymentsNoMatch"), StringComparison.Ordinal), PageWait, "the search to find nothing");
        app.Type(app.Find("SubsPaymentSearch"), StreamName);
        app.Click(app.Find("SubsPayment", StreamName, PageWait));
        app.Find("SubsDetailTitle", PageWait);
        BackToList(app);
        context.Pass("Payments lists what was paid today, searches it and opens the subscription");

        app.ClickId("SubsViewInsights");
        context.Eventually(() => AllText(app, "SubsCategorySpend").Contains("Entertainment", StringComparison.Ordinal), PageWait, "spending by category");
        context.Eventually(() => AllText(app, "SubsTimeline").Contains(WeeklyName, StringComparison.Ordinal), PageWait, "the next 30 days");
        context.Pass("Insights shows spending by category and the next 30 days");
        app.ClickId("SubsViewList");
        return Task.CompletedTask;
    }

    private static Task CsvRoundTrip(StepContext context)
    {
        BastionApp app = Ready(context);
        string folder = context.Paths.WorkPath("subscriptions");
        Directory.CreateDirectory(folder);
        Seed.GiveToUser(folder);
        string csv = Path.Join(folder, "e2e-subscriptions.csv");
        Seed.Remove(csv);
        List<string> before = RowNames(app);

        ClickMenuItem(app, "SubsMore", "SubsExportCsv");
        FilePicker.Choose(app, csv);
        context.Eventually(() => File.Exists(csv), PageWait, "the CSV file");
        string text = File.ReadAllText(csv);
        context.Check(before.All(name => text.Contains(name, StringComparison.Ordinal)), "The CSV does not hold every subscription.");
        context.Pass($"{before.Count} subscriptions exported");

        context.CloseApp();
        string aside = PersonalFolders.Subscriptions() + "-e2e-aside";
        Seed.Remove(aside);
        Directory.Move(PersonalFolders.Subscriptions(), aside);

        try
        {
            app = Open(context);
            app.ClickId("SubsEmptyImport", PageWait);
            app.ClickId("SubsImportChoose", PageWait);
            FilePicker.Choose(app, csv);
            app.Find("SubsImportSummary", PageWait);
            app.ClickId("PrimaryButton", PageWait);
            context.Eventually(() => RowNames(app).Count == before.Count, PageWait, "the imported subscriptions");
            context.Check(before.All(name => RowNames(app).Contains(name, StringComparer.Ordinal)), "An exported subscription is missing after the import.");
            context.Pass($"the {before.Count} subscriptions came back from the CSV");
        }
        catch
        {
            context.CloseApp();
            Seed.Remove(PersonalFolders.Subscriptions());
            Directory.Move(aside, PersonalFolders.Subscriptions());
            throw;
        }

        Seed.Remove(aside);
        return Task.CompletedTask;
    }

    private static Task FileOnDisk(StepContext context)
    {
        context.CloseApp();
        string file = Path.Join(PersonalFolders.Subscriptions(), "subscriptions.dat");
        context.Check(File.Exists(file), $"{file} is missing.");
        byte[] bytes = File.ReadAllBytes(file);

        foreach (string name in new[] { StreamName, WeeklyName, "Visa ending 4242", "Entertainment" })
        {
            bool found = bytes.AsSpan().IndexOf(Encoding.UTF8.GetBytes(name)) >= 0 || bytes.AsSpan().IndexOf(Encoding.Unicode.GetBytes(name)) >= 0;
            context.Check(!found, $"'{name}' can be read in {file}.");
        }

        context.Check(bytes.Length > 20 && bytes[0] == 1 && bytes[1] == 0 && bytes[2] == 0 && bytes[3] == 0, "The file does not start like a Windows data protection blob.");
        context.Check(string.Equals(PersonalFolders.Owner(file), PersonalFolders.UserSid(), StringComparison.OrdinalIgnoreCase), "The subscriptions file does not belong to the signed-in user.");
        context.Pass("the file is protected by Windows for the user, with no readable names");

        context.Note("damage the file");
        byte[] damaged = (byte[])bytes.Clone();
        damaged[damaged.Length / 2] ^= 0xFF;
        damaged[damaged.Length - 1] ^= 0xFF;
        File.WriteAllBytes(file, damaged);

        string folder = PersonalFolders.Subscriptions();

        try
        {
            BastionApp app = Open(context);
            string resetTitle = context.Text("Notice_ResetTitle");
            string what = context.Text("Data_Subscriptions");
            context.Eventually(() => app.TryFind("StartupNotice") is AutomationElement notice && app.Texts(notice) is IReadOnlyList<string> texts && texts.Contains(resetTitle, StringComparer.Ordinal) && texts.Any(text => text.Contains(what, StringComparison.Ordinal)), PageWait, "the notice that the subscriptions were reset");
            context.Check(RowNames(app).Count == 0, "Rows show from a damaged file.");
            context.CloseApp();
            string[] aside = Directory.GetFiles(folder, "subscriptions.dat.unreadable-*");
            context.Check(aside.Length == 1, $"Expected one damaged file set aside in {folder}, found {aside.Length}.");
            context.Check(File.ReadAllBytes(aside[0]).AsSpan().SequenceEqual(damaged), "The damaged file set aside is not the damaged file byte for byte.");
            context.Pass("a damaged file is set aside unchanged, the page starts empty and the notice says the subscriptions were reset");
        }
        finally
        {
            context.CloseApp();

            foreach (string aside in Directory.GetFiles(folder, "subscriptions.dat.unreadable-*"))
                File.Delete(aside);

            File.WriteAllBytes(file, bytes);
        }

        BastionApp again = Open(context);
        context.Eventually(() => RowNames(again).Contains(StreamName, StringComparer.Ordinal), PageWait, "the subscriptions back from the original file");
        return Task.CompletedTask;
    }

    private static Task RemindersDueToday(StepContext context)
    {
        BastionApp app = Ready(context);

        StartAdd(app);
        app.Type(app.Find("SubsName"), TrialName);
        app.Type(app.Find("SubsAmount"), "8.00");
        app.Choose(app.Find("SubsCurrency"), "USD");
        ChooseCycle(context, app, "Subscriptions_CycleMonthly");
        app.Choose(app.Find("SubsStatusChoice"), context.Text("Subscriptions_StatusFreeTrial"));
        DatePicker.Choose(app, "SubsTrialEnds", DateTime.Today.AddDays(1));
        AutomationElement? nextDue = app.TryFind("SubsNextDue");

        if (nextDue != null && nextDue.IsEnabled)
            DatePicker.Choose(app, "SubsNextDue", DateTime.Today.AddDays(1));

        SetReminders(app, false, false, true, false);
        Save(context, app, TrialName);

        AddSimple(context, app, RenewalName, "4.00", "USD", () => ChooseCycle(context, app, "Subscriptions_CycleMonthly"), DateTime.Today.AddDays(3));
        OpenRow(context, app, RenewalName);
        app.ClickId("SubsEdit");
        SetReminders(app, false, true, false, false);
        app.ClickId("SubsEditorSave");
        app.WaitUntil(() => app.TryFind("SubsEditorSave") == null, PageWait, "the editor to save");
        BackToList(app);

        string trialRow = string.Join(" ", app.Texts(app.Find("SubsRow", TrialName, PageWait)));
        context.Check(trialRow.Contains(context.Text("Subscriptions_TrialEndsTomorrow"), StringComparison.Ordinal), $"The trial's row is '{trialRow}'.");
        context.Pass("the trial ending tomorrow and the renewal in 3 days are saved with reminders for today");
        context.CloseApp();
        return Task.CompletedTask;
    }
    #endregion
}
