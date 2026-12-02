using LeaseLedger.Domain.Common;
using LeaseLedger.Domain.Leases;
using LeaseLedger.Domain.Rent;
using static LeaseLedger.UnitTests.TestData;

namespace LeaseLedger.UnitTests.Leases;

public class LeaseRulesTests
{
    [Fact]
    public void A_draft_can_change_every_term()
    {
        var draft = Draft(D(2026, 1, 1), D(2026, 12, 31));
        var newRenter = Guid.NewGuid();

        draft.Update(UnitB, newRenter, D(2026, 2, 1), D(2027, 1, 31), 1500m, 15, 2.5m, "  Updated terms  ", Now.AddHours(1));

        Assert.Equal(UnitB, draft.UnitId);
        Assert.Equal(newRenter, draft.RenterId);
        Assert.Equal(D(2026, 2, 1), draft.StartDate);
        Assert.Equal(D(2027, 1, 31), draft.EndDate);
        Assert.Equal(1500m, draft.MonthlyRent);
        Assert.Equal(15, draft.PaymentDueDay);
        Assert.Equal(2.5m, draft.AnnualEscalationPercent);
        Assert.Equal("Updated terms", draft.Notes);
        Assert.Equal(Now.AddHours(1), draft.UpdatedAt);
    }

    [Theory]
    [InlineData(LeaseStatus.Ended)]
    [InlineData(LeaseStatus.Terminated)]
    public void Finished_leases_are_read_only(LeaseStatus status)
    {
        var lease = InStatus(status);

        var error = Assert.Throws<DomainException>(() => lease.Update(
            lease.UnitId, lease.RenterId, lease.StartDate, lease.EndDate, lease.MonthlyRent, lease.PaymentDueDay, lease.AnnualEscalationPercent, "Late note", Now));

        Assert.Equal("Lease.ReadOnly", error.Code);
    }

    [Fact]
    public void Activation_records_the_date_and_raises_LeaseActivated()
    {
        var draft = Draft(D(2026, 2, 1), D(2027, 1, 31));

        draft.Activate(D(2026, 1, 20), [], Now);

        Assert.Equal(LeaseStatus.Active, draft.Status);
        Assert.Equal(D(2026, 1, 20), draft.ActivatedOn);
        var activated = Assert.IsType<LeaseActivated>(Assert.Single(draft.DomainEvents));
        Assert.Equal(draft.UnitId, activated.UnitId);
        Assert.Equal(draft.RenterId, activated.RenterId);
        Assert.Equal(D(2026, 2, 1), activated.StartDate);
    }

    [Fact]
    public void A_lease_that_is_already_over_cannot_be_activated()
    {
        var draft = Draft(D(2025, 1, 1), D(2025, 12, 31));

        var error = Assert.Throws<DomainException>(() => draft.Activate(D(2026, 1, 1), [], Now));

        Assert.Equal("Lease.AlreadyOver", error.Code);
        Assert.Equal(LeaseStatus.Draft, draft.Status);
    }

    [Fact]
    public void Billing_starts_in_the_activation_month_but_never_before_the_lease_starts()
    {
        Assert.Equal(D(2026, 3, 1), Active(D(2025, 6, 10), D(2027, 6, 9), activatedOn: D(2026, 3, 20)).BillingStartDate);
        Assert.Equal(D(2026, 6, 10), Active(D(2026, 6, 10), D(2027, 6, 9), activatedOn: D(2026, 3, 20)).BillingStartDate);
        Assert.Null(Draft(D(2026, 6, 10), D(2027, 6, 9)).BillingStartDate);
    }

    [Fact]
    public void An_early_termination_moves_the_effective_end_date()
    {
        var lease = Active(D(2026, 1, 1), D(2026, 12, 31));
        Assert.Equal(D(2026, 12, 31), lease.EffectiveEndDate);

        lease.Terminate("Moving abroad", D(2026, 3, 15), D(2026, 3, 20), Now);

        Assert.Equal(D(2026, 3, 15), lease.EffectiveEndDate);
        Assert.Equal(D(2026, 3, 15), lease.Terms.EndDate);
        Assert.Equal(D(2026, 12, 31), lease.EndDate);
        Assert.False(lease.IsActiveOn(D(2026, 3, 10)));
        var terminated = Assert.IsType<LeaseTerminated>(Assert.Single(lease.DomainEvents, e => e is LeaseTerminated));
        Assert.Equal("Moving abroad", terminated.Reason);
    }

    [Fact]
    public void An_active_lease_covers_exactly_its_own_dates()
    {
        var lease = Active(D(2026, 1, 1), D(2026, 12, 31));

        Assert.False(lease.IsActiveOn(D(2025, 12, 31)));
        Assert.True(lease.IsActiveOn(D(2026, 1, 1)));
        Assert.True(lease.IsActiveOn(D(2026, 12, 31)));
        Assert.False(lease.IsActiveOn(D(2027, 1, 1)));
    }

