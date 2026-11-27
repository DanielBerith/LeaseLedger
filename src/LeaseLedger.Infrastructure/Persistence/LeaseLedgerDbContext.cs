using LeaseLedger.Application.Abstractions;
using LeaseLedger.Application.Common;
using LeaseLedger.Domain.Audit;
using LeaseLedger.Domain.Charges;
using LeaseLedger.Domain.Common;
using LeaseLedger.Domain.Leases;
using LeaseLedger.Domain.Payments;
using LeaseLedger.Domain.Portfolio;
using LeaseLedger.Domain.Renters;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace LeaseLedger.Infrastructure.Persistence;

/// <summary>
/// On every save: refreshes concurrency tokens, writes audit entries for auditable entities in the
/// same transaction, turns write conflicts into <see cref="ConcurrencyConflictException"/>, and
/// dispatches domain events once the save has committed.
/// </summary>
public sealed class LeaseLedgerDbContext(
    DbContextOptions<LeaseLedgerDbContext> options,
    ActorContext actor,
    TimeProvider timeProvider,
    IDomainEventDispatcher domainEventDispatcher)
    : DbContext(options), ILeaseLedgerDbContext
{
    private const int SqliteConstraintUnique = 2067;

    public DbSet<Property> Properties => Set<Property>();

    public DbSet<Unit> Units => Set<Unit>();

    public DbSet<Renter> Renters => Set<Renter>();

    public DbSet<Lease> Leases => Set<Lease>();

    public DbSet<Charge> Charges => Set<Charge>();

    public DbSet<Payment> Payments => Set<Payment>();

    public DbSet<AuditEntry> AuditEntries => Set<AuditEntry>();

    public override int SaveChanges(bool acceptAllChangesOnSuccess) =>
        throw new NotSupportedException("Use SaveChangesAsync so that domain events can be dispatched.");

    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        RefreshConcurrencyTokens();
        AuditEntries.AddRange(AuditTrail.Capture(ChangeTracker, actor.Name, timeProvider.GetUtcNow()));
        var domainEvents = TakeDomainEvents();

        int written;
        try
        {
            written = await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
        }
        catch (DbUpdateConcurrencyException ex)
        {
            throw new ConcurrencyConflictException("The data was changed by another request while this one was running. Reload and try again.", ex);
        }
        catch (DbUpdateException ex) when (ex.InnerException is SqliteException { SqliteExtendedErrorCode: SqliteConstraintUnique })
        {
            throw new ConcurrencyConflictException("Another request created the same record at the same time. Reload and try again.", ex);
        }

        if (domainEvents.Count > 0)
        {
            await domainEventDispatcher.DispatchAsync(domainEvents, cancellationToken);
        }

        return written;
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(LeaseLedgerDbContext).Assembly);

        foreach (var entityType in modelBuilder.Model.GetEntityTypes().Where(t => typeof(Entity).IsAssignableFrom(t.ClrType)))
        {
            var entity = modelBuilder.Entity(entityType.ClrType);
            entity.Ignore(nameof(Entity.DomainEvents));
            entity.Property(nameof(Entity.Version)).IsConcurrencyToken();

            // The domain assigns ids. Without this, EF treats a new entity found through a navigation
            // (e.g. an allocation added to an existing payment) as an existing row and updates instead of inserting.
            entity.Property(nameof(Entity.Id)).ValueGeneratedNever();
        }
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
    {
        // SQLite cannot order or compare DateTimeOffset; store UTC DateTime text, which sorts correctly.
        configurationBuilder.Properties<DateTimeOffset>().HaveConversion<UtcDateTimeOffsetConverter>();
        configurationBuilder.Properties<decimal>().HavePrecision(18, 2);

        // Enums as readable text, so new members never need a data migration.
        configurationBuilder.Properties<LeaseStatus>().HaveConversion<string>().HaveMaxLength(20);
        configurationBuilder.Properties<ChargeType>().HaveConversion<string>().HaveMaxLength(30);
        configurationBuilder.Properties<PaymentMethod>().HaveConversion<string>().HaveMaxLength(30);
        configurationBuilder.Properties<RenterType>().HaveConversion<string>().HaveMaxLength(20);
    }

    private void RefreshConcurrencyTokens()
    {
        foreach (var entry in ChangeTracker.Entries<Entity>().Where(e => e.State == EntityState.Modified))
        {
            entry.Property(e => e.Version).CurrentValue = Guid.NewGuid();
        }
    }

    private List<IDomainEvent> TakeDomainEvents()
    {
        var entities = ChangeTracker.Entries<Entity>()
            .Select(e => e.Entity)
            .Where(e => e.DomainEvents.Count > 0)
            .ToList();

        var domainEvents = entities.SelectMany(e => e.DomainEvents).OrderBy(e => e.OccurredAt).ToList();
        entities.ForEach(e => e.ClearDomainEvents());
        return domainEvents;
    }
}
