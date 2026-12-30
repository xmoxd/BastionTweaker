using System.Globalization;
using System.Text;
using Bastion.Core.Enums;
using Bastion.Core.Models;

namespace Bastion.Core.Services;

/// <summary>
/// Subscriptions as CSV (RFC 4180: comma-separated, fields with commas, quotes or line
/// breaks in double quotes). Text that a spreadsheet would run as a formula (starting
/// with =, +, -, @, a tab or a carriage return) is written with a leading apostrophe and
/// read back without it. Reading is strict: each line is checked by
/// <see cref="SubscriptionRules"/> and a line that fails is reported, not guessed at.
///
/// Column names are matched without regard to case, spaces, hyphens or underscores, so
/// "Next due" finds NextDue. Text whose first row holds a tab is read as rows copied from a
/// spreadsheet, with tabs between the fields.
/// </summary>
public static class SubscriptionCsv
{
    #region Constants
    public const int MaximumCharacters = 4 * 1024 * 1024;
    private const string DateFormat = "yyyy-MM-dd";
    #endregion

    #region Static Fields
    private static readonly string[] columns = ["Name", "Amount", "Currency", "Cycle", "Every", "NextDue", "StartDate", "Status", "TrialEnds", "Category", "PaymentMethod", "RenewsAutomatically", "Reminders", "ManageUrl", "Notes"];
    private static readonly string[] required = ["Name", "Amount", "Currency", "NextDue"];
    private static readonly string[] draftRequired = ["Name", "Currency"];

    /// <summary>
    /// The next due date a draft carries until the person picks one. It is inside the years
    /// <see cref="SubscriptionRules"/> accepts, so the other checks still run on the row.
    /// </summary>
    private static readonly DateOnly placeholderDue = new DateOnly(2000, 1, 1);
    private static readonly char[] formulaStarts = ['=', '+', '-', '@', '\t', '\r'];
    #endregion

    #region Static Methods
    public static string Export(IEnumerable<Subscription> subscriptions)
    {
        StringBuilder builder = new StringBuilder();
        builder.Append(string.Join(',', columns)).Append("\r\n");

        foreach (Subscription subscription in subscriptions)
        {
            string[] fields =
            [
                subscription.Name,
                subscription.Amount.ToString("0.00##", CultureInfo.InvariantCulture),
                subscription.Currency,
                subscription.Cycle.Unit.ToString().ToLowerInvariant(),
                subscription.Cycle.Every.ToString(CultureInfo.InvariantCulture),
                subscription.NextDue.ToString(DateFormat, CultureInfo.InvariantCulture),
                subscription.StartDate?.ToString(DateFormat, CultureInfo.InvariantCulture) ?? string.Empty,
                subscription.Status.ToString(),
                subscription.TrialEndsOn?.ToString(DateFormat, CultureInfo.InvariantCulture) ?? string.Empty,
                subscription.Category,
                subscription.PaymentMethod,
                subscription.RenewsAutomatically ? "yes" : "no",
                string.Join(';', subscription.Reminders),
                subscription.ManageUrl,
                subscription.Notes
            ];

            builder.Append(string.Join(',', fields.Select(Quote))).Append("\r\n");
        }

        return builder.ToString();
    }

    /// <summary>
    /// A file to start from: the column names and one example row.
    /// </summary>
    public static string Template()
    {
        Subscription example = new Subscription
        {
            Name = "Contoso Stream",
            Amount = 9.99m,
            Currency = "USD",
            Cycle = BillingCycle.Monthly,
            NextDue = new DateOnly(2027, 1, 31),
            AnchorDay = 31,
            Category = "Streaming",
            PaymentMethod = "Visa ending 4242",
            Reminders = [3],
            ManageUrl = "https://www.contoso.com/account"
        };

        return Export([example]);
    }

    /// <summary>
    /// Reads every row for the import preview. Only Name and Currency must be named in the
    /// first row; an empty amount or next due date makes a draft that needs it, and any
    /// other mistake makes a draft with its <see cref="SubscriptionDraft.Problem"/>.
    /// </summary>
    public static CsvDraftResult ReadDrafts(string text)
    {
        List<SubscriptionDraft> drafts = [];

        if (text.Length > MaximumCharacters)
            return new CsvDraftResult(drafts, "The text is larger than Bastion reads.");

        List<(int Line, List<string> Fields)> rows;

        try
        {
            rows = Parse(text, DelimiterOf(text));
        }
        catch (FormatException exception)
        {
            return new CsvDraftResult(drafts, exception.Message);
        }

        if (rows.Count < 2)
            return new CsvDraftResult(drafts, "There are no rows under the column names.");

        Dictionary<string, int> positions = Positions(rows[0].Fields);
        string[] missing = [.. draftRequired.Where(name => !positions.ContainsKey(name))];

        if (missing.Length > 0)
            return new CsvDraftResult(drafts, $"The first row must name the columns; missing: {string.Join(", ", missing)}.");

        foreach ((int line, List<string> fields) in rows.Skip(1))
        {
            if (fields.All(string.IsNullOrWhiteSpace))
                continue;

            if (drafts.Count >= SubscriptionRules.MaximumSubscriptions)
                break;

            string Field(string name)
            {
                return positions.TryGetValue(name, out int index) && index < fields.Count ? Unquote(fields[index]).Trim() : string.Empty;
            }

            string? problem = TryRead(Field, true, out Subscription? subscription, out bool needsAmount, out bool needsNextDue);

            if (subscription == null)
            {
                Subscription named = new Subscription { Name = Field("Name"), Currency = Field("Currency").ToUpperInvariant() };
                drafts.Add(new SubscriptionDraft(line, named, false, false, problem));
                continue;
            }

            List<string> rules = SubscriptionRules.Problems(subscription);
            drafts.Add(new SubscriptionDraft(line, subscription, needsAmount, needsNextDue, rules.Count > 0 ? rules[0] : null));
        }

        if (drafts.Count == 0)
            return new CsvDraftResult(drafts, "There are no rows under the column names.");

        return new CsvDraftResult(drafts, null);
    }

