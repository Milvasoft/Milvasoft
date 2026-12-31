using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Net.Http.Headers;
using Milvasoft.Core.Exceptions;
using Milvasoft.Core.Utils.Constants;
using Milvasoft.Storage.Models;
using System.Net;
using System.Text;

namespace Milvasoft.Storage.Providers;

/// <summary>
/// Provides a base class for storage providers, offering common functionality such as URL combination and file path obscuration.
/// </summary>
/// <param name="storageProviderOptions"></param>
public abstract class StorageProviderBase(StorageProviderOptions storageProviderOptions)
{
    private readonly StorageProviderOptions _storageProviderOptions = storageProviderOptions;

    /// <summary>
    /// Shows how to upload a file from the local computer to an provider.
    /// </summary>
    /// <param name="filePath">The object to upload.</param>
    /// <param name="cancellationToken"></param>
    /// <param name="file">The file to upload.</param>
    /// <returns>A boolean value indicating the success or failure of the upload procedure.</returns>
    public abstract Task<FileOperationResult> UploadAsync(IFormFile file, string filePath, CancellationToken cancellationToken = default);

    /// <summary>
    /// Uploads file to provider.
    /// </summary>
    /// <param name="context"></param>
    /// <param name="filePath"></param>
    /// <param name="cancellationToken"></param>
    /// <returns>A boolean value indicating the success or failure of the upload procedure.</returns>
    public abstract Task<FileOperationResult> NoBufferUploadAsync(HttpContext context, string filePath, CancellationToken cancellationToken = default);

    /// <summary>
    /// Downloads file from provider.
    /// </summary>
    /// <param name="filePath">The name of the object to download.</param>
    /// <param name="cancellationToken"></param>
    /// <returns>A boolean value indicating the success or failure of the download process.</returns>
    public abstract Task<FileDownloadResult> DownloadAsync(string filePath, CancellationToken cancellationToken = default);

    /// <summary>
    /// Copies provider file from <paramref name="sourceFilePath"/> to <paramref name="destinationFilePath"/>.
    /// </summary>
    /// <param name="sourceFilePath"></param>
    /// <param name="destinationFilePath"></param>
    /// <param name="cancellationToken"></param>
    /// <returns></returns>
    public abstract Task<FileOperationResult> CopyAsync(string sourceFilePath, string destinationFilePath, CancellationToken cancellationToken);

    /// <summary>
    /// Deletes file from provider.
    /// </summary>
    /// <param name="filePath">The name of the object to delete.</param>
    /// <param name="cancellationToken"></param>
    public abstract Task<FileOperationResult> DeleteAsync(string filePath, CancellationToken cancellationToken = default);

