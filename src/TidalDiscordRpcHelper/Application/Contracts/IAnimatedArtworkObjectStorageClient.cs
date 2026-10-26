public interface IAnimatedArtworkObjectStorageClient
{
    Task UploadAsync(
        string bucketName,
        string objectKey,
        string filePath,
        string contentType,
        CancellationToken cancellationToken);
}
