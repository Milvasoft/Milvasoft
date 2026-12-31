namespace Milvasoft.Core.EntityBases.MultiTenancy;

/// <summary>
/// Represents a Tenant of the application.
/// </summary>
public abstract class MilvaTenant : MilvaBaseTenant<TenantId>, IFullAuditable<TenantId>
{
    /// <summary>
    /// Id of tenant. Setting it also sets <see cref="MilvaBaseTenant{TKey}.TenancyName"/> when the id belongs to another tenancy,
    /// so the two stay consistent after deserialization with any serializer.
    /// </summary>
    public override TenantId Id
    {
        get => base.Id;
        set
        {
            base.Id = value;

            // TenantId lower cases the name. The casing of the current name is kept when it is the same tenancy.
            if (value.TenancyName != null && !string.Equals(value.TenancyName, TenancyName, StringComparison.OrdinalIgnoreCase))
                TenancyName = value.TenancyName;
        }
    }

    /// <summary>
    /// Display name of the Tenant.
    /// </summary>
    public virtual int BranchNo
    {
        get => base.Id.BranchNo;
    }

    /// <summary>
    /// Represents Tenant's subscription expire date.
    /// </summary>
    public DateTime SubscriptionExpireDate { get; set; }

    /// <summary>
    /// Creates a new tenant.
    /// </summary>
    protected MilvaTenant()
    {
        Id = TenantId.NewTenantId();
        TenancyName = Id.TenancyName;
        IsActive = true;
    }

    /// <summary>
    /// Creates a new tenant.
    /// </summary>
    /// <param name="tenancyName">UNIQUE name of this Tenant</param>
    /// <param name="branchNo"></param>
    protected MilvaTenant(string tenancyName, int branchNo)
    {
        Id = new TenantId(tenancyName, branchNo);
        TenancyName = tenancyName;
        IsActive = true;
    }
}