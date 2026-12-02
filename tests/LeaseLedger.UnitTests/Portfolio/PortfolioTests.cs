using LeaseLedger.Domain.Common;
using LeaseLedger.Domain.Portfolio;
using LeaseLedger.Domain.Renters;
using static LeaseLedger.UnitTests.TestData;

namespace LeaseLedger.UnitTests.Portfolio;

public class PropertyTests
{
    [Fact]
    public void Creating_a_property_trims_input_and_drops_blank_optional_fields()
    {
        var property = Property.Create("  Sample Apartments ", " 1 Example Street ", "   ", " Example City ", null, " 00000 ", Now);

        Assert.NotEqual(Guid.Empty, property.Id);
        Assert.Equal("Sample Apartments", property.Name);
        Assert.Equal("1 Example Street", property.AddressLine1);
        Assert.Null(property.AddressLine2);
        Assert.Equal("Example City", property.City);
        Assert.Null(property.Region);
        Assert.Equal("00000", property.PostalCode);
        Assert.Equal(Now, property.CreatedAt);
        Assert.Equal(Now, property.UpdatedAt);
    }

    [Theory]
    [InlineData("", "1 Example Street", "Example City", "00000", "Property.Name")]
    [InlineData("Sample", " ", "Example City", "00000", "Property.AddressLine1")]
    [InlineData("Sample", "1 Example Street", "", "00000", "Property.City")]
    [InlineData("Sample", "1 Example Street", "Example City", "  ", "Property.PostalCode")]
    public void Required_fields_are_enforced(string name, string addressLine1, string city, string postalCode, string expectedCode)
    {
        var error = Assert.Throws<DomainException>(() => Property.Create(name, addressLine1, null, city, null, postalCode, Now));

        Assert.Equal(expectedCode, error.Code);
        Assert.Equal(DomainErrorKind.Validation, error.Kind);
    }

    [Fact]
    public void Fields_longer_than_their_limit_are_rejected()
    {
        var tooLongName = new string('x', Property.MaxNameLength + 1);
        var tooLongPostalCode = new string('9', Property.MaxPostalCodeLength + 1);

        Assert.Equal("Property.Name", Assert.Throws<DomainException>(() =>
            Property.Create(tooLongName, "1 Example Street", null, "Example City", null, "00000", Now)).Code);
        Assert.Equal("Property.PostalCode", Assert.Throws<DomainException>(() =>
            Property.Create("Sample", "1 Example Street", null, "Example City", null, tooLongPostalCode, Now)).Code);
    }

    [Fact]
    public void Updating_a_property_changes_its_fields_but_not_its_creation_time()
    {
        var property = Property.Create("Old name", "1 Example Street", null, "Example City", null, "00000", Now);
        var later = Now.AddDays(3);

        property.Update("New name", "2 Example Street", "Building B", "Other City", "Example Region", "11111", later);

        Assert.Equal("New name", property.Name);
        Assert.Equal("2 Example Street", property.AddressLine1);
        Assert.Equal("Building B", property.AddressLine2);
        Assert.Equal("Other City", property.City);
        Assert.Equal("Example Region", property.Region);
        Assert.Equal("11111", property.PostalCode);
        Assert.Equal(Now, property.CreatedAt);
        Assert.Equal(later, property.UpdatedAt);
    }
}

public class RentalUnitTests
{
    private static readonly Guid PropertyId = Guid.NewGuid();

    [Fact]
    public void A_unit_must_belong_to_a_property_and_have_a_label()
    {
        Assert.Equal("Unit.Property", Assert.Throws<DomainException>(() => Unit.Create(Guid.Empty, "1A", null, null, Now)).Code);
        Assert.Equal("Unit.Label", Assert.Throws<DomainException>(() => Unit.Create(PropertyId, " ", null, null, Now)).Code);
        Assert.Equal("Unit.Label", Assert.Throws<DomainException>(() =>
            Unit.Create(PropertyId, new string('x', Unit.MaxLabelLength + 1), null, null, Now)).Code);
    }

