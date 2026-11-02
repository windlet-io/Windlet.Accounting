using Domain.Services;

namespace Domain.Aggregates.ValueObjects;

/// <summary>
/// The legal entity an invoice names (behavioralstate/spec#123, decision 1): its legal name, its registration or VAT number
/// when it has one, its address, its country and the email the invoice goes to. Either kind of account holds one once it is
/// set: a workspace is created by its name alone (spec#200 decision 4). Built only through <see cref="Normalise"/>,
/// which answers null for anything an invoice could not carry; the edge's schema has already said why in words.
/// </summary>
public sealed class BillingIdentity
{
    public const int LegalNameMaxLength = 200;
    public const int RegistrationNumberMaxLength = 64;
    public const int AddressLineMaxLength = 120;
    public const int AddressLinesMax = 5;
    public const int PostalCodeMaxLength = 16;
    public const int StateMaxLength = 64;

    public BillingIdentity(string legalName, string? registrationNumber, IReadOnlyList<string> addressLines, string country, string billingEmail,
        string? postalCode = null, string? state = null)
    {
        LegalName = legalName;
        RegistrationNumber = registrationNumber;
        AddressLines = addressLines;
        Country = country;
        BillingEmail = billingEmail;
        PostalCode = postalCode;
        State = state;
    }

    public string LegalName { get; }
    /// <summary>The company registration or VAT number, as the register writes it; null for an entity that has none.</summary>
    public string? RegistrationNumber { get; }
    /// <summary>One to five lines, as they print on the invoice: street, city, postcode, as the country orders them.</summary>
    public IReadOnlyList<string> AddressLines { get; }
    /// <summary>ISO 3166-1 alpha-2, upper case.</summary>
    public string Country { get; }
    /// <summary>Lower case: the address the invoice is sent to.</summary>
    public string BillingEmail { get; }
    public string? PostalCode { get; }
    public string? State { get; }

    /// <summary>
    /// Sanitises every field the way the platform treats written text and answers the identity, or null when a field is
    /// missing or unusable: no legal name, no address line or too many, a line that is not usable, a country that is not two
    /// letters, an email that is not one. A registration number, postal code or state left empty is none; one given but unusable is a refusal.
    /// </summary>
    public static BillingIdentity? Normalise(string? legalName, string? registrationNumber, IEnumerable<string?>? addressLines, string? country, string? billingEmail,
        string? postalCode = null, string? state = null)
    {
        var name = InputText.Sanitise(legalName, LegalNameMaxLength);
        if (name is null) return null;

        if (!Optional(registrationNumber, RegistrationNumberMaxLength, out var number)) return null;
        if (!Optional(postalCode, PostalCodeMaxLength, out var postal)) return null;
        if (!Optional(state, StateMaxLength, out var region)) return null;

        var lines = new List<string>();
        foreach (var raw in addressLines ?? [])
        {
            var line = InputText.Sanitise(raw, AddressLineMaxLength);
            if (line is null) return null;
            lines.Add(line);
        }
        if (lines.Count is 0 or > AddressLinesMax) return null;

        var code = country?.Trim().ToUpperInvariant();
        if (code is not { Length: 2 } || !code.All(c => c is >= 'A' and <= 'Z')) return null;

        var email = Emails.Normalise(billingEmail);
        if (email is null) return null;

        return new BillingIdentity(name, number, lines, code, email, postal, region);
    }

    private static bool Optional(string? given, int maxLength, out string? text)
    {
        text = null;
        if (string.IsNullOrWhiteSpace(given)) return true;
        text = InputText.Sanitise(given, maxLength);
        return text is not null;
    }

    /// <summary>The same decisions again: setting them a second time changes nothing and raises nothing.</summary>
    public bool Same(BillingIdentity? other) =>
        other is not null
        && string.Equals(LegalName, other.LegalName, StringComparison.Ordinal)
        && string.Equals(RegistrationNumber, other.RegistrationNumber, StringComparison.Ordinal)
        && AddressLines.SequenceEqual(other.AddressLines, StringComparer.Ordinal)
        && string.Equals(Country, other.Country, StringComparison.Ordinal)
        && string.Equals(BillingEmail, other.BillingEmail, StringComparison.Ordinal)
        && string.Equals(PostalCode, other.PostalCode, StringComparison.Ordinal)
        && string.Equals(State, other.State, StringComparison.Ordinal);
}
