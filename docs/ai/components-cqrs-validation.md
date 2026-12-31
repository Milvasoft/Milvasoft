# Milvasoft.Components.CQRS.Validation

MediatR pipeline behavior that runs FluentValidation validators and returns the errors in the Milvasoft response envelope.

**Use** to validate commands and queries of [Components.CQRS](components-cqrs.md) before their handler.
**Do not use** it for requests without a response object (`IRequest`, or a value type response): the behavior is skipped for them.

## Registration

```csharp
using FluentValidation;
using Milvasoft.Components.CQRS.Command;
using Milvasoft.Components.CQRS.Validation;
using Milvasoft.Components.Rest.MilvaResponse;

services.AddMediatR(cfg => cfg.RegisterServicesFromAssembly(typeof(Program).Assembly));

services.AddMilvaValidation(typeof(Program).Assembly);
```

`AddMilvaValidation(params Assembly[] assemblies)` registers the public validators of the assemblies as scoped services and the behavior. Without assemblies it registers only the behavior. A second call does not register anything twice.

The package depends on `FluentValidation` `12.1.1`; `FluentValidation.DependencyInjectionExtensions` is not needed.

## Example

```csharp
public record CreateProductCommand(string Name) : ICommand<int>;

public class CreateProductCommandValidator : AbstractValidator<CreateProductCommand>
{
    public CreateProductCommandValidator()
    {
        RuleFor(c => c.Name).NotEmpty().WithMessage("ProductNameRequired");
    }
}
```

An empty name returns, without calling the handler:

```json
{
  "isSuccess": false,
  "statusCode": 400,
  "messages": [ { "key": "Name", "message": "Product name is required.", "type": 2 } ]
}
```

## Rules

`using Milvasoft.Components.CQRS.Validation.Rules;`

| Rule | Valid when |
|---|---|
| `E164PhoneNumber()` | `+`, country code and number, 7 to 15 digits |
| `HttpUrl()` | absolute `http` or `https` address without white space |
| `Slug()` | lower case ASCII letters and digits with single hyphens between them |
| `NotInReservedRange(lower, upper)` | a number is `<= lower` or `>= upper`, for reserved ids |
| `Required(localizer, fieldKey, messageKey = "CannotBeEmpty")` | not empty; message is `localizer[messageKey, localizer[fieldKey]]` |
| `MustHaveNoError(getError)` | `getError(value)` returns null; otherwise its result is the message |

The first three accept null, add `NotEmpty()` when the value is required. For emails use `EmailAddress()` of FluentValidation. Default messages are English; `WithMessage("ResourceKey")` replaces them with a localized one.

```csharp
RuleFor(c => c.Phone).Required(localizer, "PhoneNumber").E164PhoneNumber().WithMessage("InvalidPhoneNumber");
RuleFor(c => c.Password).MustHaveNoError(userManager.ValidatePassword);   // Milvasoft.Identity returns resource keys
```

## Behaviour

- Supported responses: `Response`, `Response<T>`, `ListResponse<T>`, `CursorListResponse<T>` and other non-abstract types that derive from `Response` and have a parameterless constructor. For any other response type a `MilvaUserFriendlyException` with the first error is thrown.
- `Key` is the property path (`Name`, `Items[0].Quantity`). The `.Value` of an `UpdateProperty<T>` is dropped. A rule without a property gets the key `Validation`.
- When `IMilvaLocalizer` is registered, each error message is looked up as a resource key. A message that is not a key is returned unchanged.
- Equal key and message pairs are returned once.
- Validators run one after another, because validators of the same scope may share a `DbContext`. The cancellation token is passed to them.

## Options

Set with `services.Configure<ValidationBehaviorOptions>(...)`. Without it nothing changes.

| `ValidationBehaviorOptions` | Default | Meaning |
|---|---|---|
| `LeaveMessageKeysEmpty` | `false` | `Key` stays empty; clients cannot tell which field a message belongs to, equal messages are returned once |
| `MetadataGenerator` | none | `Func<IServiceProvider, IHasMetadata, Task>`: generates the metadata of failed responses (`Response<T>`, `ListResponse<T>`) |

To get the behaviour of the project template (needs `Milvasoft.Interception`):

```csharp
using Milvasoft.Interception.Interceptors.Response;

services.AddMilvaValidation(assemblies);
services.Configure<ValidationBehaviorOptions>(options =>
{
    options.LeaveMessageKeysEmpty = true;
    options.MetadataGenerator = (provider, response) => new ResponseMetadataGenerator(provider).GenerateMetadataAsync(response);
});
```

## Pitfalls

- Pipeline behaviors run in registration order. Register the ones that must run before validation first.
- Internal validators are not found by the scan. Register them yourself as `IValidator<TRequest>`.
- A failed response is created by the behavior, not by the handler, so interceptors on the handler (`[Log]`, response metadata) do not run for it.