    [Theory]
    [InlineData(-1, false)]
    [InlineData(0, true)]
    [InlineData(3, true)]
    [InlineData(50, true)]
    [InlineData(51, false)]
    public void Bedrooms_must_be_between_0_and_50(int bedrooms, bool valid)
    {
        if (valid)
        {
            Assert.Equal(bedrooms, Unit.Create(PropertyId, "1A", bedrooms, null, Now).Bedrooms);
        }
        else
        {
            Assert.Equal("Unit.Bedrooms", Assert.Throws<DomainException>(() => Unit.Create(PropertyId, "1A", bedrooms, null, Now)).Code);
        }
    }

    [Fact]
    public void Updating_a_unit_changes_its_details()
    {
        var unit = Unit.Create(PropertyId, "1A", 1, null, Now);

        unit.Update(" 1B ", 2, "  Corner unit  ", Now.AddHours(1));

        Assert.Equal("1B", unit.Label);
        Assert.Equal(2, unit.Bedrooms);
        Assert.Equal("Corner unit", unit.Notes);
        Assert.Equal(PropertyId, unit.PropertyId);
    }

    [Fact]
    public void Each_lease_activation_moves_the_occupancy_revision_on()
    {
        var unit = Unit.Create(PropertyId, "1A", null, null, Now);

        unit.RecordLeaseActivation(Now.AddDays(1));
        unit.RecordLeaseActivation(Now.AddDays(2));

        Assert.Equal(2, unit.OccupancyRevision);
        Assert.Equal(Now.AddDays(2), unit.UpdatedAt);
    }
}

public class RenterTests
{
    [Theory]
    [InlineData("renter@example.com")]
    [InlineData("first.last+tag@sub.example.com")]
    [InlineData("  padded@example.com  ")]
    public void Valid_emails_are_accepted(string email)
    {
        var renter = Renter.Create(RenterType.Individual, "Test Renter", email, null, Now);

        Assert.Equal(email.Trim(), renter.Email);
    }

    [Theory]
    [InlineData("no-at-sign")]
    [InlineData("@example.com")]
    [InlineData("renter@")]
    [InlineData("two@@example.com")]
    [InlineData("a@b@example.com")]
    [InlineData("has space@example.com")]
    public void Invalid_emails_are_rejected(string email)
    {
        var error = Assert.Throws<DomainException>(() => Renter.Create(RenterType.Individual, "Test Renter", email, null, Now));

        Assert.Equal("Renter.Email", error.Code);
    }

    [Fact]
    public void Blank_contact_details_are_stored_as_missing()
    {
        var renter = Renter.Create(RenterType.Company, "Test Company Ltd", "  ", "", Now);

        Assert.Equal(RenterType.Company, renter.Type);
        Assert.Null(renter.Email);
        Assert.Null(renter.Phone);
    }

    [Fact]
    public void A_name_and_a_known_type_are_required()
    {
        Assert.Equal("Renter.Name", Assert.Throws<DomainException>(() => Renter.Create(RenterType.Individual, "", null, null, Now)).Code);
        Assert.Equal("Renter.Type", Assert.Throws<DomainException>(() => Renter.Create((RenterType)99, "Test Renter", null, null, Now)).Code);
    }

    [Fact]
    public void Updating_a_renter_replaces_all_details()
    {
        var renter = Renter.Create(RenterType.Individual, "Test Renter", "old@example.com", "+1 555 0100", Now);

        renter.Update(RenterType.Company, "Test Company Ltd", "accounts@example.com", null, Now.AddDays(1));

        Assert.Equal(RenterType.Company, renter.Type);
        Assert.Equal("Test Company Ltd", renter.Name);
        Assert.Equal("accounts@example.com", renter.Email);
        Assert.Null(renter.Phone);
        Assert.Equal(Now.AddDays(1), renter.UpdatedAt);
    }
}
