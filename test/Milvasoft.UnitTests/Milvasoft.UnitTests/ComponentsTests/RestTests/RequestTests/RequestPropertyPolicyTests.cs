using FluentAssertions;
using Milvasoft.Attributes.Annotations;
using Milvasoft.Components.Rest.Enums;
using Milvasoft.Components.Rest.Request;
using Milvasoft.Core.Exceptions;
using System.Text.Json;

namespace Milvasoft.UnitTests.ComponentsTests.RestTests.RequestTests;

/// <summary>
/// Clients may only filter, sort and aggregate by allowed properties; In/NotIn filters are applied; row counts are capped.
/// </summary>
[Trait("Rest Components Unit Tests", "Milvasoft.Components.Rest project unit tests.")]
public class RequestPropertyPolicyTests
{
    [Theory]
    [InlineData(nameof(PolicyEntity.PasswordHash))]
    [InlineData(nameof(PolicyEntity.SecurityStamp))]
    [InlineData(nameof(PolicyEntity.ClientSecret))]
    [InlineData(nameof(PolicyEntity.NotFilterable))]
    [InlineData(nameof(PolicyEntity.EncryptedValue))]
    [InlineData(nameof(PolicyEntity.HiddenValue))]
    public void Filter_BySensitiveOrDeniedProperty_ShouldBeRejected(string propertyName)
    {
        var request = new FilterRequest { Criterias = [new FilterCriteria { FilterBy = propertyName, Type = FilterType.EqualTo, Value = "x" }] };

        var act = () => request.BuildFilterExpression<PolicyEntity>();

        act.Should().Throw<MilvaUserFriendlyException>();
    }

    [Fact]
    public void Filter_BySensitiveNameExplicitlyMarkedFilterable_ShouldBeAllowed()
    {
        var request = new FilterRequest { Criterias = [new FilterCriteria { FilterBy = nameof(PolicyEntity.Token), Type = FilterType.EqualTo, Value = "a" }] };

        var expression = request.BuildFilterExpression<PolicyEntity>();

        Entities().AsQueryable().Where(expression).Should().ContainSingle().Which.Id.Should().Be(1);
    }

    [Theory]
    [InlineData(nameof(PolicyEntity.PasswordHash))]
    [InlineData("NotExists")]
    public void Sort_BySensitiveOrUnknownProperty_ShouldBeRejected(string propertyName)
    {
        var act = () => new SortRequest { SortBy = propertyName }.BuildPropertySelectorExpression<PolicyEntity>();

        act.Should().Throw<MilvaUserFriendlyException>();
    }

    [Fact]
    public void Sort_ByExplicitlyDeniedProperty_ShouldBeRejected()
        => Sort_ByExplicitlyDeniedOrUnmarkedPropertyAssert(nameof(PolicyEntity.NotFilterable));

    private static void Sort_ByExplicitlyDeniedOrUnmarkedPropertyAssert(string propertyName)
    {
        var act = () => new SortRequest { SortBy = propertyName }.BuildPropertySelectorExpression<PolicyEntity>();

        act.Should().Throw<MilvaUserFriendlyException>();
    }

    [Fact]
    public void Sort_ByPrimaryKey_ShouldBeAllowed()
    {
        new SortRequest { SortBy = nameof(PolicyEntity.Id) }.BuildPropertySelectorExpression<PolicyEntity>().Should().NotBeNull();
    }

    [Fact]
    public void Aggregate_MinOrMaxOfText_ShouldBeRejectedEvenWhenAggregatable()
    {
        foreach (var type in new[] { AggregationType.Min, AggregationType.Max })
        {
            var criteria = new AggregationCriteria { AggregateBy = nameof(PolicyEntity.Label), Type = type };

            var act = () => criteria.ApplyAggregationAsync(Entities().AsQueryable(), runAsync: false, TestContext.Current.CancellationToken);

            act.Should().ThrowAsync<MilvaUserFriendlyException>();
        }
    }

    [Fact]
    public void Aggregate_MaxOfPrimaryKey_ShouldBeAllowed()
    {
        var criteria = new AggregationCriteria { AggregateBy = nameof(PolicyEntity.Id), Type = AggregationType.Max };

        var act = () => criteria.ApplyAggregationAsync(Entities().AsQueryable(), runAsync: false, TestContext.Current.CancellationToken);

        act.Should().NotThrowAsync();
    }

