using LeaseLedger.Domain.Common;
using LeaseLedger.Domain.Leases;
using static LeaseLedger.UnitTests.TestData;

namespace LeaseLedger.UnitTests.Leases;

public class LeaseOverlapTests
{
    private readonly Lease _existing = Active(D(2026, 1, 1), D(2026, 12, 31));

    [Theory]
    [InlineData("2026-06-01", "2027-05-31")] // starts inside the existing lease
    [InlineData("2025-06-01", "2026-01-31")] // ends inside it
    [InlineData("2026-03-01", "2026-04-30")] // sits entirely inside it
    [InlineData("2025-01-01", "2027-12-31")] // wraps around it
    [InlineData("2026-12-31", "2027-12-30")] // shares only the last day
    public void Activating_a_lease_that_overlaps_an_active_lease_on_the_same_unit_is_rejected(string start, string end)
    {
        var overlapping = Draft(DateOnly.Parse(start), DateOnly.Parse(end));

        var error = Assert.Throws<DomainException>(() => overlapping.Activate(D(2026, 1, 10), [_existing], Now));

        Assert.Equal("Lease.Overlap", error.Code);
        Assert.Equal(DomainErrorKind.Conflict, error.Kind);
        Assert.Equal(LeaseStatus.Draft, overlapping.Status);
    }

    [Fact]
    public void A_lease_starting_the_day_after_the_active_one_ends_is_allowed()
    {
        var next = Draft(D(2027, 1, 1), D(2027, 12, 31));

        next.Activate(D(2026, 11, 1), [_existing], Now);

        Assert.Equal(LeaseStatus.Active, next.Status);
    }

    [Fact]
    public void Draft_leases_on_the_same_unit_do_not_block_activation()
    {
        var otherDraft = Draft(D(2026, 1, 1), D(2026, 12, 31));
        var lease = Draft(D(2026, 1, 1), D(2026, 12, 31));

        lease.Activate(D(2026, 1, 1), [otherDraft], Now);

        Assert.Equal(LeaseStatus.Active, lease.Status);
    }

    [Fact]
    public void A_terminated_lease_frees_the_unit_for_a_new_lease()
    {
        _existing.Terminate("Renter left early", effectiveDate: D(2026, 5, 31), today: D(2026, 6, 1), Now);
        var replacement = Draft(D(2026, 6, 1), D(2027, 5, 31));

        replacement.Activate(D(2026, 6, 1), [_existing], Now);

        Assert.Equal(LeaseStatus.Active, replacement.Status);
    }

    [Fact]
    public void Active_leases_on_other_units_are_ignored()
    {
        var otherUnit = Draft(D(2026, 1, 1), D(2026, 12, 31), unitId: UnitB);

        otherUnit.Activate(D(2026, 1, 1), [_existing], Now);

        Assert.Equal(LeaseStatus.Active, otherUnit.Status);
    }
}

public class LeaseTransitionTests
{
    [Fact]
    public void Activating_an_active_lease_is_rejected()
    {
        var lease = Active(D(2026, 1, 1), D(2026, 12, 31));

        var error = Assert.Throws<DomainException>(() => lease.Activate(D(2026, 1, 2), [], Now));

        Assert.Equal("Lease.InvalidTransition", error.Code);
    }

    [Fact]
    public void A_draft_cannot_be_terminated()
    {
        var draft = Draft(D(2026, 1, 1), D(2026, 12, 31));

        var error = Assert.Throws<DomainException>(() => draft.Terminate("No longer needed", D(2026, 1, 1), D(2026, 1, 1), Now));

        Assert.Equal("Lease.InvalidTransition", error.Code);
    }

    [Fact]
    public void A_terminated_lease_cannot_be_activated_or_terminated_again()
    {
        var lease = Active(D(2026, 1, 1), D(2026, 12, 31));
        lease.Terminate("Renter left", D(2026, 3, 31), D(2026, 4, 1), Now);

        Assert.Equal("Lease.InvalidTransition", Assert.Throws<DomainException>(() => lease.Activate(D(2026, 4, 1), [], Now)).Code);
        Assert.Equal("Lease.InvalidTransition", Assert.Throws<DomainException>(() => lease.Terminate("Again", D(2026, 3, 31), D(2026, 4, 1), Now)).Code);
        Assert.Equal(D(2026, 3, 31), lease.EffectiveEndDate);
        Assert.Equal("Renter left", lease.TerminationReason);
    }

    [Fact]
    public void A_lease_cannot_end_before_its_last_day_has_passed()
    {
        var lease = Active(D(2026, 1, 1), D(2026, 12, 31));

        Assert.Equal("Lease.NotOver", Assert.Throws<DomainException>(() => lease.MarkEnded(D(2026, 12, 31), Now)).Code);

        lease.MarkEnded(D(2027, 1, 1), Now);
        Assert.Equal(LeaseStatus.Ended, lease.Status);
    }

    [Fact]
    public void Termination_requires_a_reason_and_a_date_that_is_not_in_the_future()
    {
        var lease = Active(D(2026, 1, 1), D(2026, 12, 31));

        Assert.Equal("Lease.TerminationReason", Assert.Throws<DomainException>(() => lease.Terminate("  ", D(2026, 3, 1), D(2026, 3, 1), Now)).Code);
        Assert.Equal("Lease.TerminationInFuture", Assert.Throws<DomainException>(() => lease.Terminate("Leaving", D(2026, 3, 2), D(2026, 3, 1), Now)).Code);
        Assert.Equal(LeaseStatus.Active, lease.Status);
    }

    [Fact]
    public void Rent_and_dates_are_locked_once_active_but_the_due_day_can_change()
    {
        var lease = Active(D(2026, 1, 1), D(2026, 12, 31), rent: 1000m, dueDay: 1);

        var error = Assert.Throws<DomainException>(() =>
            lease.Update(lease.UnitId, lease.RenterId, lease.StartDate, lease.EndDate, 1100m, 1, 0m, null, Now));
        Assert.Equal("Lease.TermsLocked", error.Code);

        lease.Update(lease.UnitId, lease.RenterId, lease.StartDate, lease.EndDate, 1000.00m, 5, 0m, "Moved due day", Now);
        Assert.Equal(5, lease.PaymentDueDay);
    }

    [Theory]
    [InlineData(0, 1, 3)]       // rent of zero
    [InlineData(1000.123, 1, 3)] // more than two decimals
    [InlineData(1000, 0, 3)]    // due day too small
    [InlineData(1000, 32, 3)]   // due day too large
    [InlineData(1000, 1, -1)]   // negative escalation
    public void Invalid_terms_are_rejected(double rent, int dueDay, double escalation)
    {
        Assert.Throws<DomainException>(() => Draft(D(2026, 1, 1), D(2026, 12, 31), (decimal)rent, dueDay, (decimal)escalation));
    }

    [Fact]
    public void The_end_date_must_be_after_the_start_date()
    {
        Assert.Equal("Lease.Dates", Assert.Throws<DomainException>(() => Draft(D(2026, 1, 1), D(2026, 1, 1))).Code);
    }
}
