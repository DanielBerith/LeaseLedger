using LeaseLedger.Domain.Common;

namespace LeaseLedger.Domain.Leases;

/// <summary>
/// A renter's agreement to rent a unit between two dates for a monthly rent that escalates
/// by a fixed percentage on each anniversary of the start date.
/// </summary>
public sealed class Lease : Entity, IAuditable
{
    public const int MaxNotesLength = 2000;
    public const int MaxReasonLength = 500;
    public const decimal MaxEscalationPercent = 100m;

    private static readonly Dictionary<LeaseStatus, LeaseStatus[]> AllowedTransitions = new()
    {
        [LeaseStatus.Draft] = [LeaseStatus.Active],
        [LeaseStatus.Active] = [LeaseStatus.Terminated, LeaseStatus.Ended],
        [LeaseStatus.Ended] = [],
        [LeaseStatus.Terminated] = [],
    };

    private Lease()
    {
    }

    public Guid UnitId { get; private set; }

    public Guid RenterId { get; private set; }

    public DateOnly StartDate { get; private set; }

    /// <summary>Contract end date: the last day of the lease (inclusive).</summary>
    public DateOnly EndDate { get; private set; }

    public decimal MonthlyRent { get; private set; }

    /// <summary>Day of the month rent is due (1–31). In shorter months it falls on the last day.</summary>
    public int PaymentDueDay { get; private set; }

    public decimal AnnualEscalationPercent { get; private set; }

    public LeaseStatus Status { get; private set; }

    public string? Notes { get; private set; }

    public DateOnly? ActivatedOn { get; private set; }

    /// <summary>Last day rent is owed when a lease is terminated early (inclusive).</summary>
    public DateOnly? TerminationDate { get; private set; }

    public string? TerminationReason { get; private set; }

    /// <summary>Set while the lease has overdue charges: the first day it was overdue.</summary>
    public DateOnly? ArrearsSince { get; private set; }

