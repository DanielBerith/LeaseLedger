using LeaseLedger.Domain.Audit;
using LeaseLedger.Domain.Charges;
using LeaseLedger.Domain.Leases;
using LeaseLedger.Domain.Payments;
using LeaseLedger.Domain.Portfolio;
using LeaseLedger.Domain.Renters;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LeaseLedger.Infrastructure.Persistence.Configurations;

internal sealed class LeaseConfiguration : IEntityTypeConfiguration<Lease>
{
    public void Configure(EntityTypeBuilder<Lease> builder)
    {
        builder.ToTable("Leases");
        builder.HasKey(l => l.Id);
        builder.Property(l => l.MonthlyRent).HasPrecision(18, 2);
        builder.Property(l => l.AnnualEscalationPercent).HasPrecision(7, 4);
        builder.Property(l => l.Notes).HasMaxLength(Lease.MaxNotesLength);
        builder.Property(l => l.TerminationReason).HasMaxLength(Lease.MaxReasonLength);

        builder.HasOne<Unit>().WithMany().HasForeignKey(l => l.UnitId).OnDelete(DeleteBehavior.Restrict);
        builder.HasOne<Renter>().WithMany().HasForeignKey(l => l.RenterId).OnDelete(DeleteBehavior.Restrict);

        builder.HasIndex(l => new { l.UnitId, l.Status });
        builder.HasIndex(l => new { l.Status, l.EndDate });
        builder.HasIndex(l => l.RenterId);

        builder.Ignore(l => l.EffectiveEndDate);
        builder.Ignore(l => l.BillingStartDate);
        builder.Ignore(l => l.Terms);
    }
}

internal sealed class ChargeConfiguration : IEntityTypeConfiguration<Charge>
{
    public void Configure(EntityTypeBuilder<Charge> builder)
    {
        builder.ToTable("Charges");
        builder.HasKey(c => c.Id);
        builder.Property(c => c.Description).HasMaxLength(Charge.MaxDescriptionLength).IsRequired();
        builder.Property(c => c.AdjustmentNote).HasMaxLength(Charge.MaxAdjustmentNoteLength);

        builder.HasOne<Lease>().WithMany().HasForeignKey(c => c.LeaseId).OnDelete(DeleteBehavior.Restrict);

        // The database-level guarantee that a lease is never charged rent twice for the same month.
        builder.HasIndex(c => new { c.LeaseId, c.Type, c.BillingMonth })
            .IsUnique()
            .HasFilter($"\"Type\" = '{nameof(ChargeType.Rent)}' AND \"BillingMonth\" IS NOT NULL")
            .HasDatabaseName("UX_Charges_OneRentChargePerLeasePerMonth");
        builder.HasIndex(c => c.LeaseId);
        builder.HasIndex(c => new { c.IsSettled, c.DueDate });

        builder.Ignore(c => c.Outstanding);
    }
}

internal sealed class PaymentConfiguration : IEntityTypeConfiguration<Payment>
{
    public void Configure(EntityTypeBuilder<Payment> builder)
    {
        builder.ToTable("Payments");
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Reference).HasMaxLength(Payment.MaxReferenceLength);
        builder.Property(p => p.Notes).HasMaxLength(Payment.MaxNotesLength);

        builder.HasOne<Lease>().WithMany().HasForeignKey(p => p.LeaseId).OnDelete(DeleteBehavior.Restrict);
        builder.HasMany(p => p.Allocations).WithOne().HasForeignKey(a => a.PaymentId).OnDelete(DeleteBehavior.Cascade);
        builder.Navigation(p => p.Allocations).HasField("_allocations").UsePropertyAccessMode(PropertyAccessMode.Field);

        builder.HasIndex(p => new { p.LeaseId, p.ReceivedOn });
        builder.Ignore(p => p.AppliedAmount);
    }
}

internal sealed class PaymentAllocationConfiguration : IEntityTypeConfiguration<PaymentAllocation>
{
    public void Configure(EntityTypeBuilder<PaymentAllocation> builder)
    {
        builder.ToTable("PaymentAllocations");
        builder.HasKey(a => a.Id);
        builder.HasOne<Charge>().WithMany().HasForeignKey(a => a.ChargeId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(a => a.LeaseId);
    }
}

internal sealed class AuditEntryConfiguration : IEntityTypeConfiguration<AuditEntry>
{
    public void Configure(EntityTypeBuilder<AuditEntry> builder)
    {
        builder.ToTable("AuditEntries");
        builder.HasKey(a => a.Id);
        builder.Property(a => a.Id).ValueGeneratedOnAdd();
        builder.Property(a => a.EntityType).HasMaxLength(50).IsRequired();
        builder.Property(a => a.Action).HasMaxLength(50).IsRequired();
        builder.Property(a => a.Actor).HasMaxLength(100).IsRequired();
        builder.Property(a => a.Changes).IsRequired();
        builder.HasIndex(a => new { a.LeaseId, a.Id });
        builder.HasIndex(a => new { a.EntityType, a.EntityId });
    }
}
