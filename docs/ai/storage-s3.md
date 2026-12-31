# Milvasoft.Storage.S3

`IStorageProvider` implementation for AWS S3.

**Use** to upload, download, delete and presign objects in one bucket of AWS S3 or of an S3 compatible service.

## Registration

```csharp
using Milvasoft.Storage.Builder;
using Milvasoft.Storage.S3;

services.AddMilvaStorageProvider(configuration).WithAwsS3Provider();
```

`Milvasoft:Storage` must exist:

```json
{
  "Milvasoft": {
    "Storage": {
      "AccessUrl": "https://files.example.com",
      "CdnAccessUrl": "https://cdn.example.com",
      "MaxFileSize": 10485760,
      "AllowedFileExtensions": [ ".png", ".jpg" ],
      "AwsS3": { "AccessKey": "", "SecretKey": "", "BucketName": "", "Region": "eu-central-1" }
    }
  }
}
```

For an S3 compatible service (a local one for development, for example) add `"ServiceUrl": "http://127.0.0.1:9000"` to `AwsS3`. The bucket is then addressed in the path, `Region` is only used for signing, and pre-signed URLs keep the scheme of the address. `AccessUrl` and `CdnAccessUrl` must include the bucket name: `http://127.0.0.1:9000/<bucket>`. Leave `ServiceUrl` out for AWS.

Supply keys from secrets, not from files in the repository. Registers `IStorageProvider` and `IS3Provider` as scoped.

## Members

- `Task<FileOperationResult> UploadAsync(IFormFile file, string filePath, CancellationToken cancellationToken = default)`
- `NoBufferUploadAsync(HttpContext context, string filePath, ...)`: streams a multipart body to S3.
- `Task<FileDownloadResult> DownloadAsync(string filePath, ...)`, `CopyAsync(string source, string destination, CancellationToken cancellationToken)`
- `DeleteAsync(string filePath)`, `DeleteAsync(List<string> filePaths)`, `DeleteFolderAsync(string prefix)`, `ClearBucketAsync()`
- `string GeneratePreSignedUrl(string filePath, int expiresIn = 2, string cacheControlHeader = "public, max-age=86400", string contentType = null, Dictionary<string, string> metadatas = null, long? contentLength = null)`
- `CreateAccessUrl(filePath)`, `CreateCdnAccessUrl(path)`, `GetClient()` (raw `IAmazonS3`)

`FileOperationResult`: `IsSuccess`, `Message`, `FullPath`, `FileName`, `FileExtension`.

## Example

```csharp
public static async Task<string> SaveAsync(IS3Provider storage, IFormFile file, string key, CancellationToken cancellationToken)
{
    var result = await storage.UploadAsync(file, key, cancellationToken);

    return result.IsSuccess ? storage.CreateAccessUrl(key) : null;
}
```

## Pitfalls

- `UploadAsync` applies `MaxFileSize` and `AllowedFileExtensions` (with the signatures registered through `StorageHelper.RegisterFileSignature`) only when they are set. Without them it accepts every file. Failures: `FileSizeTooBig`, `UnsupportedMediaType`.
- `NoBufferUploadAsync` rejects every file when neither `AllowedFileExtensions` nor a signature is configured.
- `NoBufferUploadAsync` stores the object at `filePath + extension`; `FullPath` in the result is that path, do not append `FileExtension` to it. Send one file per request.
- `GeneratePreSignedUrl` creates an **upload** (`PUT`) URL. `expiresIn` is in minutes (1 to 10080).
- Failures are mostly returned as `IsSuccess = false`, but S3 exceptions from upload and copy propagate.
- `ClearBucketAsync` deletes every object in the bucket.
