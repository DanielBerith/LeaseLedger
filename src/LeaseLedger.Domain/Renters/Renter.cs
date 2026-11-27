using LeaseLedger.Domain.Common;

namespace LeaseLedger.Domain.Renters;

/// <summary>
/// The person or company renting a unit. Called "Renter" rather than "Tenant" so the word
/// stays free for multi-tenancy.
/// </summary>
public sealed class Renter : Entity
{
    public const int MaxNameLength = 200;
    public const int MaxEmailLength = 320;
    public const int MaxPhoneLength = 50;

    private Renter()
    {
    }

    public RenterType Type { get; private set; }

    public string Name { get; private set; } = string.Empty;

    public string? Email { get; private set; }

    public string? Phone { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public static Renter Create(RenterType type, string name, string? email, string? phone, DateTimeOffset now)
    {
        var renter = new Renter { Id = Guid.NewGuid(), CreatedAt = now };
        renter.Update(type, name, email, phone, now);
        return renter;
    }

    public void Update(RenterType type, string name, string? email, string? phone, DateTimeOffset now)
    {
        if (!Enum.IsDefined(type))
        {
            throw DomainException.Validation("Renter.Type", "Renter type must be Individual or Company.");
        }

        Type = type;
        Name = Guard.Required(name, "Renter.Name", "Name", MaxNameLength);
        Email = ValidateEmail(email);
        Phone = Guard.Optional(phone, "Renter.Phone", "Phone", MaxPhoneLength);
        UpdatedAt = now;
    }

    private static string? ValidateEmail(string? email)
    {
        var value = Guard.Optional(email, "Renter.Email", "Email", MaxEmailLength);
        if (value is null)
        {
            return null;
        }

        var at = value.IndexOf('@');
        if (at <= 0 || at != value.LastIndexOf('@') || at == value.Length - 1 || value.Contains(' '))
        {
            throw DomainException.Validation("Renter.Email", "Email is not a valid email address.");
        }

        return value;
    }
}
