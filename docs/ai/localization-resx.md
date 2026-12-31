# Milvasoft.Localization.Resx

`IMilvaLocalizer` backed by `.resx` files, with an in-memory cache.

**Use** for user facing texts and message keys. Response messages are translated through it.
**Do not use** it for database content ([core-multilanguage.md](core-multilanguage.md)).

## Registration

```csharp
using Milvasoft.Localization.Builder;
using Milvasoft.Localization.Resx;
using Milvasoft.Core.Abstractions.Localization;

services.AddMilvaLocalization()
        .WithResxManager<SharedResource>(options => options.ResourcesPath = "Resources");

app.UseRequestLocalization(o => o.SetDefaultCulture("en-US").AddSupportedCultures("en-US", "tr-TR")
                                                           .AddSupportedUICultures("en-US", "tr-TR"));
```

`SharedResource` is an empty class; `ResourcesPath` is relative to its assembly, as in `Microsoft.Extensions.Localization`.

To bind `Milvasoft:Localization:Resx` pass the configuration and set paths afterwards:

```csharp
services.AddMilvaLocalization(configuration)
        .WithResxManager<SharedResource>()
        .PostConfigureResxLocalizationOptions(o => o.ResourcesPath = "Resources");
```

Only one `ILocalizationManager` can be registered.

## Types

- `IMilvaLocalizer` (`Milvasoft.Core.Abstractions.Localization`): `this[string key]`, `this[string key, params object[] arguments]`, `GetWithCulture(key, culture)`, `GetAllStrings(includeParentCultures)`.
  Returns `LocalizedValue` (`Milvasoft.Types.Classes`), which converts to `string` and has `ResourceFound`.
- `ResxLocalizationOptions`: `KeyFormat` (default `{0}`), `ResourcesPath`, `ResourcesFolderPath`, `UseInMemoryCache` (true), `ManagerLifetime` (transient).
- `CultureSwitcher(string culture)`: disposable, sets the culture for a block.

## Example

```csharp
public static string Greeting(IMilvaLocalizer localizer, string name)
{
    var value = localizer["Greeting", name];

    return value.ResourceFound ? value : $"Hello {name}";
}
```

## Pitfalls

- `IStringLocalizer` is only registered when `ResourcesPath` is set. Otherwise call `services.AddLocalization()` yourself.
- A missing key returns the key itself with `ResourceFound = false`; nothing throws.
- The language is `CultureInfo.CurrentUICulture`; set up request localization.
- Values are cached in memory for 10 minutes.
- When binding configuration, the `Milvasoft:Localization:Resx` section must exist (`MilvaDeveloperException` otherwise), and `ResourcesPath` is not read from it.
- `Set` and `Remove` edit the `.resx` files on disk under `ResourcesFolderPath`; they are not for production data. The overloads with a culture switch the current culture only for the call, also when it throws.
