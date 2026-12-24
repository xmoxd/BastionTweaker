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

    public static CsvImportResult Import(string text)
    {
        List<Subscription> subscriptions = [];
        List<(int Line, string Problem)> problems = [];

        if (text.Length > MaximumCharacters)
            return new CsvImportResult(subscriptions, [(0, "The file is larger than Bastion reads.")]);

        List<(int Line, List<string> Fields)> rows;

        try
        {
            rows = Parse(text);
        }
        catch (FormatException exception)
        {
            return new CsvImportResult(subscriptions, [(0, exception.Message)]);
        }

        if (rows.Count == 0)
            return new CsvImportResult(subscriptions, [(0, "The file is empty.")]);

        Dictionary<string, int> positions = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        for (int index = 0; index < rows[0].Fields.Count; index++)
            positions.TryAdd(rows[0].Fields[index].Trim(), index);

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

            string? problem = TryRead(Field, out Subscription? subscription);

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

    private static string? TryRead(Func<string, string> field, out Subscription? subscription)
    {
        subscription = null;

        if (!decimal.TryParse(field("Amount"), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out decimal amount))
            return "The amount is not a number such as 9.99.";

        if (!DateOnly.TryParseExact(field("NextDue"), DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateOnly nextDue))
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
    /// The rows of an RFC 4180 file, each with the line it started on.
    /// </summary>
    private static List<(int Line, List<string> Fields)> Parse(string text)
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

            switch (character)
            {
                case '"' when !fieldStarted:
                    quoted = true;
                    fieldStarted = true;
                    break;
                case ',':
                    fields.Add(field.ToString());
                    field.Clear();
                    fieldStarted = false;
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
