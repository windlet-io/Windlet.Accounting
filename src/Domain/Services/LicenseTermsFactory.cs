using Domain.Aggregates.ValueObjects;

namespace Domain.Services;

public static class LicenseTermsFactory
{
    private const string FreeTrial = "freetrial";
    private const string ActiveTrader = "activetrader";
    private const string Experimental = "experimental";
    private const string Beta = "beta";

    public static LicenseTerms[] Create(string correlationId)
    {
        return
        [
            Create(correlationId,  nameof(FreeTrial)),
            Create(correlationId, nameof(ActiveTrader)),
            Create(correlationId, nameof(Experimental)),
            Create(correlationId, nameof(Beta))
        ];
    }

    private static LicenseTerms Create(string correlationId, string name)
    {
        switch (name?.ToLower())
        {
            case FreeTrial:
                return new LicenseTerms(
                    id: $"{correlationId}:{name}",
                    name: name,
                    description: "Connect TradingView to IBKR broker",
                    price: 0m,
                    currency: "GBP",
                    billingInterval: "None",
                    features: [
                        "TradingView webhooks",
                        "1 Interactive Brokers account",
                        "2 alerts",
                        "200 signals per month",
                        "Api integration",
                        "7-day signal history"
                    ],
                    popular: false,
                    enabled: false,
                    order: 1,
                    visible: false,
                    expiration: null  // permanent — no expiration
                );
            case ActiveTrader:
                return new LicenseTerms(
                    id: $"{correlationId}:{name}",
                    name: name,
                    description: "Connect TradingView to IBKR broker with no limits",
                    price: 19.99m,
                    currency: "GBP",
                    billingInterval: "Monthly",
                    features: [
                        "TradingView webhooks",
                        "Unlimited Interactive Brokers accounts",
                        "Unlimited indicators and strategies",
                        "Unlimited signals",
                        "Api integration",
                        "90 days signal history"
                    ],
                    popular: true,
                    enabled: false,
                    order: 2,
                    visible: false,
                    expiration: start => start.AddMonths(1)
                );
            case Experimental:
                return new LicenseTerms(
                    id: $"{correlationId}:{name}",
                    name: name,
                    description: "Experimental features",
                    price: 0m,
                    currency: "GBP",
                    billingInterval: "None",
                    features: [
                        "TradingView webhooks",
                        "Trading212 integration",
                        "Unlimited indicators and strategies", 
                        "Live reporting",
                        "Limited support"
                    ],
                    popular: false,
                    enabled: true,
                    order: 3,
                    visible: false,
                    expiration: null
                );
            case Beta:
                return new LicenseTerms(
                    id: $"{correlationId}:{name}",
                    name: name,
                    description: "Beta features",
                    price: 0m,
                    currency: "GBP",
                    billingInterval: "None",
                    features: [
                        "Market data and live charts",
                        "Symbol watchlist",
                        "TradingView webhooks",
                        "Interactive Brokers integration",
                        "Trading212 integration (experimental)",
                        "Api integration"
                    ],
                    popular: false,
                    enabled: true,
                    order: 4,
                    visible: true,
                    expiration: null  // permanent — free beta, no expiry
                );
            default:
                throw new ArgumentException($"Unknown license type: {name}");
        }
    }

    public static (DateTime expiration, LicenseTerms terms) CreateWithInterval(string correlationId, string name, DateTime applies, string billingInterval = "Monthly")
    {
        var terms = Create(correlationId, name);
        var normalizedInterval = billingInterval?.ToLower() ?? "monthly";

        // Free tiers ignore billing interval
        if (terms.Price == 0m)
        {
            var expiry = terms.Expiration is null ? DateTime.MaxValue : terms.Expiration(applies);
            return (expiry, terms);
        }

        // Paid tiers resolve price and expiration based on interval
        var (expiration, resolvedTerms) = normalizedInterval switch
        {
            "yearly" => (
                applies.AddYears(1),
                new LicenseTerms(
                    terms.Id,
                    terms.Name,
                    terms.Description,
                    terms.Price * 10,
                    terms.Currency,
                    "Yearly",
                    terms.Features,
                    terms.Popular,
                    terms.Enabled,
                    terms.Order,
                    terms.Visible,
                    start => start.AddYears(1)
                )
            ),
            "monthly" => (
                applies.AddMonths(1),
                new LicenseTerms(
                    terms.Id,
                    terms.Name,
                    terms.Description,
                    terms.Price,
                    terms.Currency,
                    "Monthly",
                    terms.Features,
                    terms.Popular,
                    terms.Enabled,
                    terms.Order,
                    terms.Visible,
                    start => start.AddMonths(1)
                )
            ),
            _ => throw new ArgumentException($"Unknown billing interval: {billingInterval}")
        };

        return (expiration, resolvedTerms);
    }
}