    [Theory]
    [InlineData(nameof(PolicyEntity.PasswordHash))]
    [InlineData(nameof(PolicyEntity.NotAggregatable))]
    public Task Aggregate_BySensitiveOrDeniedProperty_ShouldBeRejected(string propertyName)
    {
        var criteria = new AggregationCriteria { AggregateBy = propertyName, Type = AggregationType.Count };

        var act = () => criteria.ApplyAggregationAsync(Entities().AsQueryable(), runAsync: false, TestContext.Current.CancellationToken);

        return act.Should().ThrowAsync<MilvaUserFriendlyException>();
    }

    [Fact]
    public void InFilter_WithJsonArray_ShouldBeApplied()
    {
        var value = JsonSerializer.SerializeToElement(new[] { 1, 3 });
        var request = new FilterRequest { Criterias = [new FilterCriteria { FilterBy = nameof(PolicyEntity.Id), Type = FilterType.In, Value = value }] };

        var result = Entities().AsQueryable().Where(request.BuildFilterExpression<PolicyEntity>()).Select(e => e.Id).ToList();

        result.Should().BeEquivalentTo([1, 3]);
    }

    [Fact]
    public void NotInFilter_WithList_ShouldBeApplied()
    {
        var request = new FilterRequest { Criterias = [new FilterCriteria { FilterBy = nameof(PolicyEntity.Name), Type = FilterType.NotIn, Value = new List<string> { "a" } }] };

        var result = Entities().AsQueryable().Where(request.BuildFilterExpression<PolicyEntity>()).Select(e => e.Id).ToList();

        result.Should().BeEquivalentTo([2, 3]);
    }

    [Fact]
    public void Filter_WithTooManyCriteria_ShouldBeRejected()
    {
        var criterias = Enumerable.Range(1, RequestQueryOptions.MaxCriteriaCount + 1)
                                  .Select(i => new FilterCriteria { FilterBy = nameof(PolicyEntity.Id), Type = FilterType.EqualTo, Value = i })
                                  .ToList();

        var act = () => new FilterRequest { Criterias = criterias }.BuildFilterExpression<PolicyEntity>();

        act.Should().Throw<MilvaUserFriendlyException>();
    }

    [Fact]
    public void InFilter_WithTooManyValues_ShouldBeRejected()
    {
        var value = JsonSerializer.SerializeToElement(Enumerable.Range(1, RequestQueryOptions.MaxListItemCount + 1).ToArray());
        var request = new FilterRequest { Criterias = [new FilterCriteria { FilterBy = nameof(PolicyEntity.Id), Type = FilterType.In, Value = value }] };

        var act = () => request.BuildFilterExpression<PolicyEntity>();

        act.Should().Throw<MilvaUserFriendlyException>();
    }

    [Fact]
    public void InFilter_WithoutList_ShouldBeRejected()
    {
        var request = new FilterRequest { Criterias = [new FilterCriteria { FilterBy = nameof(PolicyEntity.Id), Type = FilterType.In, Value = 1 }] };

        var act = () => request.BuildFilterExpression<PolicyEntity>();

        act.Should().Throw<MilvaUserFriendlyException>();
    }

    [Theory]
    [InlineData(nameof(PolicyEntity.PasswordHash))]
    [InlineData(nameof(PolicyEntity.SecurityStamp))]
    [InlineData(nameof(PolicyEntity.ClientSecret))]
    [InlineData(nameof(PolicyEntity.EncryptedValue))]
    [InlineData(nameof(PolicyEntity.HiddenValue))]
    public void Lookup_OfSensitiveProperty_ShouldBeRejected(string propertyName)
    {
        var act = () => RequestPropertyPolicy.EnsureAllowed(typeof(PolicyEntity).GetProperty(propertyName), RequestPropertyUsage.Lookup, propertyName);

        act.Should().Throw<MilvaUserFriendlyException>();
    }

    [Fact]
    public void Lookup_OfExplicitlyAllowedProperty_ShouldBeAllowed()
        => RequestPropertyPolicy.IsAllowed(typeof(PolicyEntity).GetProperty(nameof(PolicyEntity.Token)), RequestPropertyUsage.Lookup).Should().BeTrue();

    [Fact]
    public void Lookup_OfExplicitlyDeniedProperty_ShouldBeRejected()
        => RequestPropertyPolicy.IsAllowed(typeof(PolicyEntity).GetProperty(nameof(PolicyEntity.NotFilterable)), RequestPropertyUsage.Lookup).Should().BeFalse();

    [Fact]
    public void RowCount_AboveMaximum_ShouldBeCapped()
    {
        new ListRequest { RowCount = int.MaxValue }.RowCount.Should().Be(RequestQueryOptions.MaxRowCount);
        new CursorListRequest { RowCount = int.MaxValue }.RowCount.Should().Be(RequestQueryOptions.MaxRowCount);
        new ListRequest { RowCount = 10 }.RowCount.Should().Be(10);
    }

