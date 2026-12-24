namespace Bastion.Core.Models;

public sealed record SubscriptionPriceChange(DateOnly ChangedOn, decimal From, decimal To);
