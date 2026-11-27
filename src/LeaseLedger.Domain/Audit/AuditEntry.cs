namespace LeaseLedger.Domain.Audit;

/// <summary>
/// One recorded change: who changed what, when, and the field-level before/after values as JSON.
/// Written automatically for every change to a lease, charge, payment or allocation.
/// </summary>
public sealed class AuditEntry
{
    private AuditEntry()
    {
    }

    public long Id { get; private set; }

    public string EntityType { get; private set; } = string.Empty;

    public Guid EntityId { get; private set; }

    public Guid? LeaseId { get; private set; }

    public string Action { get; private set; } = string.Empty;

    public string Changes { get; private set; } = "{}";

    public string Actor { get; private set; } = string.Empty;

    public DateTimeOffset OccurredAt { get; private set; }

    public static AuditEntry Create(
        string entityType,
        Guid entityId,
        Guid? leaseId,
        string action,
        string changes,
        string actor,
        DateTimeOffset occurredAt) => new()
        {
            EntityType = entityType,
            EntityId = entityId,
            LeaseId = leaseId,
            Action = action,
            Changes = changes,
            Actor = actor,
            OccurredAt = occurredAt,
        };
}
