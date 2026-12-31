using Milvasoft.Core.EntityBases.MultiTenancy;
using System.Text.Json.Serialization;

namespace Milvasoft.UnitTests.PropertyTests.Core.EntityBases.Fixtures;

[JsonSerializable(typeof(MilvaTenantFixture))]
public partial class TenantJsonContextFixture : JsonSerializerContext;

public class BaseTenantFixture : MilvaBaseTenant<int>
{
    public BaseTenantFixture()
    {

    }

    public BaseTenantFixture(string tenancyName) => TenancyName = tenancyName;
}

public class MilvaTenantFixture : MilvaTenant
{
    public MilvaTenantFixture() : base()
    {

    }

    public MilvaTenantFixture(string tenancyName, int branchNo) : base(tenancyName, branchNo)
    {

    }
}

