using System.Text.Json;
using LeaseLedger.Application.Abstractions;
using LeaseLedger.Application.Common;
using LeaseLedger.Domain.Charges;
using LeaseLedger.Domain.Leases;
using LeaseLedger.Domain.Ledger;
using LeaseLedger.Domain.Payments;
using LeaseLedger.Domain.Portfolio;
using LeaseLedger.Domain.Rent;
using LeaseLedger.Domain.Renters;
using LeaseLedger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace LeaseLedger.IntegrationTests;

/// <summary>Guarantees the database layer gives on its own, checked against a real SQLite file.</summary>
public class PersistenceTests
{
    private static readonly DateOnly Today = new(2026, 1, 10);

    [Fact]
    public async Task The_database_refuses_a_second_rent_charge_for_the_same_month()
    {
        using var factory = new LeaseLedgerApiFactory();
        var lease = await SaveActiveLeaseAsync(factory.Services);
        var january = RentSchedule.ForMonth(lease.Terms, new DateOnly(2026, 1, 1))!;

        await using var scope = factory.Services.CreateAsyncScope();
        var db = Db(scope);
        db.Charges.AddRange(Charge.ForRent(lease.Id, january, Now(factory)), Charge.ForRent(lease.Id, january, Now(factory)));

        await Assert.ThrowsAsync<ConcurrencyConflictException>(() => db.SaveChangesAsync());
    }

    [Fact]
    public async Task Two_requests_editing_the_same_record_cannot_both_win()
    {
        using var factory = new LeaseLedgerApiFactory();
        var lease = await SaveActiveLeaseAsync(factory.Services);
        await using var first = factory.Services.CreateAsyncScope();
        await using var second = factory.Services.CreateAsyncScope();
        var firstCopy = await Db(first).Renters.SingleAsync(r => r.Id == lease.RenterId);
        var secondCopy = await Db(second).Renters.SingleAsync(r => r.Id == lease.RenterId);
        var versionBefore = firstCopy.Version;

        firstCopy.Update(RenterType.Individual, "First edit", null, null, Now(factory));
        await Db(first).SaveChangesAsync();
        secondCopy.Update(RenterType.Individual, "Second edit", null, null, Now(factory));

        await Assert.ThrowsAsync<ConcurrencyConflictException>(() => Db(second).SaveChangesAsync());
        Assert.NotEqual(versionBefore, firstCopy.Version);
        await using var check = factory.Services.CreateAsyncScope();
        Assert.Equal("First edit", (await Db(check).Renters.SingleAsync(r => r.Id == lease.RenterId)).Name);
    }

