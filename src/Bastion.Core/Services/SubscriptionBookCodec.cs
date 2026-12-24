using System.Text.Json;
using System.Text.Json.Serialization;
using Bastion.Core.Enums;
using Bastion.Core.Models;
using Bastion.Core.Persistence;

namespace Bastion.Core.Services;

/// <summary>
/// The Subscriptions file's contents as JSON. Reading treats the bytes as untrusted: a
/// size limit and depth limit first, then every subscription, rate and the home currency
/// are checked, and a file that fails any check is refused whole rather than partly used.
/// Older files are brought up to date through <see cref="PersonalDataFormats.Subscriptions"/>.
/// </summary>
public static class SubscriptionBookCodec
{
    #region Constants
    public const int MaximumBytes = 16 * 1024 * 1024;
    private const int MaximumRates = 200;
    private const decimal MaximumRate = 1_000_000m;
    #endregion

    #region Static Methods
    public static byte[] Serialize(SubscriptionBook book)
    {
        return DataFileReader.Write(PersonalDataFormats.Subscriptions, book);
    }

    public static SubscriptionBook? Parse(ReadOnlySpan<byte> json, out string? problem)
    {
        problem = null;

        if (json.Length > MaximumBytes)
        {
            problem = "The subscriptions file is larger than Bastion reads.";
            return null;
        }

        DataReadResult<SubscriptionBook> read = DataFileReader.Read(PersonalDataFormats.Subscriptions, json);
        SubscriptionBook? book = read.Value;

        if (read.Outcome == DataReadOutcome.NewerVersion)
        {
            problem = "The subscriptions file was written by a newer Bastion.";
            return null;
        }

        if (book == null)
        {
            problem = "The subscriptions file is damaged.";
            return null;
        }

        problem = book == null ? "The subscriptions file is empty." : Check(book);
        return problem == null ? book : null;
    }

    private static string? Check(SubscriptionBook book)
    {
        if (book.Subscriptions == null || book.Rates == null)
            return "The subscriptions file is damaged.";

        if (book.Subscriptions.Count > SubscriptionRules.MaximumSubscriptions)
            return "The subscriptions file holds more subscriptions than Bastion keeps.";

        if (book.HomeCurrency != null && !SubscriptionRules.IsCurrencyCode(book.HomeCurrency))
            return "The home currency in the subscriptions file is not valid.";

        if (book.Rates.Count > MaximumRates || book.Rates.Any(rate => !SubscriptionRules.IsCurrencyCode(rate.Key) || rate.Value <= 0 || rate.Value > MaximumRate))
            return "An exchange rate in the subscriptions file is not valid.";

        if (book.Subscriptions.Select(subscription => subscription.Id).Distinct().Count() != book.Subscriptions.Count)
            return "The subscriptions file lists a subscription twice.";

        foreach (Subscription subscription in book.Subscriptions)
        {
            if (subscription == null || subscription.Cycle == null || subscription.Reminders == null || subscription.Payments == null || subscription.PriceChanges == null || subscription.Name == null || subscription.Currency == null || subscription.Category == null || subscription.PaymentMethod == null || subscription.ManageUrl == null || subscription.Notes == null)
                return "The subscriptions file is damaged.";

            if (SubscriptionRules.Problems(subscription).Count > 0)
                return "A subscription in the file is not valid.";
        }

        return null;
    }
    #endregion
}

[JsonSourceGenerationOptions(UseStringEnumConverter = true, MaxDepth = 16, AllowTrailingCommas = false, ReadCommentHandling = JsonCommentHandling.Disallow, NumberHandling = JsonNumberHandling.Strict)]
[JsonSerializable(typeof(SubscriptionBook))]
[JsonSerializable(typeof(List<ScheduledReminder>))]
[JsonSerializable(typeof(List<PersonalChange>))]
[JsonSerializable(typeof(List<string>))]
internal sealed partial class SubscriptionJsonContext : JsonSerializerContext
{
}
