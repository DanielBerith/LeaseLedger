using LeaseLedger.Domain.Portfolio;
using LeaseLedger.Domain.Renters;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace LeaseLedger.Infrastructure.Persistence.Configurations;

internal sealed class PropertyConfiguration : IEntityTypeConfiguration<Property>
{
    public void Configure(EntityTypeBuilder<Property> builder)
    {
        builder.ToTable("Properties");
        builder.HasKey(p => p.Id);
        builder.Property(p => p.Name).HasMaxLength(Property.MaxNameLength).IsRequired();
        builder.Property(p => p.AddressLine1).HasMaxLength(Property.MaxAddressLineLength).IsRequired();
        builder.Property(p => p.AddressLine2).HasMaxLength(Property.MaxAddressLineLength);
        builder.Property(p => p.City).HasMaxLength(Property.MaxCityLength).IsRequired();
        builder.Property(p => p.Region).HasMaxLength(Property.MaxRegionLength);
        builder.Property(p => p.PostalCode).HasMaxLength(Property.MaxPostalCodeLength).IsRequired();
        builder.HasIndex(p => p.Name);
    }
}

internal sealed class UnitConfiguration : IEntityTypeConfiguration<Unit>
{
    public void Configure(EntityTypeBuilder<Unit> builder)
    {
        builder.ToTable("Units");
        builder.HasKey(u => u.Id);
        builder.Property(u => u.Label).HasMaxLength(Unit.MaxLabelLength).IsRequired();
        builder.Property(u => u.Notes).HasMaxLength(Unit.MaxNotesLength);
        builder.HasOne<Property>().WithMany().HasForeignKey(u => u.PropertyId).OnDelete(DeleteBehavior.Restrict);
        builder.HasIndex(u => new { u.PropertyId, u.Label }).IsUnique();
    }
}

internal sealed class RenterConfiguration : IEntityTypeConfiguration<Renter>
{
    public void Configure(EntityTypeBuilder<Renter> builder)
    {
        builder.ToTable("Renters");
        builder.HasKey(r => r.Id);
        builder.Property(r => r.Name).HasMaxLength(Renter.MaxNameLength).IsRequired();
        builder.Property(r => r.Email).HasMaxLength(Renter.MaxEmailLength);
        builder.Property(r => r.Phone).HasMaxLength(Renter.MaxPhoneLength);
        builder.HasIndex(r => r.Name);
    }
}
