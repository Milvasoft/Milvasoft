using FluentAssertions;
using FluentValidation;
using Milvasoft.Components.CQRS.Validation.Rules;
using Milvasoft.Core.Abstractions.Localization;
using Milvasoft.Types.Classes;
using Moq;

namespace Milvasoft.UnitTests.ComponentsTests.CqrsTests;

[Trait("Components CQRS Validation Unit Tests", "Milvasoft.Components.CQRS.Validation rule unit tests.")]
public class MilvaRuleBuilderExtensionsTests
{
    private sealed record Model(string Text = null, int Number = 0, long? Id = null);

    private sealed class ModelValidator : AbstractValidator<Model>
    {
        public ModelValidator(Action<ModelValidator> rules) => rules(this);
    }

    private static List<string> Validate(Model model, Action<ModelValidator> rules)
        => new ModelValidator(rules).Validate(model).Errors.Select(e => e.ErrorMessage).ToList();

    [Theory]
    [InlineData(null, true)]
    [InlineData("+905551112233", true)]
    [InlineData("+1234567", true)]
    [InlineData("+123456789012345", true)]
    [InlineData("+123456", false)]
    [InlineData("+1234567890123456", false)]
    [InlineData("+0905551112233", false)]
    [InlineData("905551112233", false)]
    [InlineData("+90 555 111 22 33", false)]
    [InlineData("+905551112233\n", false)]
    [InlineData("+90555111223\u0663", false)]
    [InlineData("", false)]
    public void E164PhoneNumber_ShouldCheckTheFormat(string value, bool isValid)
        => Validate(new Model(value), v => v.RuleFor(m => m.Text).E164PhoneNumber()).Should().HaveCount(isValid ? 0 : 1);

    [Theory]
    [InlineData(null, true)]
    [InlineData("https://example.com", true)]
    [InlineData("HTTP://example.com:8080/a?b=1#c", true)]
    [InlineData("http://localhost:5000", true)]
    [InlineData("example.com", false)]
    [InlineData("ftp://example.com", false)]
    [InlineData("javascript:alert(1)", false)]
    [InlineData("https://", false)]
    [InlineData(" https://example.com", false)]
    [InlineData("https://example.com/a b", false)]
    [InlineData("", false)]
    public void HttpUrl_ShouldAcceptOnlyAbsoluteHttpAddresses(string value, bool isValid)
        => Validate(new Model(value), v => v.RuleFor(m => m.Text).HttpUrl()).Should().HaveCount(isValid ? 0 : 1);

    [Theory]
    [InlineData(null, true)]
    [InlineData("a", true)]
    [InlineData("new-product-2", true)]
    [InlineData("New-product", false)]
    [InlineData("-a", false)]
    [InlineData("a-", false)]
    [InlineData("a--b", false)]
    [InlineData("a b", false)]
    [InlineData("ürün", false)]
    [InlineData("a\n", false)]
    public void Slug_ShouldCheckTheFormat(string value, bool isValid)
        => Validate(new Model(value), v => v.RuleFor(m => m.Text).Slug()).Should().HaveCount(isValid ? 0 : 1);

    [Theory]
    [InlineData(-1, true)]
    [InlineData(0, true)]
    [InlineData(1, false)]
    [InlineData(20, false)]
    [InlineData(21, true)]
    public void NotInReservedRange_ShouldRejectValuesBetweenTheBounds(int value, bool isValid)
        => Validate(new Model(Number: value), v => v.RuleFor(m => m.Number).NotInReservedRange(0, 21)).Should().HaveCount(isValid ? 0 : 1);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Required_ShouldReturnOneLocalizedMessageWithTheFieldName(string value)
    {
        // Arrange
        var localizer = new Mock<IMilvaLocalizer>();
        localizer.Setup(l => l["ProductName"]).Returns(new LocalizedValue("ProductName", "Product name", true));
        localizer.Setup(l => l["CannotBeEmpty", It.IsAny<object[]>()])
                 .Returns((string key, object[] arguments) => new LocalizedValue(key, $"{arguments[0]} cannot be empty.", true));

        // Act
        var errors = Validate(new Model(value), v => v.RuleFor(m => m.Text).Required(localizer.Object, "ProductName"));

        // Assert
        errors.Should().Equal("Product name cannot be empty.");
    }

    [Fact]
    public void Required_WithValueTypeAndOwnMessageKey_ShouldUseTheKey()
    {
        // Arrange
        var localizer = new Mock<IMilvaLocalizer>();
        localizer.Setup(l => l["Amount"]).Returns(new LocalizedValue("Amount", "Amount", true));
        localizer.Setup(l => l["PleaseSend", It.IsAny<object[]>()]).Returns(new LocalizedValue("PleaseSend", "Please send Amount.", true));

        // Act
        var errors = Validate(new Model(), v => v.RuleFor(m => m.Number).Required(localizer.Object, "Amount", "PleaseSend"));

        // Assert
        errors.Should().Equal("Please send Amount.");
    }

    [Theory]
    [InlineData("long enough", null)]
    [InlineData("short", "PasswordTooShort")]
    [InlineData("{x}", "PasswordTooShort")]
    public void MustHaveNoError_ShouldUseTheReturnedErrorAsMessage(string value, string expected)
    {
        // Arrange
        var callCount = 0;
        string GetError(string password)
        {
            callCount++;
            return password.Length < 8 ? "PasswordTooShort" : null;
        }

        // Act
        var errors = Validate(new Model(value), v => v.RuleFor(m => m.Text).MustHaveNoError(GetError));

        // Assert
        errors.Should().Equal(expected == null ? [] : [expected]);
        callCount.Should().Be(1);
    }

    [Fact]
    public void Rules_ShouldAllowAnotherMessage()
        => Validate(new Model("x y"), v => v.RuleFor(m => m.Text).Slug().WithMessage("InvalidSlug")).Should().Equal("InvalidSlug");
}
