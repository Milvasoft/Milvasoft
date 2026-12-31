namespace Milvasoft.Storage.Models;

/// <summary>
/// Aws S3 configuration.
/// </summary>
public class AwsS3Configuration
{
    /// <summary>
    /// Access key of the user who has access to the bucket.
    /// </summary>
    public string AccessKey { get; set; }

    /// <summary>
    /// Secret key of the user who has access to the bucket.
    /// </summary>
    public string SecretKey { get; set; }

    /// <summary>
    /// The name of the bucket from which the object will be deleted.
    /// </summary>
    public string BucketName { get; set; }

    /// <summary>
    /// Bucket region. 
    /// </summary>
    public string Region { get; set; }

    /// <summary>
    /// Address of an S3 compatible service, for example <c>http://127.0.0.1:9000</c>. Leave it empty for AWS.
    /// When set, the bucket is addressed in the path (<c>{ServiceUrl}/{BucketName}/{key}</c>), <see cref="Region"/> is only used
    /// to sign the requests, and pre-signed URLs keep the scheme of this address.
    /// </summary>
    public string ServiceUrl { get; set; }
}