using Amazon.S3;
using Amazon.S3.Model;
using SixteenScore.Api.DTOs;

namespace SixteenScore.Api.Services;

public interface IS3ImageArchivalService
{
    Task<bool> ArchiveArticleImagesAsync(int articleId, ArticleImageMetadataDto? imageMetadata);
    Task<List<string>> GetArchivedImageKeysAsync(int articleId);
}

public class S3ImageArchivalService : IS3ImageArchivalService
{
    private readonly IAmazonS3 _s3Client;
    private readonly ILogger<S3ImageArchivalService> _logger;
    private readonly string _bucketName;

    public S3ImageArchivalService(
        IAmazonS3 s3Client,
        ILogger<S3ImageArchivalService> logger,
        IConfiguration configuration)
    {
        _s3Client = s3Client;
        _logger = logger;
        _bucketName = configuration["AWS:S3:ImageBucket"] ?? throw new InvalidOperationException("S3 image bucket not configured");
    }

    /// <summary>
    /// Archive article images by adding '_deleted-content' suffix to S3 keys
    /// </summary>
    public async Task<bool> ArchiveArticleImagesAsync(int articleId, ArticleImageMetadataDto? imageMetadata)
    {
        if (imageMetadata?.Images == null || !imageMetadata.Images.Any())
        {
            _logger.LogInformation("No images to archive for article {ArticleId}", articleId);
            return true; // Success - nothing to archive
        }

        var archiveOperations = new List<Task<bool>>();

        foreach (var image in imageMetadata.Images)
        {
            if (string.IsNullOrWhiteSpace(image.S3Key))
            {
                _logger.LogWarning("Image {ImageId} has no S3Key, skipping archival", image.Id);
                continue;
            }

            archiveOperations.Add(ArchiveImageAsync(image.S3Key, articleId, image.Id));
        }

        var results = await Task.WhenAll(archiveOperations);
        var successCount = results.Count(r => r);

        _logger.LogInformation("Archived {SuccessCount}/{TotalCount} images for article {ArticleId}",
                              successCount, results.Length, articleId);

        return successCount == results.Length;
    }

    /// <summary>
    /// Archive a single image by renaming with '_deleted-content' suffix for manual cleanup
    /// </summary>
    private async Task<bool> ArchiveImageAsync(string originalS3Key, int articleId, string imageId)
    {
        try
        {
            // Generate archived key with timestamp for uniqueness
            var timestamp = DateTime.UtcNow.ToString("yyyyMMdd-HHmmss");
            var archivedKey = $"{originalS3Key}_deleted-content_{timestamp}";

            // Use CopyObject + DeleteObject to effectively rename the object
            // S3 doesn't have a direct rename operation
            var copyRequest = new CopyObjectRequest
            {
                SourceBucket = _bucketName,
                SourceKey = originalS3Key,
                DestinationBucket = _bucketName,
                DestinationKey = archivedKey,
                MetadataDirective = S3MetadataDirective.REPLACE,
                // Add deletion metadata for tracking
                Metadata =
                {
                    ["deleted-at"] = DateTime.UtcNow.ToString("O"),
                    ["deleted-article-id"] = articleId.ToString(),
                    ["deleted-image-id"] = imageId,
                    ["original-key"] = originalS3Key,
                    ["for-manual-cleanup"] = "true"
                }
            };

            await _s3Client.CopyObjectAsync(copyRequest);

            // Delete original object after successful copy (completing the rename)
            var deleteRequest = new DeleteObjectRequest
            {
                BucketName = _bucketName,
                Key = originalS3Key
            };

            await _s3Client.DeleteObjectAsync(deleteRequest);

            _logger.LogInformation("Image renamed for deletion tracking: {OriginalKey} -> {ArchivedKey}", originalS3Key, archivedKey);
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to rename image {S3Key} for article {ArticleId}", originalS3Key, articleId);
            return false;
        }
    }

    /// <summary>
    /// Get list of archived image keys for an article
    /// </summary>
    public async Task<List<string>> GetArchivedImageKeysAsync(int articleId)
    {
        try
        {
            var listRequest = new ListObjectsV2Request
            {
                BucketName = _bucketName,
                Prefix = $"images/article-{articleId}/",
                MaxKeys = 1000
            };

            var response = await _s3Client.ListObjectsV2Async(listRequest);

            return response.S3Objects
                .Where(obj => obj.Key.Contains("_deleted-content_"))
                .Select(obj => obj.Key)
                .ToList();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to list archived images for article {ArticleId}", articleId);
            return new List<string>();
        }
    }

}