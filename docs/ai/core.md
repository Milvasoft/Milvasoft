# Milvasoft.Core

Base types shared by the other packages: exceptions, entity and DTO bases, helpers, abstractions, lazy resolution.

**Use** for domain entities, business errors and small utilities before writing your own.
**Do not use** it expecting an implementation of `IMilvaLogger`: none is shipped. The exception middleware is in [middlewares.md](middlewares.md).

## Registration

```csharp
using Milvasoft.Core;                  // AddMilvaLazy
using Milvasoft.Core.Utils.Converters; // ConfigureCurrentMilvaJsonSerializerOptions
using Milvasoft.Core.Abstractions;
using Milvasoft.Core.Exceptions;
using Milvasoft.Core.EntityBases.Concrete.Auditing;

services.AddMilvaLazy();                                  // makes Lazy<TService> injectable
services.ConfigureCurrentMilvaJsonSerializerOptions();    // serializer options used by ToJson/ToObject
services.AddSingleton<IMilvaLogger, MyMilvaLogger>();     // your implementation
```

## Types

Exceptions (`Milvasoft.Core.Exceptions`):

- `MilvaUserFriendlyException(string messageOrLocalizerKey)`: a message meant for the end user.
  Also `(string messageOrLocalizerKey, params object[] exceptionObjects)` and `(MilvaException exceptionCode)`.
- `MilvaDeveloperException(string)`: a programming or configuration error.

Entity bases:

| Namespace | Types |
|---|---|
| `Milvasoft.Core.EntityBases.Concrete` | `EntityBase<TKey>`, `BaseEntity<TKey>`, `LogEntityBase<TKey>`, `BaseDto<TKey>` |
| `Milvasoft.Core.EntityBases.Concrete.Auditing` | `CreationAuditableEntity<TKey>` (`CreationDate`, `CreatorUserName`), `AuditableEntity<TKey>` (+ modification), `FullAuditableEntity<TKey>` (+ `IsDeleted`, `DeletionDate`, `DeleterUserName`) |
| `...Concrete.Auditing.Dto` | `CreationAuditableDto<TKey>`, `AuditableDto<TKey>`, `FullAuditableDto<TKey>` |

The auditable entities also have `WithoutUser` and `WithTenantId` variants. `TKey` must be a struct.

Other:

- `Milvasoft.Core.EntityBases.MultiTenancy.TenantId`: `TenantId(string tenancyName, int branchNo)`, `Parse`, `NewTenantId`, `Empty`.
- `Milvasoft.Core.Abstractions`: `IMilvaLogger`, `IInterceptable`.
- `Milvasoft.Core.Abstractions.Localization.IMilvaLocalizer`: `localizer["Key"]`, `localizer["Key", arg]`, `GetWithCulture`.
- `Milvasoft.Core.Abstractions.Cache.ICacheAccessor`: common cache interface.
- `Milvasoft.Core.Helpers.CommonHelper` extensions: `IsNullOrEmpty`, `ToJson`, `ToObject<T>`, `ToGuid`, `IsBetween`, `AndAlso`, `OrElse`, `ToUpperFirst`, `ToLowerFirst`, `Hash`, `MilvaNormalize`, `Mask`, `ToBatches`.
- `Milvasoft.Core.Helpers.RegexHelper.MatchRegex`, `HttpRequestHelper.BuildRequestMessage`, `GeoLocationExtensions.CalculateDistance`.

## Example

```csharp
public class Product : FullAuditableEntity<int>
{
    public string Name { get; set; }
}

public static void EnsureInStock(int stock)
{
    if (stock <= 0)
        throw new MilvaUserFriendlyException("OutOfStock");
}
```

## Pitfalls

- Overload trap: `new MilvaUserFriendlyException("Key", 5)` treats `5` as an exception code, not a format argument. A `bool` second argument means `useLocalizerKey`. Pass format arguments as `new object[] { 5 }`.
- `MilvaUserFriendlyException` carries a key, not a translated text. Translate it where you catch it.
- `IMilvaLogger` has no default implementation. Log interception silently does nothing without one, and `MilvaTokenManager` cannot be created without one.
- Configuration binding in Milvasoft packages reads sections under `Milvasoft:`.
