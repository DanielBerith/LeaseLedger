using LeaseLedger.Domain.Leases;

namespace LeaseLedger.UnitTests;

internal static class TestData
{
    public static readonly DateTimeOffset Now = new(2026, 1, 1, 9, 0, 0, TimeSpan.Zero);

    public static readonly Guid UnitA = Guid.Parse("00000000-0000-0000-0000-00000000000a");

    public static readonly Guid UnitB = Guid.Parse("00000000-0000-0000-0000-00000000000b");

    public static DateOnly D(int year, int month, int day) => new(year, month, day);

    public static Lease Draft(
        DateOnly start,
        DateOnly end,
        decimal rent = 1000m,
        int dueDay = 1,
        decimal escalation = 0m,
        Guid? unitId = null) =>
        Lease.CreateDraft(unitId ?? UnitA, Guid.NewGuid(), start, end, rent, dueDay, escalation, notes: null, Now);

    public static Lease Active(
        DateOnly start,
        DateOnly end,
        decimal rent = 1000m,
        int dueDay = 1,
        decimal escalation = 0m,
        DateOnly? activatedOn = null,
        Guid? unitId = null)
    {
        var lease = Draft(start, end, rent, dueDay, escalation, unitId);
        lease.Activate(activatedOn ?? start, [], Now);
        return lease;
    }
}
