using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Milvasoft.Attributes.Annotations;
using Milvasoft.Components.Rest.LinkedWithFormatters;
using Milvasoft.Components.Rest.MilvaResponse;
using Milvasoft.Components.Rest.OptionsDataFetcher.EnumValueFetcher;
using Milvasoft.Core.Abstractions.Localization;
using Milvasoft.Interception.Interceptors.Response;
using Milvasoft.Types.Classes;
using Moq;

namespace Milvasoft.UnitTests.ComponentsTests.RestTests;

[Trait("Rest Components Unit Tests", "Milvasoft.Components.Rest project unit tests.")]
public class LinkedWithFormatterTests
{
    private const string _shipmentStateKey = "Enum.ShipmentState";

    [Theory]
    [InlineData(ShipmentState.Sent, "Gönderildi")]
    [InlineData(ShipmentState.Lost, "Lost")]
    [InlineData((ShipmentState)99, "99")]
    [InlineData(null, null)]
    [InlineData("text", "text")]
    [InlineData(OtherState.Sent, "Sent")]
    public void EnumFormatterFormat_WithLocalizer_ShouldReturnLocalizedNameOrFallback(object value, string expected)
    {
        // Arrange
        var formatter = new EnumFormatter<ShipmentState>(CreateLocalizer(new() { ["ShipmentState.Sent"] = "Gönderildi" }));

        // Act
        var result = formatter.Format(value);

        // Assert
        result.Should().Be(expected);
    }

    [Fact]
    public void EnumFormatterFormat_WithoutLocalizer_ShouldReturnTheNameOfTheValue()
    {
        // Arrange
        var formatter = new EnumFormatter<ShipmentState>();

        // Act
        var result = formatter.Format(ShipmentState.Sent);

        // Assert
        result.Should().Be("Sent");
    }

    [Theory]
    [InlineData(true, "Evet")]
    [InlineData(false, "No")]
    [InlineData(null, null)]
    [InlineData("text", "text")]
    public void YesNoFormatterFormat_WithLocalizer_ShouldReturnLocalizedTextOrKey(object value, string expected)
    {
        // Arrange
        var formatter = new YesNoFormatter(CreateLocalizer(new() { ["Yes"] = "Evet" }));

        // Act
        var result = formatter.Format(value);

        // Assert
        result.Should().Be(expected);
    }

    [Fact]
    public void YesNoFormatterFormat_WithOptions_ShouldUseTheConfiguredKeys()
    {
        // Arrange
        var formatter = new YesNoFormatter(options: new YesNoFormatterOptions { YesKey = "Active", NoKey = "Passive" });

        // Act
        var texts = new[] { formatter.Format(true), formatter.Format(false) };

        // Assert
        texts.Should().Equal("Active", "Passive");
    }

    [Fact]
    public void AddMilvaLinkedWithFormatters_WithoutLocalizer_ShouldRegisterResolvableFormatters()
    {
        // Arrange
        using var provider = new ServiceCollection().AddMilvaLinkedWithFormatters(typeof(LinkedWithFormatterTests).Assembly).BuildServiceProvider(validateScopes: true);
        using var scope = provider.CreateScope();

        // Act
        var enumFormatter = scope.ServiceProvider.GetKeyedService<ILinkedWithFormatter>(_shipmentStateKey);
        var yesNoFormatter = scope.ServiceProvider.GetKeyedService<ILinkedWithFormatter>(YesNoFormatter.FormatterName);

        // Assert
        enumFormatter.Should().BeOfType<EnumFormatter<ShipmentState>>();
        enumFormatter.Format(ShipmentState.Sent).Should().Be("Sent");
        yesNoFormatter.Should().BeOfType<YesNoFormatter>();
        yesNoFormatter.Format(true).Should().Be("Yes");
    }

    [Fact]
    public void AddMilvaLinkedWithFormatters_WithYesNoOptions_ShouldUseTheLastConfiguredKeys()
    {
        // Arrange
        var services = new ServiceCollection();

        services.AddMilvaLinkedWithFormatters();
        services.AddMilvaLinkedWithFormatters(o => o.YesKey = "First");
        services.AddMilvaLinkedWithFormatters(o => o.YesKey = "Active", typeof(LinkedWithFormatterTests).Assembly);

        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();

        // Act
        var formatter = scope.ServiceProvider.GetRequiredKeyedService<ILinkedWithFormatter>(YesNoFormatter.FormatterName);

        // Assert
        formatter.Format(true).Should().Be("Active");
        formatter.Format(false).Should().Be("No");
        scope.ServiceProvider.GetKeyedService<ILinkedWithFormatter>(_shipmentStateKey).Should().NotBeNull();
    }