    [Fact]
    public async Task Credit_on_a_saved_payment_is_allocated_to_a_charge_raised_later()
    {
        // Regression test: allocations added to an already-saved payment were once written as updates and failed.
        using var factory = new LeaseLedgerApiFactory();
        var lease = await SaveActiveLeaseAsync(factory.Services);
        Guid paymentId;

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = Db(scope);
            var tracked = await db.Leases.SingleAsync(l => l.Id == lease.Id);
            var charges = RentCharging.RaiseMissing(tracked, [], Today, Now(factory)).ToList();
            var payment = Payment.Record(tracked, 1500m, Today, PaymentMethod.BankTransfer, null, null, Today, Now(factory));
            LeaseAccount.ApplyCredit(charges, [payment], Now(factory));
            db.Charges.AddRange(charges);
            db.Payments.Add(payment);
            await db.SaveChangesAsync();
            paymentId = payment.Id;
        }

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = Db(scope);
            var tracked = await db.Leases.SingleAsync(l => l.Id == lease.Id);
            var charges = await db.Charges.Where(c => c.LeaseId == lease.Id).ToListAsync();
            var payments = await db.Payments.Include(p => p.Allocations).Where(p => p.LeaseId == lease.Id).ToListAsync();
            var february = RentCharging.RaiseMissing(tracked, charges, new DateOnly(2026, 2, 2), Now(factory));
            db.Charges.AddRange(february);
            LeaseAccount.ApplyCredit(charges.Concat(february).ToList(), payments, Now(factory));
            await db.SaveChangesAsync();
        }

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var db = Db(scope);
            var payment = await db.Payments.Include(p => p.Allocations).SingleAsync(p => p.Id == paymentId);
            var february = await db.Charges.SingleAsync(c => c.LeaseId == lease.Id && c.BillingMonth == new DateOnly(2026, 2, 1));

            Assert.Equal(new[] { 1000m, 500m }, payment.Allocations.Select(a => a.Amount).OrderDescending());
            Assert.Equal(0m, payment.UnappliedAmount);
            Assert.Equal(500m, february.AmountPaid);
        }
    }

    [Fact]
    public async Task Every_change_to_a_lease_is_audited_with_the_actor_and_before_and_after_values()
    {
        using var factory = new LeaseLedgerApiFactory();
        var lease = await SaveActiveLeaseAsync(factory.Services);

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            scope.ServiceProvider.GetRequiredService<ActorContext>().Set("tester");
            var db = Db(scope);
            var tracked = await db.Leases.SingleAsync(l => l.Id == lease.Id);
            tracked.Terminate("Renter relocating", Today, Today, Now(factory));
            await db.SaveChangesAsync();
        }

        await using var check = factory.Services.CreateAsyncScope();
        var entries = await Db(check).AuditEntries.Where(a => a.LeaseId == lease.Id).OrderBy(a => a.Id).ToListAsync();

        Assert.Equal(new[] { "Created", "Terminated" }, entries.Select(a => a.Action));
        Assert.Equal(new[] { ActorContext.Api, "tester" }, entries.Select(a => a.Actor));
        Assert.All(entries, a => Assert.Equal("Lease", a.EntityType));

        using var changes = JsonDocument.Parse(entries[1].Changes);
        var status = changes.RootElement.GetProperty("status");
        Assert.Equal("Active", status.GetProperty("from").GetString());
        Assert.Equal("Terminated", status.GetProperty("to").GetString());
        Assert.Equal("Renter relocating", changes.RootElement.GetProperty("terminationReason").GetProperty("to").GetString());
        Assert.False(changes.RootElement.TryGetProperty("monthlyRent", out _));
    }

    [Fact]
    public async Task Domain_events_are_dispatched_only_after_a_successful_save()
    {
        var recorder = new RecordingHandler();
        using var factory = new LeaseLedgerApiFactory(
            configureServices: services => services.AddSingleton<IDomainEventHandler<LeaseActivated>>(recorder));
        var lease = await SaveActiveLeaseAsync(factory.Services);
        Assert.Equal(lease.Id, Assert.Single(recorder.Received).LeaseId);

        await using var scope = factory.Services.CreateAsyncScope();
        var db = Db(scope);
        var nextYear = Lease.CreateDraft(lease.UnitId, lease.RenterId, new DateOnly(2027, 1, 1), new DateOnly(2027, 12, 31), 1000m, 1, 0m, null, Now(factory));
        nextYear.Activate(Today, [], Now(factory));
        var january = RentSchedule.ForMonth(lease.Terms, new DateOnly(2026, 1, 1))!;
        db.Leases.Add(nextYear);
        db.Charges.AddRange(Charge.ForRent(lease.Id, january, Now(factory)), Charge.ForRent(lease.Id, january, Now(factory)));

        await Assert.ThrowsAsync<ConcurrencyConflictException>(() => db.SaveChangesAsync());
        Assert.Single(recorder.Received);
    }

    [Fact]
    public async Task Timestamps_are_stored_as_utc_and_read_back_as_the_same_instant()
    {
        using var factory = new LeaseLedgerApiFactory();
        var local = new DateTimeOffset(2026, 1, 10, 14, 30, 15, TimeSpan.FromHours(5));
        Guid id;

        await using (var scope = factory.Services.CreateAsyncScope())
        {
            var property = Property.Create("Test Property", "1 Test Street", null, "Test City", null, "00000", local);
            Db(scope).Properties.Add(property);
            await Db(scope).SaveChangesAsync();
            id = property.Id;
        }

        await using var check = factory.Services.CreateAsyncScope();
        var stored = await Db(check).Properties.SingleAsync(p => p.Id == id);

        Assert.Equal(local, stored.CreatedAt);
        Assert.Equal(TimeSpan.Zero, stored.CreatedAt.Offset);
    }

    private static LeaseLedgerDbContext Db(AsyncServiceScope scope) => scope.ServiceProvider.GetRequiredService<LeaseLedgerDbContext>();

    private static DateTimeOffset Now(LeaseLedgerApiFactory factory) => factory.Clock.GetUtcNow();

    /// <summary>Saves a property, unit, renter and a lease activated on 1 January 2026 for the whole year.</summary>
    private static async Task<Lease> SaveActiveLeaseAsync(IServiceProvider services)
    {
        var now = services.GetRequiredService<TimeProvider>().GetUtcNow();
        await using var scope = services.CreateAsyncScope();
        var db = Db(scope);

        var property = Property.Create("Test Property", "1 Test Street", null, "Test City", null, "00000", now);
        var unit = Unit.Create(property.Id, "1", null, null, now);
        var renter = Renter.Create(RenterType.Individual, "Test Renter", null, null, now);
        var lease = Lease.CreateDraft(unit.Id, renter.Id, new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31), 1000m, 1, 0m, null, now);
        lease.Activate(new DateOnly(2026, 1, 1), [], now);

        db.Properties.Add(property);
        db.Units.Add(unit);
        db.Renters.Add(renter);
        db.Leases.Add(lease);
        await db.SaveChangesAsync();
        return lease;
    }

    private sealed class RecordingHandler : IDomainEventHandler<LeaseActivated>
    {
        private readonly List<LeaseActivated> _received = [];

        public IReadOnlyList<LeaseActivated> Received => _received;

        public Task HandleAsync(LeaseActivated domainEvent, CancellationToken cancellationToken)
        {
            _received.Add(domainEvent);
            return Task.CompletedTask;
        }
    }
}