    public DateOnly? ExpiryNoticeRaisedOn { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>The last day rent is owed: the termination date if terminated early, otherwise the end date.</summary>
    public DateOnly EffectiveEndDate => TerminationDate is { } terminated && terminated < EndDate ? terminated : EndDate;

    /// <summary>
    /// The first day LeaseLedger bills. Billing starts in the month the lease was activated,
    /// so a lease that is entered after it started is not back-billed for earlier months,
    /// which are assumed to have been settled outside LeaseLedger.
    /// </summary>
    public DateOnly? BillingStartDate => ActivatedOn is { } activated ? Dates.Max(StartDate, activated.FirstOfMonth()) : null;

    public LeaseTerms Terms => new(StartDate, EffectiveEndDate, MonthlyRent, AnnualEscalationPercent, PaymentDueDay);

    Guid IAuditable.AuditLeaseId => Id;

    public static Lease CreateDraft(
        Guid unitId,
        Guid renterId,
        DateOnly startDate,
        DateOnly endDate,
        decimal monthlyRent,
        int paymentDueDay,
        decimal annualEscalationPercent,
        string? notes,
        DateTimeOffset now)
    {
        var lease = new Lease
        {
            Id = Guid.NewGuid(),
            Status = LeaseStatus.Draft,
            CreatedAt = now,
            UpdatedAt = now,
        };
        lease.SetTerms(unitId, renterId, startDate, endDate, monthlyRent, paymentDueDay, annualEscalationPercent);
        lease.Notes = Guard.Optional(notes, "Lease.Notes", "Notes", MaxNotesLength);
        return lease;
    }

    /// <summary>
    /// Drafts can change freely. Once active, only the due day and notes can change; changing
    /// rent or dates on a running lease would rewrite what has already been charged, and belongs
    /// to a future renewal/amendment feature. Ended and terminated leases are read-only.
    /// </summary>
    public void Update(
        Guid unitId,
        Guid renterId,
        DateOnly startDate,
        DateOnly endDate,
        decimal monthlyRent,
        int paymentDueDay,
        decimal annualEscalationPercent,
        string? notes,
        DateTimeOffset now)
    {
        switch (Status)
        {
            case LeaseStatus.Draft:
                SetTerms(unitId, renterId, startDate, endDate, monthlyRent, paymentDueDay, annualEscalationPercent);
                break;

            case LeaseStatus.Active:
                var lockedTermsChanged = unitId != UnitId
                    || renterId != RenterId
                    || startDate != StartDate
                    || endDate != EndDate
                    || monthlyRent != MonthlyRent
                    || annualEscalationPercent != AnnualEscalationPercent;
                if (lockedTermsChanged)
                {
                    throw DomainException.Conflict(
                        "Lease.TermsLocked",
                        "Unit, renter, dates, rent and escalation can only be changed while the lease is a draft. On an active lease only the payment due day and notes can change.");
                }

                PaymentDueDay = ValidateDueDay(paymentDueDay);
                break;

            default:
                throw DomainException.Conflict("Lease.ReadOnly", $"A lease that is {Status} can no longer be edited.");
        }

        Notes = Guard.Optional(notes, "Lease.Notes", "Notes", MaxNotesLength);
        UpdatedAt = now;
    }

    /// <param name="activatedOn">The business date the lease is activated (today).</param>
    /// <param name="otherLeasesOnUnit">Other leases on the same unit; only active ones are checked for overlap.</param>
    public void Activate(DateOnly activatedOn, IEnumerable<Lease> otherLeasesOnUnit, DateTimeOffset now)
    {
        EnsureCanMoveTo(LeaseStatus.Active);

        if (EndDate < activatedOn)
        {
            throw DomainException.Conflict(
                "Lease.AlreadyOver",
                $"The lease ended on {EndDate:yyyy-MM-dd}. A lease that is already over cannot be activated.");
        }

        var clash = otherLeasesOnUnit.FirstOrDefault(other =>
            other.Id != Id
            && other.UnitId == UnitId
            && other.Status == LeaseStatus.Active
            && OverlapsWith(other));
        if (clash is not null)
        {
            throw DomainException.Conflict(
                "Lease.Overlap",
                $"The unit already has an active lease ({clash.Id}) from {clash.StartDate:yyyy-MM-dd} to {clash.EffectiveEndDate:yyyy-MM-dd} that overlaps these dates.");
        }

        Status = LeaseStatus.Active;
        ActivatedOn = activatedOn;
        UpdatedAt = now;
        Raise(new LeaseActivated(Id, UnitId, RenterId, StartDate, EndDate, now));
    }

    /// <param name="effectiveDate">Last day rent is owed. Cannot be in the future or after the end date.</param>
    public void Terminate(string reason, DateOnly effectiveDate, DateOnly today, DateTimeOffset now)
    {
        EnsureCanMoveTo(LeaseStatus.Terminated);
        var trimmedReason = Guard.Required(reason, "Lease.TerminationReason", "A termination reason", MaxReasonLength);

        if (effectiveDate > today)
        {
            throw DomainException.Validation(
                "Lease.TerminationInFuture",
                "The termination date cannot be in the future. Terminate the lease on or after its last day.");
        }

        if (effectiveDate > EndDate)
        {
            throw DomainException.Validation(
                "Lease.TerminationAfterEnd",
                $"The termination date cannot be after the lease end date ({EndDate:yyyy-MM-dd}).");
        }

        Status = LeaseStatus.Terminated;
        TerminationDate = effectiveDate;
        TerminationReason = trimmedReason;
        UpdatedAt = now;
        Raise(new LeaseTerminated(Id, effectiveDate, trimmedReason, now));
    }

    /// <summary>Moves an active lease whose last day has passed to Ended.</summary>
    public void MarkEnded(DateOnly today, DateTimeOffset now)
    {
        EnsureCanMoveTo(LeaseStatus.Ended);

        if (EffectiveEndDate >= today)
        {
            throw DomainException.Conflict("Lease.NotOver", $"The lease runs until {EffectiveEndDate:yyyy-MM-dd} and cannot end yet.");
        }

        Status = LeaseStatus.Ended;
        UpdatedAt = now;
        Raise(new LeaseEnded(Id, EndDate, now));
    }

    public bool CanMoveTo(LeaseStatus target) => AllowedTransitions[Status].Contains(target);

    /// <summary>True when the two leases share at least one day.</summary>
    public bool OverlapsWith(Lease other) =>
        StartDate <= other.EffectiveEndDate && other.StartDate <= EffectiveEndDate;

    public bool IsActiveOn(DateOnly date) =>
        Status == LeaseStatus.Active && StartDate <= date && date <= EffectiveEndDate;

    /// <summary>Records whether the lease has overdue charges, raising an event when that changes.</summary>
    public void UpdateArrearsStatus(decimal overdueAmount, DateOnly? oldestOverdueDueDate, DateOnly today, DateTimeOffset now)
    {
        if (overdueAmount > 0 && oldestOverdueDueDate is { } oldestDue)
        {
            if (ArrearsSince is not null)
            {
                return;
            }

            ArrearsSince = oldestDue.AddDays(1);
            UpdatedAt = now;
            Raise(new LeaseWentIntoArrears(Id, overdueAmount, oldestDue, oldestDue.DaysUntil(today), now));
        }
        else if (ArrearsSince is not null)
        {
            ArrearsSince = null;
            UpdatedAt = now;
            Raise(new LeaseArrearsCleared(Id, now));
        }
    }

    /// <summary>Raises <see cref="LeaseNearingExpiry"/> once, when the end date is within <paramref name="noticeDays"/>.</summary>
    public bool RaiseExpiryNoticeIfDue(DateOnly today, int noticeDays, DateTimeOffset now)
    {
        if (Status != LeaseStatus.Active || ExpiryNoticeRaisedOn is not null)
        {
            return false;
        }

        var daysRemaining = today.DaysUntil(EffectiveEndDate);
        if (daysRemaining < 0 || daysRemaining > noticeDays)
        {
            return false;
        }

        ExpiryNoticeRaisedOn = today;
        UpdatedAt = now;
        Raise(new LeaseNearingExpiry(Id, EffectiveEndDate, daysRemaining, now));
        return true;
    }

    private void EnsureCanMoveTo(LeaseStatus target)
    {
        if (!CanMoveTo(target))
        {
            throw DomainException.Conflict("Lease.InvalidTransition", $"A lease cannot go from {Status} to {target}.");
        }
    }

    private void SetTerms(
        Guid unitId,
        Guid renterId,
        DateOnly startDate,
        DateOnly endDate,
        decimal monthlyRent,
        int paymentDueDay,
        decimal annualEscalationPercent)
    {
        if (unitId == Guid.Empty)
        {
            throw DomainException.Validation("Lease.Unit", "A unit is required.");
        }

        if (renterId == Guid.Empty)
        {
            throw DomainException.Validation("Lease.Renter", "A renter is required.");
        }

        if (endDate <= startDate)
        {
            throw DomainException.Validation("Lease.Dates", "The end date must be after the start date.");
        }

        Money.RequirePositive(monthlyRent, "Lease.MonthlyRent", "Monthly rent");

        if (annualEscalationPercent < 0 || annualEscalationPercent > MaxEscalationPercent)
        {
            throw DomainException.Validation("Lease.Escalation", "The annual escalation must be between 0 and 100 percent.");
        }

        if (decimal.Round(annualEscalationPercent, 4) != annualEscalationPercent)
        {
            throw DomainException.Validation("Lease.Escalation", "The annual escalation can have at most four decimal places.");
        }

        UnitId = unitId;
        RenterId = renterId;
        StartDate = startDate;
        EndDate = endDate;
        MonthlyRent = monthlyRent;
        PaymentDueDay = ValidateDueDay(paymentDueDay);
        AnnualEscalationPercent = annualEscalationPercent;
    }

    private static int ValidateDueDay(int day) =>
        day is >= 1 and <= 31
            ? day
            : throw DomainException.Validation(
                "Lease.PaymentDueDay",
                "The payment due day must be between 1 and 31. In shorter months it falls on the last day of the month.");
}
