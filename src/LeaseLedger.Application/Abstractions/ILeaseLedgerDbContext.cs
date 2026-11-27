using LeaseLedger.Domain.Audit;
using LeaseLedger.Domain.Charges;
using LeaseLedger.Domain.Leases;
using LeaseLedger.Domain.Payments;
using LeaseLedger.Domain.Portfolio;
using LeaseLedger.Domain.Renters;
using Microsoft.EntityFrameworkCore;

namespace LeaseLedger.Application.Abstractions;

/// <summary>
/// The unit of work the use cases run against. Implemented in Infrastructure, which also
/// writes the audit trail, refreshes concurrency tokens and dispatches domain events on save.
/// </summary>
public interface ILeaseLedgerDbContext
{
    DbSet<Property> Properties { get; }

    DbSet<Unit> Units { get; }

    DbSet<Renter> Renters { get; }

    DbSet<Lease> Leases { get; }

    DbSet<Charge> Charges { get; }

    DbSet<Payment> Payments { get; }

    DbSet<AuditEntry> AuditEntries { get; }

    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
