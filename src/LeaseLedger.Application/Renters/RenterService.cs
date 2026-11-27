using LeaseLedger.Application.Abstractions;
using LeaseLedger.Application.Common;
using LeaseLedger.Domain.Renters;
using Microsoft.EntityFrameworkCore;

namespace LeaseLedger.Application.Renters;

public sealed class RenterService(ILeaseLedgerDbContext db, IBusinessClock clock)
{
    public async Task<RenterDto> CreateAsync(RenterRequest request, CancellationToken cancellationToken)
    {
        var renter = Renter.Create(request.Type, request.Name, request.Email, request.Phone, clock.Now);
        db.Renters.Add(renter);
        await db.SaveChangesAsync(cancellationToken);
        return ToDto(renter);
    }

    public async Task<RenterDto> UpdateAsync(Guid id, RenterRequest request, CancellationToken cancellationToken)
    {
        var renter = await db.Renters.FirstOrDefaultAsync(r => r.Id == id, cancellationToken)
            ?? throw new NotFoundException("Renter", id);

        renter.Update(request.Type, request.Name, request.Email, request.Phone, clock.Now);
        await db.SaveChangesAsync(cancellationToken);
        return ToDto(renter);
    }

    public async Task<RenterDto> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        var renter = await db.Renters.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id, cancellationToken)
            ?? throw new NotFoundException("Renter", id);
        return ToDto(renter);
    }

    /// <param name="search">Optional text matched against name, email and phone.</param>
    public async Task<IReadOnlyList<RenterDto>> ListAsync(string? search, CancellationToken cancellationToken)
    {
        var query = db.Renters.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(search))
        {
            var pattern = QueryHelpers.ContainsPattern(search);
            query = query.Where(r =>
                EF.Functions.Like(r.Name, pattern, QueryHelpers.LikeEscape)
                || EF.Functions.Like(r.Email!, pattern, QueryHelpers.LikeEscape)
                || EF.Functions.Like(r.Phone!, pattern, QueryHelpers.LikeEscape));
        }

        var renters = await query.OrderBy(r => r.Name).ToListAsync(cancellationToken);
        return renters.Select(ToDto).ToList();
    }

    private static RenterDto ToDto(Renter r) => new(r.Id, r.Type, r.Name, r.Email, r.Phone, r.CreatedAt, r.UpdatedAt);
}
