using LeaseLedger.Application.Abstractions;
using LeaseLedger.Domain.Charges;
using LeaseLedger.Domain.Payments;
using Microsoft.EntityFrameworkCore;

namespace LeaseLedger.Application.Common;

internal static class QueryHelpers
{
    public const string LikeEscape = "\\";

    /// <summary>A LIKE pattern matching values that contain <paramref name="term"/>, with wildcards in the term escaped.</summary>
    public static string ContainsPattern(string term)
    {
        var escaped = term.Trim()
            .Replace(LikeEscape, LikeEscape + LikeEscape, StringComparison.Ordinal)
            .Replace("%", LikeEscape + "%", StringComparison.Ordinal)
            .Replace("_", LikeEscape + "_", StringComparison.Ordinal);
        return $"%{escaped}%";
    }

    /// <summary>Loads a lease's charges and payments (with allocations), tracked, for the ledger operations to work on.</summary>
    public static async Task<(List<Charge> Charges, List<Payment> Payments)> LoadLedgerAsync(
        this ILeaseLedgerDbContext db,
        Guid leaseId,
        CancellationToken cancellationToken)
    {
        var charges = await db.Charges.Where(c => c.LeaseId == leaseId).ToListAsync(cancellationToken);
        var payments = await db.Payments.Include(p => p.Allocations).Where(p => p.LeaseId == leaseId).ToListAsync(cancellationToken);
        return (charges, payments);
    }
}
