using LeaseLedger.Application.Abstractions;
using LeaseLedger.Application.Common;
using LeaseLedger.Domain.Charges;
using LeaseLedger.Domain.Common;
using LeaseLedger.Domain.Leases;
using LeaseLedger.Domain.Ledger;
using LeaseLedger.Domain.Payments;
using LeaseLedger.Domain.Portfolio;
using LeaseLedger.Domain.Renters;
using LeaseLedger.Domain.Rent;
using LeaseLedger.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace LeaseLedger.Infrastructure.Seeding;

public sealed class SeedOptions
{
    public const string SectionName = "Seed";

    public bool Enabled { get; set; }
}

/// <summary>
/// Demo data, built through the domain model so it obeys the same rules as real data.
/// All dates are relative to today, so each case is current whenever the seed runs:
/// <list type="bullet">
/// <item>Sample Apartments 101: started 26 months ago with 3% escalation, past two anniversaries, paid up with 100.00 credit.</item>
/// <item>Sample Apartments 102: started on the 15th of last month, so the first month is prorated.</item>
/// <item>Sample Apartments 201: in arrears; five months paid, the sixth part-paid, the rest unpaid.</item>
/// <item>Sample Townhomes A: a company lease ending in 21 days (about to expire).</item>
/// <item>Sample Townhomes B: a lease that ended last year, plus a draft lease starting next month.</item>
/// <item>Sample Apartments 202 and Sample Townhomes C: vacant.</item>
/// </list>
/// All names, addresses, emails and phone numbers are placeholders
/// (example.com addresses, phone numbers in the reserved 555-01xx range).
/// </summary>
internal sealed class DemoDataSeeder(
    LeaseLedgerDbContext db,
    IBusinessClock clock,
    ActorContext actor,
    IOptions<BillingOptions> billingOptions,
    ILogger<DemoDataSeeder> logger)
{
    public const string Actor = "system:seed";

    private readonly List<Lease> _activatedLeases = [];

    public async Task SeedAsync(CancellationToken cancellationToken)
    {
        if (await db.Properties.AnyAsync(cancellationToken))
        {
            logger.LogInformation("Database already contains data; demo seed skipped.");
            return;
        }

        actor.Set(Actor);
        var now = clock.Now;
        var today = clock.Today;
        var thisMonth = today.FirstOfMonth();

        var apartments = Property.Create("Sample Apartments", "1 Example Street", null, "Example City", "Example Region", "00000", now);
        var townhomes = Property.Create("Sample Townhomes", "2 Example Street", null, "Example City", "Example Region", "00000", now);
        db.Properties.AddRange(apartments, townhomes);

        var unit101 = Unit.Create(apartments.Id, "101", 2, null, now);
        var unit102 = Unit.Create(apartments.Id, "102", 1, null, now);
        var unit201 = Unit.Create(apartments.Id, "201", 2, null, now);
        var unit202 = Unit.Create(apartments.Id, "202", 3, "Top floor, recently renovated.", now);
        var townhouseA = Unit.Create(townhomes.Id, "A", 3, null, now);
        var townhouseB = Unit.Create(townhomes.Id, "B", 3, null, now);
        var townhouseC = Unit.Create(townhomes.Id, "C", 2, null, now);
        db.Units.AddRange(unit101, unit102, unit201, unit202, townhouseA, townhouseB, townhouseC);

        var renterA = Renter.Create(RenterType.Individual, "Demo Renter A", "renter.a@example.com", "+1 555 0101", now);
        var renterB = Renter.Create(RenterType.Individual, "Demo Renter B", "renter.b@example.com", "+1 555 0102", now);
        var renterC = Renter.Create(RenterType.Individual, "Demo Renter C", "renter.c@example.com", "+1 555 0103", now);
        var company = Renter.Create(RenterType.Company, "Demo Company Ltd", "accounts@company.example.com", "+1 555 0104", now);
        var renterE = Renter.Create(RenterType.Individual, "Demo Renter E", "renter.e@example.com", null, now);
        var renterF = Renter.Create(RenterType.Individual, "Demo Renter F", "renter.f@example.com", "+1 555 0106", now);
        db.Renters.AddRange(renterA, renterB, renterC, company, renterE, renterF);

        // Past an anniversary: rent has escalated twice (1500.00 → 1545.00 → 1591.35). Paid up, last payment 100.00 over.
        var anniversaryStart = thisMonth.AddMonths(-26);
        SeedActiveLease(unit101, renterA, anniversaryStart, anniversaryStart.AddYears(3).AddDays(-1), 1500m, dueDay: 1, escalation: 3m,
            lines => lines.Select((line, i) => (line.Amount + (i == lines.Count - 1 ? 100m : 0m), line.DueDate)));

        // Mid-month start: moved in on the 15th of last month, so that month is prorated. Paid up.
        var midMonthStart = thisMonth.AddMonths(-1).AddDays(14);
        SeedActiveLease(unit102, renterB, midMonthStart, midMonthStart.AddYears(1).AddDays(-1), 1100m, dueDay: 1, escalation: 2.5m,
            lines => lines.Select(line => (line.Amount, line.DueDate)));

        // In arrears: five months paid in full, 600.00 towards the sixth, nothing since.
        var arrearsStart = thisMonth.AddMonths(-7);
        SeedActiveLease(unit201, renterC, arrearsStart, arrearsStart.AddYears(1).AddDays(-1), 1350m, dueDay: 5, escalation: 3m,
            lines => lines.Take(5).Select(line => (line.Amount, line.DueDate))
                .Append((600m, lines[5].DueDate.AddDays(3))));

        // About to expire: ends in 21 days. Paid up.
        var expiringEnd = today.AddDays(21);
        SeedActiveLease(townhouseA, company, expiringEnd.AddYears(-1).AddDays(1), expiringEnd, 2400m, dueDay: 1, escalation: 4m,
            lines => lines.Select(line => (line.Amount, line.DueDate)));

        // History: a one-year lease that ended last year, paid in full. The billing pass moves it to Ended.
        var endedStart = thisMonth.AddMonths(-30);
        SeedActiveLease(townhouseB, renterE, endedStart, endedStart.AddYears(1).AddDays(-1), 1200m, dueDay: 1, escalation: 0m,
            lines => lines.Select(line => (line.Amount, line.DueDate)));

        // A draft for the now-vacant townhouse B, starting next month, ready to activate.
        var draftStart = thisMonth.AddMonths(1);
        db.Leases.Add(Lease.CreateDraft(townhouseB.Id, renterF.Id, draftStart, draftStart.AddYears(1).AddDays(-1), 1250m, 1, 2.5m,
            "Awaiting signed agreement.", now));

        await db.SaveChangesAsync(cancellationToken);
        logger.LogInformation("Seeded demo data: 2 properties, 7 units, 6 renters, 6 leases.");
    }

    private void SeedActiveLease(
        Unit unit,
        Renter renter,
        DateOnly start,
        DateOnly end,
        decimal rent,
        int dueDay,
        decimal escalation,
        Func<IReadOnlyList<RentScheduleLine>, IEnumerable<(decimal Amount, DateOnly ReceivedOn)>> paymentPlan)
    {
        var now = clock.Now;
        var today = clock.Today;

        var lease = Lease.CreateDraft(unit.Id, renter.Id, start, end, rent, dueDay, escalation, notes: null, now);
        lease.Activate(activatedOn: Dates.Min(start, today), _activatedLeases, now);
        _activatedLeases.Add(lease);

        var dueLines = RentCharging.BillableLines(lease, today).ToList();
        var payments = paymentPlan(dueLines)
            .Select(p => Payment.Record(lease, p.Amount, Dates.Min(p.ReceivedOn, today), PaymentMethod.BankTransfer, "Standing order", null, today, now))
            .ToList();

        var result = LeaseBilling.Run(lease, [], payments, today, billingOptions.Value.ExpiryNoticeDays, now);

        db.Leases.Add(lease);
        db.Charges.AddRange(result.RaisedCharges);
        db.Payments.AddRange(payments);
    }
}