    public static CsvImportResult Import(string text)
    {
        List<Subscription> subscriptions = [];
        List<(int Line, string Problem)> problems = [];

        if (text.Length > MaximumCharacters)
            return new CsvImportResult(subscriptions, [(0, "The file is larger than Bastion reads.")]);

        List<(int Line, List<string> Fields)> rows;

        try
        {
            rows = Parse(text, DelimiterOf(text));
        }
        catch (FormatException exception)
        {
            return new CsvImportResult(subscriptions, [(0, exception.Message)]);
        }

        if (rows.Count == 0)
            return new CsvImportResult(subscriptions, [(0, "The file is empty.")]);

        Dictionary<string, int> positions = Positions(rows[0].Fields);
        string[] missing = [.. required.Where(name => !positions.ContainsKey(name))];

        if (missing.Length > 0)
            return new CsvImportResult(subscriptions, [(1, $"The first line must name the columns; missing: {string.Join(", ", missing)}.")]);

        foreach ((int line, List<string> fields) in rows.Skip(1))
        {
            if (fields.All(string.IsNullOrWhiteSpace))
                continue;

            if (subscriptions.Count >= SubscriptionRules.MaximumSubscriptions)
            {
                problems.Add((line, $"Only the first {SubscriptionRules.MaximumSubscriptions} subscriptions are read."));
                break;
            }

            string Field(string name)
            {
                return positions.TryGetValue(name, out int index) && index < fields.Count ? Unquote(fields[index]).Trim() : string.Empty;
            }

            string? problem = TryRead(Field, false, out Subscription? subscription, out _, out _);

            if (subscription == null)
            {
                problems.Add((line, problem!));
                continue;
            }

            List<string> rules = SubscriptionRules.Problems(subscription);

            if (rules.Count > 0)
                problems.Add((line, rules[0]));
            else
                subscriptions.Add(subscription);
        }

        return new CsvImportResult(subscriptions, problems);
    }

    /// <summary>
    /// Reads one row. With <paramref name="allowMissing"/> an empty amount reads as zero and
    /// an empty next due date as <see cref="placeholderDue"/>, and the flags say so.
    /// </summary>
    private static string? TryRead(Func<string, string> field, bool allowMissing, out Subscription? subscription, out bool needsAmount, out bool needsNextDue)
    {
        subscription = null;
        string amountText = field("Amount");
        string dueText = field("NextDue");
        needsAmount = allowMissing && amountText.Length == 0;
        needsNextDue = allowMissing && dueText.Length == 0;
        decimal amount = 0;
        DateOnly nextDue = placeholderDue;

        if (!needsAmount && !decimal.TryParse(amountText, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out amount))
            return "The amount is not a number such as 9.99.";

        if (!needsNextDue && !DateOnly.TryParseExact(dueText, DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out nextDue))
            return "The next due date must look like 2027-01-31.";

        CycleUnit unit = CycleUnit.Month;
        string cycleText = field("Cycle");

        if (cycleText.Length > 0 && !TryParseCycle(cycleText, out unit))
            return "The cycle must be day, week, month or year.";

        int every = 1;
        string everyText = field("Every");

        if (everyText.Length > 0 && !int.TryParse(everyText, NumberStyles.None, CultureInfo.InvariantCulture, out every))
            return "\"Every\" must be a whole number.";

        SubscriptionStatus status = SubscriptionStatus.Active;
        string statusText = field("Status");

        if (statusText.Length > 0 && (!Enum.TryParse(statusText, true, out status) || !Enum.IsDefined(status) || int.TryParse(statusText, out _)))
            return "The status must be Active, FreeTrial, Paused, Cancelled or Expired.";

        if (!TryParseOptionalDate(field("StartDate"), out DateOnly? start) || !TryParseOptionalDate(field("TrialEnds"), out DateOnly? trialEnds))
            return "Dates must look like 2027-01-31.";

        string renews = field("RenewsAutomatically");
        List<int> reminders = [];

        foreach (string part in field("Reminders").Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (!int.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out int days))
                return "Reminders are days before, such as 7;3;1;0.";

            reminders.Add(days);
        }

