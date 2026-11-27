namespace LeaseLedger.Domain.Common;

/// <summary>
/// Marks an entity whose every change is written to the audit trail.
/// The lease id lets the trail for one lease be read back in one query.
/// </summary>
public interface IAuditable
{
    Guid AuditLeaseId { get; }
}