    /// <summary>
    /// Deletes files from provider.
    /// </summary>
    /// <param name="filePaths">The names of the objects to delete.</param>
    /// <param name="cancellationToken"></param>
    public abstract Task<FileOperationResult> DeleteAsync(List<string> filePaths, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets file url for <paramref name="filePath"/> according to the provider.
    /// </summary>
    /// <param name="filePath"></param>
    /// <returns></returns>
    public virtual string CreateAccessUrl(string filePath) => UrlCombine(_storageProviderOptions.AccessUrl?.TrimEnd('/'), filePath?.TrimStart('/'));

    /// <summary>
    /// Reads the multipart/form-data request body of <paramref name="context"/> section by section without buffering it and passes
    /// every file section to <paramref name="uploadFileAsync"/>. The file extension is checked against the configured allowlist
    /// (<see cref="StorageProviderOptions.AllowedFileExtensions"/>, or the registered <see cref="StorageHelper.FileSignatures"/>),
    /// and <paramref name="uploadFileAsync"/> receives a validation stream that enforces <see cref="StorageProviderOptions.MaxFileSize"/>
    /// and the registered file signature of the extension.
    /// </summary>
    /// <param name="context">Http context of the upload request.</param>
    /// <param name="filePath">Target path without extension. The extension of the uploaded file name is appended.</param>
    /// <param name="uploadFileAsync">
    /// Uploads one file. Arguments: target path with extension, server-side content type, and a callback that copies the validated
    /// content to the given destination stream. The upload must be committed only after the callback completed.
    /// </param>
    /// <param name="cancellationToken"></param>
    /// <returns>The result of the upload. <see cref="FileOperationResult.FullPath"/> is the path the file is stored at, including the extension.</returns>
    protected async Task<FileOperationResult> ReadMultipartFilesAsync(HttpContext context,
                                                                      string filePath,
                                                                      Func<string, string, Func<Stream, Task>, Task> uploadFileAsync,
                                                                      CancellationToken cancellationToken)
    {
        if (!MediaTypeHeaderValue.TryParse(context.Request.ContentType, out var mediaTypeHeader)
            || string.IsNullOrWhiteSpace(HeaderUtilities.RemoveQuotes(mediaTypeHeader.Boundary).Value))
            return FileOperationResult.Failure(LocalizerKeys.UnsupportedMediaType);

        var boundary = HeaderUtilities.RemoveQuotes(mediaTypeHeader.Boundary).Value;

        var reader = new MultipartReader(boundary, context.Request.Body);

        var section = await reader.ReadNextSectionAsync(cancellationToken) ?? throw new MilvaUserFriendlyException(LocalizerKeys.FileShouldBeUploaded);

        var extension = string.Empty;
        var fileName = string.Empty;

        for (; section != null; section = await reader.ReadNextSectionAsync(cancellationToken))
        {
            if (!ContentDispositionHeaderValue.TryParse(section.ContentDisposition, out var contentDisposition))
                continue;

            if (contentDisposition.HasFormDataContentDisposition())
                return FileOperationResult.Failure(LocalizerKeys.FileShouldBeUploaded);

            if (!contentDisposition.HasFileContentDisposition())
                continue;

            var rawFileName = HeaderUtilities.RemoveQuotes(contentDisposition.FileName).Value;

            if (string.IsNullOrEmpty(rawFileName))
                rawFileName = HeaderUtilities.RemoveQuotes(contentDisposition.FileNameStar).Value;

            fileName = WebUtility.HtmlEncode(Path.GetFileName(rawFileName));
            extension = Path.GetExtension(fileName).ToLowerInvariant();

            if (!StorageHelper.IsExtensionAllowed(extension, _storageProviderOptions.AllowedFileExtensions))
                return FileOperationResult.Failure(LocalizerKeys.UnsupportedMediaType);

            StorageHelper.FileSignatures.TryGetValue(extension, out var signatures);

            var body = section.Body;

            try
            {
                await uploadFileAsync(filePath + extension, StorageHelper.GetSafeContentType(fileName), async destination =>
                {
                    var validation = new UploadValidationStream(destination, _storageProviderOptions.MaxFileSize, signatures);

                    await body.CopyToAsync(validation, cancellationToken);
                    await validation.CompleteAsync(cancellationToken);
                });
            }
            catch (InvalidDataException ex)
            {
                return FileOperationResult.Failure(ex.Message);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                return FileOperationResult.Failure(LocalizerKeys.UploadFailed);
            }
        }

        return FileOperationResult.Success(fullPath: filePath + extension, fileName: fileName, fileExtension: extension);
    }

    /// <summary>
    /// Validates <paramref name="file"/> with the rules of <see cref="ReadMultipartFilesAsync"/>, but only for the configured settings:
    /// the size when <see cref="StorageProviderOptions.MaxFileSize"/> is set, and the extension with its registered file signature
    /// when <see cref="StorageProviderOptions.AllowedFileExtensions"/> is not empty. Without these settings every file is valid.
    /// </summary>
    /// <param name="file">The file to validate.</param>
    /// <param name="filePath">Target path. Its extension is used when <paramref name="file"/> has no file name.</param>
    /// <param name="errorMessage">
    /// <see cref="UploadValidationStream.FileSizeTooBig"/> or <see cref="LocalizerKeys.UnsupportedMediaType"/> when the file is not valid, otherwise null.
    /// </param>
    /// <returns>True when the file may be uploaded.</returns>
    protected bool TryValidateFile(IFormFile file, string filePath, out string errorMessage)
    {
        errorMessage = null;

        if (_storageProviderOptions.AllowedFileExtensions?.Exists(e => !string.IsNullOrWhiteSpace(e)) == true)
        {
            var extension = Path.GetExtension(string.IsNullOrEmpty(file.FileName) ? filePath : file.FileName)?.ToLowerInvariant();

            if (!StorageHelper.IsExtensionAllowed(extension, _storageProviderOptions.AllowedFileExtensions))
            {
                errorMessage = LocalizerKeys.UnsupportedMediaType;
                return false;
            }

            // As in UploadValidationStream, an extension registered only with empty signatures has no content check.
            var hasSignature = StorageHelper.FileSignatures.TryGetValue(extension, out var signatures) && signatures.Exists(s => s?.Length > 0);

            if (hasSignature && !StorageHelper.ValidateFileSignature(file, extension))
            {
                errorMessage = LocalizerKeys.UnsupportedMediaType;
                return false;
            }
        }

        if (file.Length > _storageProviderOptions.MaxFileSize)
        {
            errorMessage = UploadValidationStream.FileSizeTooBig;
            return false;
        }

        return true;
    }

    /// <summary>
    /// Creates access path to file.
    /// </summary>
    /// <param name="filePath"></param>
    /// <returns></returns>
    public virtual string CreateCdnAccessUrl(string filePath) => UrlCombine(_storageProviderOptions.CdnAccessUrl, filePath);

    /// <summary>
    /// Combines <paramref name="filePaths"/> with '/' seperator.
    /// </summary>
    /// <param name="filePaths"></param>
    /// <returns></returns>
    public virtual string UrlCombine(params string[] filePaths) => string.Join('/', filePaths);

    /// <summary>
    /// Creates obscured path.
    /// </summary>
    /// <param name="filePath"></param>
    /// <returns></returns>
    public virtual string Obscure(string filePath)
    {
        using var hmac = new System.Security.Cryptography.HMACSHA256(_storageProviderOptions.EncryptionKey);

        var hashBytes = hmac.ComputeHash(Encoding.UTF8.GetBytes(filePath));

        // URL-safe base64, first 16 char
        return Convert.ToBase64String(hashBytes).Replace("+", "-").Replace("/", "_").Replace("=", "")[..16];
    }
}