        subscription = new Subscription
        {
            Name = field("Name"),
            Amount = amount,
            Currency = field("Currency").ToUpperInvariant(),
            Cycle = new BillingCycle(unit, every),
            NextDue = nextDue,
            AnchorDay = nextDue.Day,
            StartDate = start,
            Status = status,
            TrialEndsOn = trialEnds,
            Category = field("Category"),
            PaymentMethod = field("PaymentMethod"),
            RenewsAutomatically = renews.Length == 0 || string.Equals(renews, "yes", StringComparison.OrdinalIgnoreCase) || string.Equals(renews, "true", StringComparison.OrdinalIgnoreCase),
            Reminders = reminders,
            ManageUrl = field("ManageUrl"),
            Notes = field("Notes")
        };

        return null;
    }

    private static Dictionary<string, int> Positions(List<string> header)
    {
        Dictionary<string, int> positions = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        for (int index = 0; index < header.Count; index++)
            positions.TryAdd(ColumnKey(header[index]), index);

        return positions;
    }

    private static string ColumnKey(string name)
    {
        return new string([.. name.Where(character => !char.IsWhiteSpace(character) && character != '-' && character != '_')]);
    }

    /// <summary>
    /// A tab in the first row means the rows were copied from a spreadsheet.
    /// </summary>
    private static char DelimiterOf(string text)
    {
        int end = text.IndexOf('\n', StringComparison.Ordinal);
        string first = end < 0 ? text : text[..end];
        return first.Contains('\t', StringComparison.Ordinal) ? '\t' : ',';
    }

    private static bool TryParseCycle(string text, out CycleUnit unit)
    {
        string singular = text.TrimEnd('s', 'S');
        unit = CycleUnit.Month;

        if (string.Equals(singular, "daily", StringComparison.OrdinalIgnoreCase))
        {
            unit = CycleUnit.Day;
            return true;
        }

        return Enum.TryParse(singular, true, out unit) && Enum.IsDefined(unit) && !int.TryParse(singular, out _);
    }

    private static bool TryParseOptionalDate(string text, out DateOnly? date)
    {
        date = null;

        if (text.Length == 0)
            return true;

        if (!DateOnly.TryParseExact(text, DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateOnly parsed))
            return false;

        date = parsed;
        return true;
    }

    private static string Quote(string value)
    {
        string safe = value.Length > 0 && formulaStarts.Contains(value[0]) ? "'" + value : value;

        if (safe.IndexOfAny([',', '"', '\r', '\n']) < 0)
            return safe;

        return "\"" + safe.Replace("\"", "\"\"", StringComparison.Ordinal) + "\"";
    }

    private static string Unquote(string value)
    {
        return value.Length > 1 && value[0] == '\'' && formulaStarts.Contains(value[1]) ? value[1..] : value;
    }

    /// <summary>
    /// The rows of an RFC 4180 file, each with the line it started on. The
    /// <paramref name="delimiter"/> is a comma, or a tab for rows copied from a spreadsheet.
    /// </summary>
    private static List<(int Line, List<string> Fields)> Parse(string text, char delimiter)
    {
        List<(int Line, List<string> Fields)> rows = [];
        List<string> fields = [];
        StringBuilder field = new StringBuilder();
        bool quoted = false;
        bool fieldStarted = false;
        int line = 1;
        int rowLine = 1;
        int index = text.Length > 0 && text[0] == '\uFEFF' ? 1 : 0;

        for (; index < text.Length; index++)
        {
            char character = text[index];

            if (quoted)
            {
                if (character == '"')
                {
                    if (index + 1 < text.Length && text[index + 1] == '"')
                    {
                        field.Append('"');
                        index++;
                    }
                    else
                    {
                        quoted = false;
                    }
                }
                else
                {
                    if (character == '\n')
                        line++;

                    field.Append(character);
                }

                continue;
            }

            if (character == delimiter)
            {
                fields.Add(field.ToString());
                field.Clear();
                fieldStarted = false;
                continue;
            }

            switch (character)
            {
                case '"' when !fieldStarted:
                    quoted = true;
                    fieldStarted = true;
                    break;
                case '\r':
                    break;
                case '\n':
                    fields.Add(field.ToString());
                    rows.Add((rowLine, fields));
                    fields = [];
                    field.Clear();
                    fieldStarted = false;
                    line++;
                    rowLine = line;
                    break;
                default:
                    field.Append(character);
                    fieldStarted = true;
                    break;
            }
        }

        if (quoted)
            throw new FormatException($"A quoted field that starts on line {rowLine} never ends.");

        if (fieldStarted || field.Length > 0 || fields.Count > 0)
        {
            fields.Add(field.ToString());
            rows.Add((rowLine, fields));
        }

        return rows;
    }
    #endregion
}
