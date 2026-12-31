# Other packages

One short section per package without its own page. Package ids have the `Milvasoft.` prefix.

## Types

- `Milvasoft.Types.Structs.UpdateProperty<T>`: patch DTO field that knows whether it was sent (`IsUpdated`, `Value`). Assigning `Value` or converting from `T` marks it updated.
- `Milvasoft.Types.Classes.LocalizedValue`: localizer result (`Key`, `Value`, `ResourceFound`).

## Attributes and Attributes.Annotations

- `Milvasoft.Attributes.Validation.ValidateEnumAttribute(Type enumType)`: rejects undefined enum values.
- `Milvasoft.Attributes.Annotations`: metadata and model attributes: `Aggregatable`, `CascadeOnDelete`, `ClientDefaultValue`, `DecimalPrecision`, `DisplayFormat`, `DontIndexCreationDate`, `Encrypted`, `ExcludeFromMetadata`, `Filterable`, `HideByRole`, `Info`, `LinkedWith`, `Mask`, `MaskByRole`, `Options`, `Pinned`, `TooltipFormat`, `Translate`, `UpdatableIgnore`, `WithTenantIdIndex`. Formatter and option hooks: `ILinkedWithFormatter`, `IOptionsDataFetcher`.

## ExpressionBuilder

Builds predicates from property names at run time.

```csharp
using ExpressionBuilder.Generics;
using ExpressionBuilder.Operations;

var filter = new Filter<Product>().By("Name", new Contains(), "pen")
                                  .By("Price", new Between(), 10m, 20m);
Expression<Func<Product, bool>> predicate = filter.ToExpression();
```

Operations include `EqualTo`, `NotEqualTo`, `GreaterThan`, `LessThan`, `In`, `NotIn`, `IsNull`, `StartsWith`, `EndsWith`. For client driven lists use `ListRequest` instead ([components-rest.md](components-rest.md)).

## Cryptography

```csharp
using Milvasoft.Cryptography.Builder;

services.AddMilvaCryptography().WithOptions(o => o.Key = key);
```

`IMilvaCryptographyProvider`: `Encrypt`, `Decrypt`, `EncryptAsync`, `DecryptAsync`, byte and file variants. Create a key once with `MilvaCryptographyProvider.GenerateKey()` and keep it in secrets. Invalid keys fail at registration.
`WithOptions()` without a delegate reads `Milvasoft:Cryptography`; pass the configuration to `AddMilvaCryptography(configuration)`.

## FileOperations

- `services.AddFileOperations().WithJsonOperations(o => o.BasePath = path)` registers `IJsonOperations` for small JSON files. `.WithJsonOperations()` without an action binds `Milvasoft:FileOperations:Json` when a configuration manager is given; the section must then exist (`MilvaDeveloperException` otherwise).
- `FormFileOperations` extensions: `file.ValidateFile(maxFileSize, extensions, fileType)`, `SaveFileToPathAsync`, `RemoveFileByPath`.

## Storage (local disk) and Storage.Abs (Azure Blob)

Same `IStorageProvider` as [storage-s3.md](storage-s3.md). Settings are in `Milvasoft:Storage` (`LocalFile`: `BasePath`, `RoutePrefix`; `AzureBlob`: `ConnectionString`, `ContainerName`, `AccessUrl`).

```csharp
using Milvasoft.Storage.Abs;
using Milvasoft.Storage.Builder;

services.AddMilvaStorageProvider(configuration).WithLocalFileProvider();   // ILocalFileProvider
services.AddMilvaStorageProvider(configuration).WithAzureAbsProvider();    // IAbsProvider
```

`WithAzureAbsProvider` creates the container during registration if it does not exist. `UploadAsync` of both providers applies `MaxFileSize` and `AllowedFileExtensions` when they are set, as in S3. The extension that is checked is the one of the uploaded file name, not of the target path.

## DataAccess.MongoDB

```csharp
using Milvasoft.DataAccess.MongoDB.Utils;

services.AddMilvaMongoHelper(o =>
{
    o.ConnectionString = connectionString;
    o.DatabaseName = "app";
});
```

Registers `IMongoClient`, `IMongoDatabase` and settings, not repositories: register `BaseRepository<TEntity>` (`Milvasoft.DataAccess.MongoDB.Concrete`) yourself. Entities derive from `DocumentBase` (`Milvasoft.DataAccess.MongoDB.Entity.Concrete`, id stored as string) or `AuditableEntity<ObjectId>`, that is `IEntityBase<ObjectId>` and `IHasModificationDate`, and need `[BsonCollection("name")]`. The `NoSqlRelationHelper` mapping methods still need `IAuditable<ObjectId>`.

## Notification.Mail.Smtp

No DI helper. `new MilvaMailSender(from, new NetworkCredential(user, password), smtpPort, smtpHost, enableSsl)`, then `MilvaSendMailAsync(to, subject, body, isBodyHtml)`.

## Notification.Push.Expo

Static API: `ExpoClient.AddBearerAuthorizationHeader(token)`, `ExpoClient.PushSendAsync(PushTicketRequest)`, `ExpoClient.PushGetReceiptsAsync(PushReceiptRequest)`. A non success HTTP status returns `null`.

## Components.Swagger

Swashbuckle filters: `SwaggerFileOperationFilter`, `ReApplyOptionalRouteParameterOperationFilter`, `SwaggerEndpointExcludeFilter`, `ReplaceVersionWithExactValueInPathFilter`, `[SwaggerExclude]`. For built in OpenAPI use [components-openapi.md](components-openapi.md).

## Localization and Localization.Redis

`Milvasoft.Localization` holds `IMilvaLocalizer` and `services.AddMilvaLocalization(configuration)`. Pick one manager: `.WithResxManager<T>()` ([localization-resx.md](localization-resx.md)) or `.WithRedisManager(o => o.RedisOptions.ConnectionString = redis)`. `.WithRedisManager()` without an action binds `Milvasoft:Localization:Redis` when a configuration manager is given; the section must then exist (`MilvaDeveloperException` otherwise).

## MultiTenancy.Stores.Redis, BulkExtensions, Caching, Helpers

- `CachedTenantStore<TTenant, TKey>`: see [multitenancy.md](multitenancy.md).
- `BulkExtensions` and `BulkExtensions.PostgreSql`: see [src/BulkExtensions/README.md](../../src/BulkExtensions/README.md).
- `Caching`: shared abstractions behind `Caching.Redis` and `Caching.InMemory`.
- `Helpers`: meta package that references most of the packages above. Prefer referencing only what you use.
