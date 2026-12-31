using FluentValidation;
using Milvasoft.Core.Abstractions.Localization;
using System.Numerics;
using System.Text.RegularExpressions;

namespace Milvasoft.Components.CQRS.Validation.Rules;

/// <summary>
/// Common validation rules. The format rules accept null, combine them with <c>NotEmpty</c> when the value is required.
/// </summary>
/// <remarks>
/// The default messages are English texts. Replace them with <c>WithMessage</c>, a resource key is localized by the validation behavior.
/// </remarks>
public static partial class MilvaRuleBuilderExtensions
{
    /// <summary>
    /// The value must be a phone number in E.164 form: <c>+</c>, the country code and the subscriber number, 7 to 15 digits.
    /// </summary>
    /// <typeparam name="T">Validated type.</typeparam>
    /// <param name="ruleBuilder">Rule of the property.</param>
    /// <returns></returns>
    public static IRuleBuilderOptions<T, string> E164PhoneNumber<T>(this IRuleBuilder<T, string> ruleBuilder)
        => ruleBuilder.Matches(E164Regex()).WithMessage("'{PropertyName}' must be a phone number in E.164 format.");

    /// <summary>
    /// The value must be an absolute <c>http</c> or <c>https</c> address without white space.
    /// </summary>
    /// <typeparam name="T">Validated type.</typeparam>
    /// <param name="ruleBuilder">Rule of the property.</param>
    /// <returns></returns>
    public static IRuleBuilderOptions<T, string> HttpUrl<T>(this IRuleBuilder<T, string> ruleBuilder)
        => ruleBuilder.Must(value => value == null || IsHttpUrl(value)).WithMessage("'{PropertyName}' must be an http or https address.");

    /// <summary>
    /// The value must consist of lower case ASCII letters and digits, with single hyphens between them.
    /// </summary>
    /// <typeparam name="T">Validated type.</typeparam>
    /// <param name="ruleBuilder">Rule of the property.</param>
    /// <returns></returns>
    public static IRuleBuilderOptions<T, string> Slug<T>(this IRuleBuilder<T, string> ruleBuilder)
        => ruleBuilder.Matches(SlugRegex()).WithMessage("'{PropertyName}' may contain lower case letters, digits and single hyphens.");

    /// <summary>
    /// The number must not be between the bounds, the bounds themselves are allowed. Use it to protect reserved values, for example
    /// the ids of seeded records.
    /// </summary>
    /// <typeparam name="T">Validated type.</typeparam>
    /// <typeparam name="TNumber">Type of the number.</typeparam>
    /// <param name="ruleBuilder">Rule of the property.</param>
    /// <param name="lowerBound">Largest allowed value below the reserved range.</param>
    /// <param name="upperBound">Smallest allowed value above the reserved range.</param>
    /// <returns></returns>
    public static IRuleBuilderOptions<T, TNumber> NotInReservedRange<T, TNumber>(this IRuleBuilder<T, TNumber> ruleBuilder,
                                                                              TNumber lowerBound,
                                                                              TNumber upperBound) where TNumber : INumber<TNumber>
        => ruleBuilder.Must(value => value <= lowerBound || value >= upperBound)
                      .WithMessage($"'{{PropertyName}}' must not be between {lowerBound} and {upperBound}.");

    /// <summary>
    /// The value must not be empty. The message is the resource of <paramref name="messageKey"/> with the localized name of the field as
    /// its format argument.
    /// </summary>
    /// <typeparam name="T">Validated type.</typeparam>
    /// <typeparam name="TProperty">Type of the property.</typeparam>
    /// <param name="ruleBuilder">Rule of the property.</param>
    /// <param name="localizer">Localizer of the message and the field name.</param>
    /// <param name="fieldKey">Resource key of the field name.</param>
    /// <param name="messageKey">Resource key of the message, for example "{0} cannot be empty.".</param>
    /// <returns></returns>
    public static IRuleBuilderOptions<T, TProperty> Required<T, TProperty>(this IRuleBuilder<T, TProperty> ruleBuilder,
                                                                           IMilvaLocalizer localizer,
                                                                           string fieldKey,
                                                                           string messageKey = "CannotBeEmpty")
        => ruleBuilder.NotEmpty().WithMessage(_ => localizer[messageKey, (string)localizer[fieldKey]]);

    /// <summary>
    /// The value is valid when <paramref name="getError"/> returns null, otherwise the returned text or resource key is the message.
    /// For example <c>RuleFor(c => c.Password).MustHaveNoError(userManager.ValidatePassword)</c>.
    /// </summary>
    /// <typeparam name="T">Validated type.</typeparam>
    /// <typeparam name="TProperty">Type of the property.</typeparam>
    /// <param name="ruleBuilder">Rule of the property.</param>
    /// <param name="getError">Returns the error of a value.</param>
    /// <returns></returns>
    public static IRuleBuilderOptions<T, TProperty> MustHaveNoError<T, TProperty>(this IRuleBuilder<T, TProperty> ruleBuilder,
                                                                                  Func<TProperty, string> getError)
        => ruleBuilder.Must((_, value, context) =>
        {
            var error = getError(value);

            if (error == null)
                return true;

            context.MessageFormatter.AppendArgument("Error", error);

            return false;
        }).WithMessage("{Error}");

    private static bool IsHttpUrl(string value)
        => (value.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || value.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
           && !value.Any(char.IsWhiteSpace)
           && Uri.TryCreate(value, UriKind.Absolute, out _);

    [GeneratedRegex(@"^\+[1-9][0-9]{6,14}\z")]
    private static partial Regex E164Regex();

    [GeneratedRegex(@"^[a-z0-9]+(-[a-z0-9]+)*\z")]
    private static partial Regex SlugRegex();
}
