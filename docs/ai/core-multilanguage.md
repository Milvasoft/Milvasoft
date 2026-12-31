# Milvasoft.Core.MultiLanguage

Translation entities and the current-language lookup.

**Use** when entity fields (names, descriptions) are stored per language in a child table.
**Do not use** it for UI texts or error messages; use [localization-resx.md](localization-resx.md).

## Registration

```csharp
using Milvasoft.Core.MultiLanguage.Builder;
using Milvasoft.Core.MultiLanguage.Manager;
using Milvasoft.Core.MultiLanguage.EntityBases.Concrete;

services.AddMilvaMultiLanguage().WithDefaultMultiLanguageManager();
// or: services.AddMilvaMultiLanguage().WithMultiLanguageManager<MyLanguageManager>();
```

Only one manager can be registered. A custom one usually derives from `MultiLanguageManager`.

## Types

- `HasTranslationEntity<TTranslationEntity>` (int key) or `HasTranslationEntity<TKey, TTranslationEntity>`: base for the translated entity; has `List<TTranslationEntity> Translations`.
- `TranslationEntity<TEntity>` or `TranslationEntity<TKey, TEntity, TEntityKey>`: base for the translation row; has `EntityId`, `LanguageId`, `Entity`.
- `LanguageEntity`: `Id`, `Name`, `Code`, `Supported`, `IsDefault`.
  (all three in `Milvasoft.Core.MultiLanguage.EntityBases.Concrete`)
- `IMultiLanguageManager` (`...MultiLanguage.Manager`):
  - `List<ILanguage> GetLanguages()`, `int GetDefaultLanguageId()`, `int GetCurrentLanguageId()`
  - `string GetTranslation<TEntity>(IEnumerable<TEntity> translations, Expression<Func<TEntity, string>> propertyName)`
  - `CreateTranslationMapExpression<TEntity, TDto, TTranslationEntity>(Expression<Func<TDto, string>> propertyExpression)`: projection usable in an EF query.
- `MultiLanguageManager.UpdateLanguagesList(List<ILanguage> languages)`: static, replaces the known languages.

With EF Core ([dataaccess-efcore.md](dataaccess-efcore.md)): `modelBuilder.UseTranslationEntityRelations()` and `query.IncludeTranslations(dbContext)`.

## Example

```csharp
public class Category : HasTranslationEntity<CategoryTranslation>
{
}

public class CategoryTranslation : TranslationEntity<Category>
{
    public string Name { get; set; }
}

public static string NameOf(IMultiLanguageManager languages, Category category)
    => languages.GetTranslation(category.Translations, t => t.Name);
```

## Pitfalls

- `WithDefaultMultiLanguageManager()` loads the built-in `LanguagesSeed.Seed`: 15 languages, `tr-TR` (Id 1) is the default, `en-US` is Id 2.
  If your language table differs, call `MultiLanguageManager.UpdateLanguagesList` with your rows at startup and after changes.
- The current language is `CultureInfo.CurrentCulture.Name` matched exactly against `Code`. `en` does not match `en-US` and falls back to the default.
- The language list is static, shared by the whole process.
- `Translations` is `[NotMapped]` on the base: configure the relation with `UseTranslationEntityRelations()`.
- Translations are only there if you include them in the query.
