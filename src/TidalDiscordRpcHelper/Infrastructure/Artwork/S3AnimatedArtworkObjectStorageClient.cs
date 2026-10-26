using Amazon.Runtime;
using Amazon.S3;
using Amazon.S3.Model;

public sealed class S3AnimatedArtworkObjectStorageClient : IAnimatedArtworkObjectStorageClient, IDisposable
{
    private readonly IAmazonS3 _s3Client;

    public S3AnimatedArtworkObjectStorageClient(AppOptions options)
    {
        var credentials = new BasicAWSCredentials(options.ObjectStorageAccessKeyId, options.ObjectStorageSecretAccessKey);
        var config = new AmazonS3Config
        {
            ServiceURL = options.ObjectStorageEndpoint,
            AuthenticationRegion = options.ObjectStorageRegion,
            ForcePathStyle = options.ObjectStorageForcePathStyle
        };

        _s3Client = new AmazonS3Client(credentials, config);
    }

    public Task UploadAsync(
        string bucketName,
        string objectKey,
        string filePath,
        string contentType,
        CancellationToken cancellationToken)
    {
        var request = new PutObjectRequest
        {
            BucketName = bucketName,
            Key = objectKey,
            FilePath = filePath,
            ContentType = contentType
        };

        return _s3Client.PutObjectAsync(request, cancellationToken);
    }

    public void Dispose()
    {
        _s3Client.Dispose();
    }
}