    [Fact]
    public void A_lease_terminated_before_it_starts_has_nothing_to_bill()
    {
        var lease = Active(D(2026, 3, 1), D(2027, 2, 28), activatedOn: D(2026, 1, 10));

        lease.Terminate("Renter withdrew", D(2026, 1, 10), D(2026, 1, 10), Now);

        Assert.Empty(RentSchedule.Build(lease.Terms));
    }

    [Fact]
    public void Termination_cannot_be_dated_after_the_end_date()
    {
        var lease = Active(D(2026, 1, 1), D(2026, 3, 31));

        var error = Assert.Throws<DomainException>(() => lease.Terminate("Late", D(2026, 4, 5), D(2026, 4, 10), Now));

        Assert.Equal("Lease.TerminationAfterEnd", error.Code);
    }

    [Theory]
    [InlineData(LeaseStatus.Draft, LeaseStatus.Draft, false)]
    [InlineData(LeaseStatus.Draft, LeaseStatus.Active, true)]
    [InlineData(LeaseStatus.Draft, LeaseStatus.Ended, false)]
    [InlineData(LeaseStatus.Draft, LeaseStatus.Terminated, false)]
    [InlineData(LeaseStatus.Active, LeaseStatus.Draft, false)]
    [InlineData(LeaseStatus.Active, LeaseStatus.Active, false)]
    [InlineData(LeaseStatus.Active, LeaseStatus.Ended, true)]
    [InlineData(LeaseStatus.Active, LeaseStatus.Terminated, true)]
    [InlineData(LeaseStatus.Ended, LeaseStatus.Draft, false)]
    [InlineData(LeaseStatus.Ended, LeaseStatus.Active, false)]
    [InlineData(LeaseStatus.Ended, LeaseStatus.Ended, false)]
    [InlineData(LeaseStatus.Ended, LeaseStatus.Terminated, false)]
    [InlineData(LeaseStatus.Terminated, LeaseStatus.Draft, false)]
    [InlineData(LeaseStatus.Terminated, LeaseStatus.Active, false)]
    [InlineData(LeaseStatus.Terminated, LeaseStatus.Ended, false)]
    [InlineData(LeaseStatus.Terminated, LeaseStatus.Terminated, false)]
    public void Only_the_documented_status_transitions_are_allowed(LeaseStatus from, LeaseStatus to, bool allowed)
    {
        Assert.Equal(allowed, InStatus(from).CanMoveTo(to));
    }

    [Fact]
    public void Notes_are_trimmed_and_limited_in_length()
    {
        Assert.Equal("Keys with agent", Lease.CreateDraft(UnitA, Guid.NewGuid(), D(2026, 1, 1), D(2026, 12, 31), 1000m, 1, 0m, "  Keys with agent ", Now).Notes);
        Assert.Equal("Lease.Notes", Assert.Throws<DomainException>(() =>
            Lease.CreateDraft(UnitA, Guid.NewGuid(), D(2026, 1, 1), D(2026, 12, 31), 1000m, 1, 0m, new string('n', Lease.MaxNotesLength + 1), Now)).Code);
    }

    [Theory]
    [InlineData(2.1234, true)]
    [InlineData(100, true)]
    [InlineData(2.12345, false)]
    [InlineData(100.0001, false)]
    public void Escalation_is_a_percentage_with_up_to_four_decimals(double escalation, bool valid)
    {
        if (valid)
        {
            Assert.Equal((decimal)escalation, Draft(D(2026, 1, 1), D(2026, 12, 31), escalation: (decimal)escalation).AnnualEscalationPercent);
        }
        else
        {
            Assert.Equal("Lease.Escalation", Assert.Throws<DomainException>(() => Draft(D(2026, 1, 1), D(2026, 12, 31), escalation: (decimal)escalation)).Code);
        }
    }

    [Fact]
    public void A_unit_and_a_renter_are_required()
    {
        Assert.Equal("Lease.Unit", Assert.Throws<DomainException>(() =>
            Lease.CreateDraft(Guid.Empty, Guid.NewGuid(), D(2026, 1, 1), D(2026, 12, 31), 1000m, 1, 0m, null, Now)).Code);
        Assert.Equal("Lease.Renter", Assert.Throws<DomainException>(() =>
            Lease.CreateDraft(UnitA, Guid.Empty, D(2026, 1, 1), D(2026, 12, 31), 1000m, 1, 0m, null, Now)).Code);
    }

    private static Lease InStatus(LeaseStatus status)
    {
        if (status == LeaseStatus.Draft)
        {
            return Draft(D(2026, 1, 1), D(2026, 6, 30));
        }

        var lease = Active(D(2026, 1, 1), D(2026, 6, 30));
        if (status == LeaseStatus.Ended)
        {
            lease.MarkEnded(D(2026, 7, 1), Now);
        }
        else if (status == LeaseStatus.Terminated)
        {
            lease.Terminate("Leaving", D(2026, 3, 31), D(2026, 4, 1), Now);
        }

        return lease;
    }
}
