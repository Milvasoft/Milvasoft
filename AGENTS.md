# AGENTS.md

Source of the `Milvasoft.*` NuGet packages (.NET 11, `net11.0`). One version for all packages: `PackageVersion` in `Directory.Build.props`.
Read the page in `docs/ai/` before using a package; it saves reading the source. Index: `llms.txt`.

## Package map

| You need | Package (`Milvasoft.` prefix) | Main types | Page |
|---|---|---|---|
| Response envelope, list/filter/sort/paging requests | `Components.Rest` | `Response<T>`, `ListResponse<T>`, `ListRequest` | [rest](docs/ai/components-rest.md) |
| MediatR command and query contracts | `Components.CQRS` | `ICommand<T>`, `IQueryHandler<TQuery,T>` | [cqrs](docs/ai/components-cqrs.md) |
| FluentValidation errors in the response envelope | `Components.CQRS.Validation` | `AddMilvaValidation()`, `ValidationBehaviorForResponse<TRequest,TResponse>` | [cqrs-validation](docs/ai/components-cqrs-validation.md) |
| Exceptions, entity bases, helpers, lazy DI | `Core` | `MilvaUserFriendlyException`, `FullAuditableEntity<TKey>` | [core](docs/ai/core.md) |
| Translated entities | `Core.MultiLanguage` | `HasTranslationEntity<T>`, `IMultiLanguageManager` | [multilanguage](docs/ai/core-multilanguage.md) |
| EF Core repositories, auditing, soft delete | `DataAccess.EfCore` | `MilvaDbContext`, `BaseRepository<TEntity,TContext>` | [efcore](docs/ai/dataaccess-efcore.md) |
| PostgreSQL bulk insert/update/delete | `DataAccess.EfCore.Bulk` | `MilvaBulkDbContext`, `BulkBaseRepository<TEntity,TContext>` | [bulk](docs/ai/dataaccess-efcore-bulk.md) |
| Logging, caching, response metadata as attributes | `Interception` | `[Log]`, `[Cache]`, `IInterceptable` | [interception](docs/ai/interception.md) |
| Transactions and no-lock as attributes | `Interception.Ef` | `[Transaction]`, `[WithNoLock]` | [interception-ef](docs/ai/interception-ef.md) |
| Users, password hashing, JWT, user tokens, current user | `Identity` | `IMilvaUserManager<TUser,TKey>`, `IMilvaTokenManager`, `ICurrentUser` | [identity](docs/ai/identity.md) |
| Redis cache | `Caching.Redis` | `IRedisAccessor` | [redis](docs/ai/caching-redis.md) |
| In-process cache | `Caching.InMemory` | `IMemoryCacheAccessor` | [inmemory](docs/ai/caching-inmemory.md) |
| Localized strings from `.resx` | `Localization.Resx` | `IMilvaLocalizer` | [resx](docs/ai/localization-resx.md) |
| Cron jobs inside the app | `JobScheduling` | `MilvaCronJobService` | [jobs](docs/ai/jobscheduling.md) |
| OpenAPI document transformers | `Components.OpenApi` | `AddMilvaTransformers()` | [openapi](docs/ai/components-openapi.md) |
| Files in AWS S3 | `Storage.S3` | `IS3Provider` | [s3](docs/ai/storage-s3.md) |
| Multi tenancy | `MultiTenancy`, `MultiTenancy.EfCore` | `ITenantContext`, `MilvaMultiTenancyDbContext` | [multitenancy](docs/ai/multitenancy.md) |
| Exception handling, health endpoints, response time header | `Middlewares` | `UseMilvaExceptionHandling()`, `MapMilvaHealthChecks()` | [middlewares](docs/ai/middlewares.md) |
| Safely repeatable actions | `Middlewares`, `Middlewares.Redis` | `[MilvaIdempotent]`, `AddMilvaRedisIdempotencyStore()` | [middlewares](docs/ai/middlewares.md), [middlewares-redis](docs/ai/middlewares-redis.md) |
| Revoking tokens before they expire | `Middlewares`, `Middlewares.Redis` | `ISecurityStampSource`, `UseMilvaSecurityStampValidation()` | [middlewares](docs/ai/middlewares.md), [middlewares-redis](docs/ai/middlewares-redis.md) |
| Rate limits shared by all servers | `Middlewares.Redis` | `AddMilvaRedisRateLimiter()`, `RedisFixedWindowRateLimiter` | [middlewares-redis](docs/ai/middlewares-redis.md) |
| Lists to xlsx | `Components.Excel` | `IExcelExporter`, `AddMilvaExcelExporter()` | [excel](docs/ai/components-excel.md) |
| Anything else (crypto, local/Azure storage, mail, push, MongoDB, expression builder, attributes) | see page | | [other](docs/ai/other-packages.md) |

Before writing a helper in an application, check this table and the matching page.

## Layout

- `src/<Area>/Milvasoft.<Name>/` one project per package.
- `test/Milvasoft.UnitTests`, `test/Milvasoft.IntegrationTests`, `test/Milvasoft.BulkExtensions.Tests`.
- `Milvasoft.sln` contains everything.

## Build and test

```bash
dotnet restore Milvasoft.sln
dotnet build Milvasoft.sln
dotnet test --project test/Milvasoft.UnitTests/Milvasoft.UnitTests/Milvasoft.UnitTests.csproj
# The next two need Docker (PostgreSQL and Redis containers).
dotnet test --project test/Milvasoft.IntegrationTests/Milvasoft.IntegrationTests/Milvasoft.IntegrationTests.csproj
dotnet test --project test/Milvasoft.BulkExtensions.Tests/Milvasoft.BulkExtensions.Tests/Milvasoft.BulkExtensions.Tests.csproj
```

The test runner is Microsoft.Testing.Platform (`global.json`).

## Contribution rules

- Do not break the public API: no removed or renamed public members, no changed signatures or defaults without a major version and an explicit request.
- XML documentation and tests go in the same change as the code.
- Update the matching `docs/ai/` page when public behaviour changes.
- The version lives only in `Directory.Build.props`.
- **A push to `master` publishes to NuGet** (`.github/workflows/*.yml`, triggered by the package path or `Directory.Build.props`). Work on a branch.
- Follow `.editorconfig`. Keep the style of the surrounding code.
- `Components.CQRS` pins MediatR to `[12.5.0]`. Do not upgrade it.
