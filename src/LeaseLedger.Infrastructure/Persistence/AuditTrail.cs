using System.Text.Json;
using System.Text.Json.Serialization;
using LeaseLedger.Domain.Audit;
using LeaseLedger.Domain.Charges;
using LeaseLedger.Domain.Common;
using LeaseLedger.Domain.Leases;
using LeaseLedger.Domain.Payments;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace LeaseLedger.Infrastructure.Persistence;

/// <summary>Turns pending changes to <see cref="IAuditable"/> entities into audit entries with field-level before/after values.</summary>
internal static class AuditTrail
{
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DictionaryKeyPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() },
    };

    private static readonly HashSet<string> NotAudited = [nameof(Entity.Id), nameof(Entity.Version), "CreatedAt", "UpdatedAt"];

    public static List<AuditEntry> Capture(ChangeTracker changeTracker, string actor, DateTimeOffset now)
    {
        var auditEntries = new List<AuditEntry>();
        var changed = changeTracker.Entries()
            .Where(e => e.Entity is IAuditable && e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)
            .ToList();

        foreach (var entry in changed)
        {
            var changes = DescribeChanges(entry);
            if (entry.State == EntityState.Modified && changes.Count == 0)
            {
                continue;
            }

            auditEntries.Add(AuditEntry.Create(
                entry.Metadata.ClrType.Name,
                ((Entity)entry.Entity).Id,
                ((IAuditable)entry.Entity).AuditLeaseId,
                ResolveAction(entry),
                JsonSerializer.Serialize(changes, Json),
                actor,
                now));
        }

        return auditEntries;
    }

    private static Dictionary<string, object?> DescribeChanges(EntityEntry entry)
    {
        var changes = new Dictionary<string, object?>();
        foreach (var property in entry.Properties.Where(p => !NotAudited.Contains(p.Metadata.Name)))
        {
            switch (entry.State)
            {
                case EntityState.Added:
                    changes[property.Metadata.Name] = property.CurrentValue;
                    break;
                case EntityState.Deleted:
                    changes[property.Metadata.Name] = property.OriginalValue;
                    break;
                case EntityState.Modified when property.IsModified && !Equals(property.OriginalValue, property.CurrentValue):
                    changes[property.Metadata.Name] = new { From = property.OriginalValue, To = property.CurrentValue };
                    break;
            }
        }

        return changes;
    }

    private static string ResolveAction(EntityEntry entry)
    {
        switch (entry.State)
        {
            case EntityState.Added:
                return entry.Entity switch
                {
                    Charge => "Raised",
                    Payment => "Recorded",
                    PaymentAllocation => "Allocated",
                    _ => "Created",
                };

            case EntityState.Deleted:
                return entry.Entity is PaymentAllocation ? "Released" : "Deleted";
        }

        if (entry.Entity is Lease && TryGetChange(entry, nameof(Lease.Status), out _, out var status))
        {
            return status switch
            {
                LeaseStatus.Active => "Activated",
                LeaseStatus.Terminated => "Terminated",
                LeaseStatus.Ended => "Ended",
                _ => "StatusChanged",
            };
        }

        if (entry.Entity is Charge)
        {
            if (TryGetChange(entry, nameof(Charge.Amount), out _, out _))
            {
                return "Adjusted";
            }

            if (TryGetChange(entry, nameof(Charge.AmountPaid), out var paidBefore, out var paidAfter))
            {
                return (decimal)paidAfter! > (decimal)paidBefore! ? "PaymentApplied" : "PaymentReleased";
            }
        }

        return entry.Entity is PaymentAllocation ? "Reduced" : "Updated";
    }

    private static bool TryGetChange(EntityEntry entry, string propertyName, out object? before, out object? after)
    {
        var property = entry.Property(propertyName);
        before = property.OriginalValue;
        after = property.CurrentValue;
        return property.IsModified && !Equals(before, after);
    }
}
