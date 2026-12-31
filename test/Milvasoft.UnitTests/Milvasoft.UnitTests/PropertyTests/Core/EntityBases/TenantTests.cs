using FluentAssertions;
using Milvasoft.Core.EntityBases.MultiTenancy;
using Milvasoft.UnitTests.PropertyTests.Core.EntityBases.Fixtures;
using System.Text.Json;

namespace Milvasoft.UnitTests.PropertyTests.Core.EntityBases;

[System.Diagnostics.CodeAnalysis.SuppressMessage("Performance", "CA1859:Use concrete types when possible for improved performance", Justification = "<Pending>")]
[Trait("Property Getter Setters Unit Tests", "Library's models property getter setter unit tests.")]
public class TenantTests
{
    [Fact]
    public void MilvaTenant_GetUniqueIdentifier_ShouldReturnCorrectValue()
    {
        // Arrange
        var tenancyName = "milvasoft";
        var id = new TenantId(tenancyName, 1);
        MilvaTenant sut = new MilvaTenantFixture(tenancyName, 1);

        // Act
        var result = sut.GetUniqueIdentifier();

        // Assert
        result.Should().Be(id);
    }

    [Fact]
    public void MilvaTenant_PropertiesGetterSetter_ShouldReturnCorrectValue()
    {
        // Arrange & Act
        var tenancyName = "milvasoft";
        var id = new TenantId(tenancyName, 1);
        var now = DateTime.Now;
        var username = "test";
        var someString = "someString";
        MilvaTenant sut = new MilvaTenantFixture(tenancyName, 1)
        {
            CreationDate = now,
            CreatorUserName = username,
            LastModificationDate = now,
            LastModifierUserName = username,
            DeletionDate = now,
            DeleterUserName = username,
            IsDeleted = true,
            IsActive = true,
            ConnectionString = someString,
            Name = someString,
            SubscriptionExpireDate = now,
        };

        // Assert
        sut.Id.Should().Be(id);
        sut.BranchNo.Should().Be(1);
        sut.CreationDate.Should().Be(now);
        sut.CreatorUserName.Should().Be(username);
        sut.LastModificationDate.Should().Be(now);
        sut.LastModifierUserName.Should().Be(username);
        sut.DeletionDate.Should().Be(now);
        sut.DeleterUserName.Should().Be(username);
        sut.IsDeleted.Should().BeTrue();
        sut.IsActive.Should().BeTrue();
        sut.ConnectionString.Should().Be(someString);
        sut.SubscriptionExpireDate.Should().Be(now);
        sut.TenancyName.Should().Be(tenancyName);
        var sutAsMilvaBaseTenant = sut as MilvaBaseTenant<TenantId>;
        sutAsMilvaBaseTenant.TenancyName.Should().Be(tenancyName);
    }

    [Fact]
    public void MilvaTenant_Constructor_ShouldReturnCorrectValue()
    {
        // Arrange & Act
        MilvaTenant sut = new MilvaTenantFixture();

        // Assert
        sut.Id.BranchNo.Should().Be(1);
        sut.BranchNo.Should().Be(1);
        sut.TenancyName.Should().NotBeNull();
        sut.IsActive.Should().BeTrue();
    }

    [Fact]
    public void MilvaTenant_SystemTextJsonRoundTrip_ShouldRestoreTenancyName()
    {
        // Arrange
        var tenant = new MilvaTenantFixture("Milvasoft", 2) { Name = "Milvasoft Ltd" };

        // Act
        var result = JsonSerializer.Deserialize<MilvaTenantFixture>(JsonSerializer.Serialize(tenant));

        // Assert
        result.Id.Should().Be(tenant.Id);
        result.TenancyName.Should().Be("Milvasoft");
        result.Name.Should().Be("Milvasoft Ltd");
    }

    [Fact]
    public void MilvaTenant_SourceGeneratedJsonRoundTrip_ShouldRestoreTenancyName()
    {
        // Arrange
        var tenant = new MilvaTenantFixture("milvasoft", 2);

        // Act
        var json = JsonSerializer.Serialize(tenant, TenantJsonContextFixture.Default.MilvaTenantFixture);
        var result = JsonSerializer.Deserialize(json, TenantJsonContextFixture.Default.MilvaTenantFixture);

        // Assert
        result.Id.Should().Be(tenant.Id);
        result.TenancyName.Should().Be("milvasoft");
    }

    [Fact]
    public void MilvaTenant_NewtonsoftJsonRoundTrip_ShouldRestoreTenancyName()
    {
        // Arrange. The Redis accessor, and so the cached tenant store, uses Newtonsoft.Json.
        var tenant = new MilvaTenantFixture("milvasoft", 2);

        // Act
        var result = Newtonsoft.Json.JsonConvert.DeserializeObject<MilvaTenantFixture>(Newtonsoft.Json.JsonConvert.SerializeObject(tenant));

        // Assert
        result.Id.Should().Be(tenant.Id);
        result.TenancyName.Should().Be("milvasoft");
    }

    [Fact]
    public void MilvaTenant_IdSetterWithSameTenancyName_ShouldKeepTenancyNameCasing()
    {
        // Arrange
        var tenant = new MilvaTenantFixture("Milvasoft", 1)
        {
            // Act
            Id = new TenantId("Milvasoft", 2)
        };

        // Assert
        tenant.BranchNo.Should().Be(2);
        tenant.TenancyName.Should().Be("Milvasoft");
    }

    [Fact]
    public void MilvaBaseTenant_SystemTextJsonRoundTrip_ShouldRestoreTenancyName()
    {
        // Arrange
        var tenant = new BaseTenantFixture("Milvasoft") { Id = 5 };

        // Act
        var result = JsonSerializer.Deserialize<BaseTenantFixture>(JsonSerializer.Serialize(tenant));

        // Assert
        result.Id.Should().Be(5);
        result.TenancyName.Should().Be("Milvasoft");
    }
}