    #region Setup

    public class PolicyEntity
    {
        public int Id { get; set; }

        public string Name { get; set; }

        public string PasswordHash { get; set; }

        public string SecurityStamp { get; set; }

        public string ClientSecret { get; set; }

        [Filterable(true)]
        public string Token { get; set; }

        [Filterable(false)]
        public string NotFilterable { get; set; }

        [Encrypted]
        public string EncryptedValue { get; set; }

        [HideByRole("Admin")]
        public string HiddenValue { get; set; }

        [Aggregatable(false)]
        public int NotAggregatable { get; set; }

        [Aggregatable(true)]
        public string Label { get; set; }
    }

    internal static List<PolicyEntity> Entities() =>
    [
        new() { Id = 1, Name = "a", Token = "a" },
        new() { Id = 2, Name = "b", Token = "b" },
        new() { Id = 3, Name = "c", Token = "c" },
    ];

    #endregion
}

/// <summary>
/// Changes global request options, so it must not run in parallel with other tests.
/// </summary>
[CollectionDefinition(nameof(RequestQueryOptionsCollection), DisableParallelization = true)]
public class RequestQueryOptionsCollection
{
}

[Collection(nameof(RequestQueryOptionsCollection))]
[Trait("Rest Components Unit Tests", "Milvasoft.Components.Rest project unit tests.")]
public class RequestQueryOptionsStrictModeTests
{
    [Fact]
    public void StrictMode_ShouldRejectUnmarkedPropertiesForSortAndLookup()
    {
        var previous = RequestQueryOptions.RequireExplicitOptIn;
        RequestQueryOptions.RequireExplicitOptIn = true;

        try
        {
            var name = typeof(RequestPropertyPolicyTests.PolicyEntity).GetProperty(nameof(RequestPropertyPolicyTests.PolicyEntity.Name));

            RequestPropertyPolicy.IsAllowed(name, RequestPropertyUsage.Lookup).Should().BeFalse();
            new SortRequest { SortBy = nameof(RequestPropertyPolicyTests.PolicyEntity.Name) }
                .Invoking(s => s.BuildPropertySelectorExpression<RequestPropertyPolicyTests.PolicyEntity>()).Should().Throw<MilvaUserFriendlyException>();
        }
        finally
        {
            RequestQueryOptions.RequireExplicitOptIn = previous;
        }
    }

    [Fact]
    public void StrictMode_ShouldOnlyAllowExplicitlyMarkedProperties()
    {
        var previous = RequestQueryOptions.RequireExplicitOptIn;
        RequestQueryOptions.RequireExplicitOptIn = true;

        try
        {
            var act = () => new FilterRequest { Criterias = [new FilterCriteria { FilterBy = nameof(RequestPropertyPolicyTests.PolicyEntity.Name), Type = FilterType.EqualTo, Value = "a" }] }.BuildFilterExpression<RequestPropertyPolicyTests.PolicyEntity>();

            act.Should().Throw<MilvaUserFriendlyException>();

            new FilterRequest { Criterias = [new FilterCriteria { FilterBy = nameof(RequestPropertyPolicyTests.PolicyEntity.Token), Type = FilterType.EqualTo, Value = "a" }] }
                .BuildFilterExpression<RequestPropertyPolicyTests.PolicyEntity>().Should().NotBeNull();
        }
        finally
        {
            RequestQueryOptions.RequireExplicitOptIn = previous;
        }
    }

    [Fact]
    public void OptOut_ShouldAllowUnmarkedNonSensitiveProperties()
    {
        var previous = RequestQueryOptions.RequireExplicitOptIn;
        RequestQueryOptions.RequireExplicitOptIn = false;

        try
        {
            new FilterRequest { Criterias = [new FilterCriteria { FilterBy = nameof(RequestPropertyPolicyTests.PolicyEntity.Name), Type = FilterType.EqualTo, Value = "a" }] }
                .BuildFilterExpression<RequestPropertyPolicyTests.PolicyEntity>().Should().NotBeNull();

            // Sensitive properties stay rejected even when the opt-in is turned off.
            var act = () => new FilterRequest { Criterias = [new FilterCriteria { FilterBy = nameof(RequestPropertyPolicyTests.PolicyEntity.PasswordHash), Type = FilterType.EqualTo, Value = "a" }] }
                .BuildFilterExpression<RequestPropertyPolicyTests.PolicyEntity>();

            act.Should().Throw<MilvaUserFriendlyException>();
        }
        finally
        {
            RequestQueryOptions.RequireExplicitOptIn = previous;
        }
    }
}
