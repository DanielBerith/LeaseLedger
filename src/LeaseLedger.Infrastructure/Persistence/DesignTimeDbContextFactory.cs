using LeaseLedger.Application.Common;
using LeaseLedger.Infrastructure.Events;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace LeaseLedger.Infrastructure.Persistence;

/// <summary>Used only by <c>dotnet ef</c> to build the model for migrations.</summary>
public sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<LeaseLedgerDbContext>
{
    public LeaseLedgerDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<LeaseLedgerDbContext>()
            .UseSqlite("Data Source=leaseledger.design.db")
            .Options;
        return new LeaseLedgerDbContext(options, new ActorContext(), TimeProvider.System, NullDomainEventDispatcher.Instance);
    }
}
