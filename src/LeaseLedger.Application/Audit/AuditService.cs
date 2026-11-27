using System.Text.Json;
using LeaseLedger.Application.Abstractions;
using LeaseLedger.Application.Common;
using Microsoft.EntityFrameworkCore;

namespace LeaseLedger.Application.Audit;

public sealed record AuditEntryDto(
    long Id,
    DateTimeOffset OccurredAt,
    string Actor,
    string EntityType,
    Guid EntityId,
    string Action,
    JsonElement Changes);

public sealed class AuditService(ILeaseLedgerDbContext db)
{
    /// <summary>Every recorded change to the lease, its charges, payments and allocations, oldest first.</summary>
    public async Task<IReadOnlyList<AuditEntryDto>> ListForLeaseAsync(Guid leaseId, CancellationToken cancellationToken)
    {
        if (!await db.Leases.AnyAsync(l => l.Id == leaseId, cancellationToken))
        {
            throw new NotFoundException("Lease", leaseId);
        }

        var entries = await db.AuditEntries.AsNoTracking()
            .Where(a => a.LeaseId == leaseId)
            .OrderBy(a => a.Id)
            .ToListAsync(cancellationToken);

        return entries
            .Select(a =>
            {
                using var changes = JsonDocument.Parse(a.Changes);
                return new AuditEntryDto(a.Id, a.OccurredAt, a.Actor, a.EntityType, a.EntityId, a.Action, changes.RootElement.Clone());
            })
            .ToList();
    }
}