    [Fact]
    public void AddMilvaLinkedWithFormatters_WhenKeyIsAlreadyRegistered_ShouldNotRegisterItAgain()
    {
        // Arrange
        var services = new ServiceCollection();
        var assembly = typeof(LinkedWithFormatterTests).Assembly;

        services.AddKeyedScoped<ILinkedWithFormatter, CustomFormatter>(_shipmentStateKey);

        // Act
        services.AddMilvaLinkedWithFormatters(assembly, assembly);
        services.AddMilvaLinkedWithFormatters(assembly);

        // Assert
        services.Where(d => Equals(d.ServiceKey, _shipmentStateKey)).Should().ContainSingle().Which.KeyedImplementationType.Should().Be(typeof(CustomFormatter));
        services.Where(d => Equals(d.ServiceKey, YesNoFormatter.FormatterName)).Should().ContainSingle();
    }

    [Fact]
    public void AddMilvaOptionsDataFetchers_WhenCalledTwice_ShouldRegisterEachFetcherOnce()
    {
        // Arrange
        var services = new ServiceCollection();

        // Act
        services.AddMilvaOptionsDataFetchers();
        services.AddMilvaOptionsDataFetchers();

        // Assert
        services.Should().HaveCount(2);

        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();

        scope.ServiceProvider.GetKeyedService<IOptionsDataFetcher>(EnumLocalizedValueFetcher.FetcherName).Should().BeOfType<EnumLocalizedValueFetcher>();
        scope.ServiceProvider.GetKeyedService<IOptionsDataFetcher>(BoolLocalizedValueFetcher.FetcherName).Should().BeOfType<BoolLocalizedValueFetcher>();
    }

    [Fact]
    public void GenerateMetadata_WithLinkedProperties_ShouldFillThemWithTheRegisteredFormatters()
    {
        // Arrange
        var services = new ServiceCollection();

        services.AddMilvaLinkedWithFormatters(typeof(LinkedWithFormatterTests).Assembly);
        services.AddSingleton(CreateLocalizer(new() { ["ShipmentState.Sent"] = "Gönderildi", ["Yes"] = "Evet" }));

        using var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();

        var response = Response<ShipmentDto>.Success(new ShipmentDto { State = ShipmentState.Sent, IsInsured = true });

        // Act
        new ResponseMetadataGenerator(scope.ServiceProvider).GenerateMetadata(response);

        // Assert
        response.Data.StateName.Should().Be("Gönderildi");
        response.Data.IsInsuredText.Should().Be("Evet");
    }

    private static IMilvaLocalizer CreateLocalizer(Dictionary<string, string> resources)
    {
        var localizer = new Mock<IMilvaLocalizer>();

        localizer.Setup(l => l[It.IsAny<string>()])
                 .Returns((string key) => new LocalizedValue(key, resources.GetValueOrDefault(key, key), resources.ContainsKey(key)));

        return localizer.Object;
    }

    #region Fixture

    public enum ShipmentState
    {
        Sent = 1,
        Lost = 2
    }

    public enum OtherState
    {
        Sent = 1
    }

    /// <summary>
    /// The assembly scan has to skip enums of open generic types.
    /// </summary>
    public class GenericHolder<T>
    {
        public enum NestedState
        {
            None
        }

        public T Value { get; set; }
    }

    public class ShipmentDto
    {
        public ShipmentState State { get; set; }

        [LinkedWith<EnumFormatter<ShipmentState>>(nameof(State), $"{EnumFormatter<ShipmentState>.FormatterName}.{nameof(ShipmentState)}")]
        public string StateName { get; set; }

        public bool IsInsured { get; set; }

        [LinkedWith<YesNoFormatter>(nameof(IsInsured), YesNoFormatter.FormatterName)]
        public string IsInsuredText { get; set; }
    }

    private sealed class CustomFormatter : ILinkedWithFormatter
    {
        public object Format(object value) => "custom";
    }

    #endregion
}
