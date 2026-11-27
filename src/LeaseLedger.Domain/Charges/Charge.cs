using System.Globalization;
using LeaseLedger.Domain.Common;
using LeaseLedger.Domain.Rent;

namespace LeaseLedger.Domain.Charges;

/// <summary>
/// An amount the renter owes on a lease. Payments are allocated to charges; <see cref="AmountPaid"/>
/// is the total allocated so far. Charges are never deleted. If a lease is terminated after a month
/// was charged, that charge is reduced and the reason recorded in <see cref="AdjustmentNote"/>.
/// </summary>
public sealed class Charge : Entity, IAuditable
{
    public const int MaxDescriptionLength = 200;
    public const int MaxAdjustmentNoteLength = 500;

    private Charge()
    {
    }

    public Guid LeaseId { get; private set; }

    public ChargeType Type { get; private set; }

    public string Description { get; private set; } = string.Empty;

    /// <summary>The date the charge belongs to on a statement. For rent, the first day billed in the month.</summary>
    public DateOnly ChargeDate { get; private set; }

    /// <summary>For periodic charges, the first day of the calendar month billed. One rent charge per lease per month.</summary>
    public DateOnly? BillingMonth { get; private set; }

    public DateOnly? PeriodStart { get; private set; }

    public DateOnly? PeriodEnd { get; private set; }

    public DateOnly DueDate { get; private set; }

    public decimal Amount { get; private set; }

    public decimal OriginalAmount { get; private set; }

    public string? AdjustmentNote { get; private set; }

    public decimal AmountPaid { get; private set; }

    /// <summary>Stored copy of "nothing outstanding", so unpaid charges can be found with a simple query.</summary>
    public bool IsSettled { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public decimal Outstanding => Amount - AmountPaid;

    Guid IAuditable.AuditLeaseId => LeaseId;

    public bool IsOverdueOn(DateOnly date) => !IsSettled && DueDate < date;

    public static Charge ForRent(Guid leaseId, RentScheduleLine line, DateTimeOffset now)
    {
        if (line.Amount <= 0)
        {
            throw new ArgumentException("A rent charge must be for a positive amount.", nameof(line));
        }

        var charge = new Charge
        {
            Id = Guid.NewGuid(),
            LeaseId = leaseId,
            Type = ChargeType.Rent,
            Description = DescribeRent(line),
            ChargeDate = line.PeriodStart,
            BillingMonth = line.Month,
            PeriodStart = line.PeriodStart,
            PeriodEnd = line.PeriodEnd,
            DueDate = line.DueDate,
            Amount = line.Amount,
            OriginalAmount = line.Amount,
            IsSettled = false,
            CreatedAt = now,
            UpdatedAt = now,
        };

        charge.Raise(new ChargeRaised(
            charge.Id,
            leaseId,
            charge.Type,
            charge.Description,
            charge.Amount,
            charge.DueDate,
            charge.PeriodStart,
            charge.PeriodEnd,
            now));
        return charge;
    }

    /// <summary>Reduces the charge, for example after the lease was terminated part-way through the period.</summary>
    /// <remarks>Payments allocated above the new amount must be released first.</remarks>
    public void ReduceTo(decimal newAmount, string note, DateTimeOffset now)
    {
        if (newAmount < 0 || newAmount > Amount || !Money.HasValidScale(newAmount))
        {
            throw DomainException.Validation("Charge.InvalidAdjustment", "A charge can only be reduced, to an amount of zero or more with at most two decimal places.");
        }

        if (newAmount < AmountPaid)
        {
            throw DomainException.Conflict("Charge.PaidAboveAdjustment", "Release the payments allocated above the new amount before reducing the charge.");
        }

        Amount = newAmount;
        AdjustmentNote = note.Length <= MaxAdjustmentNoteLength ? note : note[..MaxAdjustmentNoteLength];
        IsSettled = AmountPaid == Amount;
        UpdatedAt = now;
    }

    internal void ApplyPayment(decimal amount, DateTimeOffset now)
    {
        if (amount <= 0 || amount > Outstanding)
        {
            throw new InvalidOperationException($"Cannot apply {amount} to charge {Id} with {Outstanding} outstanding.");
        }

        AmountPaid += amount;
        IsSettled = AmountPaid == Amount;
        UpdatedAt = now;
    }

    internal void ReversePayment(decimal amount, DateTimeOffset now)
    {
        if (amount <= 0 || amount > AmountPaid)
        {
            throw new InvalidOperationException($"Cannot release {amount} from charge {Id} with {AmountPaid} paid.");
        }

        AmountPaid -= amount;
        IsSettled = AmountPaid == Amount;
        UpdatedAt = now;
    }

    private static string DescribeRent(RentScheduleLine line)
    {
        var culture = CultureInfo.InvariantCulture;
        var text = "Rent " + line.Month.ToString("MMMM yyyy", culture);
        if (line.IsProrated)
        {
            text += $" ({line.PeriodStart.ToString("d MMM", culture)} to {line.PeriodEnd.ToString("d MMM", culture)}, prorated)";
        }
        else if (line.IncludesEscalation)
        {
            text += $" (escalation from {line.Segments[1].From.ToString("d MMM", culture)})";
        }

        return text;
    }
}
