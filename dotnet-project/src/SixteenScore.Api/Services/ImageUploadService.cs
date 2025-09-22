using Amazon.S3;
using Amazon.S3.Model;
using Microsoft.Extensions.Options;
using SixteenScore.Api.Configuration;
using SixteenScore.Api.DTOs;
using SixLabors.ImageSharp;

namespace SixteenScore.Api.Services;

public class ImageUploadService : IImageUploadService
{
    private readonly IAmazonS3 _s3Client;
    private readonly S3Config _s3Config;
    private readonly CdnConfig _cdnConfig;
    private readonly ILogger<ImageUploadService> _logger;

    private readonly HashSet<string> _allowedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".jpg", ".jpeg", ".png", ".webp", ".gif"
    };

    private readonly HashSet<string> _allowedMimeTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "image/jpeg", "image/png", "image/webp", "image/gif"
    };

    public ImageUploadService(
        IAmazonS3 s3Client,
        IOptions<S3Config> s3Config,
        IOptions<CdnConfig> cdnConfig,
        ILogger<ImageUploadService> logger)
    {
        _s3Client = s3Client;
        _s3Config = s3Config.Value;
        _cdnConfig = cdnConfig.Value;
        _logger = logger;
    }

    public async Task<ArticleImageDto> UploadImageAsync(int articleId, IFormFile file, string userId)
    {
        // Validate the image file
        if (!await ValidateImageAsync(file))
        {
            throw new ArgumentException("Invalid image file format or size");
        }

        // Generate unique filename with article ID prefix
        var fileExtension = Path.GetExtension(file.FileName).ToLowerInvariant();
        var imageId = Guid.NewGuid().ToString("N")[..8]; // 8-character GUID
        var fileName = $"{articleId}-{imageId}{fileExtension}";

        // S3 key at root level (no folder structure)
        var s3Key = fileName;

        try
        {
            // Get image dimensions
            var (width, height) = await GetImageDimensionsAsync(file);

            // Upload to S3
            using var stream = file.OpenReadStream();
            var uploadRequest = new PutObjectRequest
            {
                BucketName = _s3Config.ImageBucket,
                Key = s3Key,
                InputStream = stream,
                ContentType = file.ContentType,
                Metadata =
                {
                    ["uploaded-by"] = userId,
                    ["uploaded-at"] = DateTime.UtcNow.ToString("O"),
                    ["article-id"] = articleId.ToString(),
                    ["original-filename"] = file.FileName,
                    ["width"] = width.ToString(),
                    ["height"] = height.ToString()
                }
            };

            await _s3Client.PutObjectAsync(uploadRequest);

            // Generate CDN URL
            var cdnUrl = await GenerateCdnUrlAsync(s3Key);

            _logger.LogInformation("Image uploaded successfully: {S3Key} for article {ArticleId} by user {UserId}",
                s3Key, articleId, userId);

            // Return image metadata
            return new ArticleImageDto
            {
                Id = $"{articleId}-{imageId}", // Full image ID with article prefix
                CdnUrl = cdnUrl,
                Alt = Path.GetFileNameWithoutExtension(file.FileName), // Default alt text
                Caption = null,
                Width = width,
                Height = height,
                S3Key = s3Key,
                UploadedAt = DateTime.UtcNow,
                UploadedBy = userId
            };
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to upload image {FileName} for article {ArticleId}", file.FileName, articleId);
            throw new InvalidOperationException($"Failed to upload image: {ex.Message}", ex);
        }
    }

    public async Task<ArticleImageDto> UploadImageFromUrlAsync(int articleId, string imageUrl, string alt, string userId)
    {
        try
        {
            using var httpClient = new HttpClient();
            httpClient.Timeout = TimeSpan.FromSeconds(30);

            var response = await httpClient.GetAsync(imageUrl);
            response.EnsureSuccessStatusCode();

            var contentType = response.Content.Headers.ContentType?.MediaType ?? "image/jpeg";
            if (!_allowedMimeTypes.Contains(contentType))
            {
                throw new ArgumentException($"Unsupported image type: {contentType}");
            }

            // Generate unique filename with article ID prefix
            var imageId = Guid.NewGuid().ToString("N")[..8];
            var extension = GetExtensionFromMimeType(contentType);
            var fileName = $"{articleId}-{imageId}{extension}";
            var s3Key = fileName;

            // Download and upload to S3
            using var imageStream = await response.Content.ReadAsStreamAsync();

            // Get image dimensions
            var (width, height) = await GetImageDimensionsFromStreamAsync(imageStream);

            // Reset stream position
            imageStream.Position = 0;

            var uploadRequest = new PutObjectRequest
            {
                BucketName = _s3Config.ImageBucket,
                Key = s3Key,
                InputStream = imageStream,
                ContentType = contentType,
                Metadata =
                {
                    ["uploaded-by"] = userId,
                    ["uploaded-at"] = DateTime.UtcNow.ToString("O"),
                    ["article-id"] = articleId.ToString(),
                    ["source-url"] = imageUrl,
                    ["width"] = width.ToString(),
                    ["height"] = height.ToString()
                }
            };

            await _s3Client.PutObjectAsync(uploadRequest);

            var cdnUrl = await GenerateCdnUrlAsync(s3Key);

            _logger.LogInformation("Image uploaded from URL: {ImageUrl} -> {S3Key} for article {ArticleId}",
                imageUrl, s3Key, articleId);

            return new ArticleImageDto
            {
                Id = $"{articleId}-{imageId}", // Full image ID with article prefix
                CdnUrl = cdnUrl,
                Alt = alt,
                Caption = null,
                Width = width,
                Height = height,
                S3Key = s3Key,
                UploadedAt = DateTime.UtcNow,
                UploadedBy = userId
            };
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to upload image from URL {ImageUrl} for article {ArticleId}", imageUrl, articleId);
            throw new InvalidOperationException($"Failed to upload image from URL: {ex.Message}", ex);
        }
    }

    public async Task<bool> DeleteImageAsync(int articleId, string imageId, string userId)
    {
        try
        {
            // Find the image by exact S3 key (imageId should be full: "articleId-guid")
            var s3Key = imageId.Contains('-') ? $"{imageId}" : $"{articleId}-{imageId}";

            // Try to get object metadata to check if it exists
            try
            {
                await _s3Client.GetObjectMetadataAsync(_s3Config.ImageBucket, s3Key);
            }
            catch (AmazonS3Exception ex) when (ex.StatusCode == System.Net.HttpStatusCode.NotFound)
            {
                _logger.LogWarning("Image {ImageId} not found for article {ArticleId}", imageId, articleId);
                return false;
            }

            // Rename the object with deleted suffix instead of actual deletion
            var timestamp = DateTime.UtcNow.ToString("yyyyMMddHHmmss");
            var deletedKey = $"{s3Key}_deleted-{timestamp}";

            // Copy to new key with deleted suffix
            var copyRequest = new CopyObjectRequest
            {
                SourceBucket = _s3Config.ImageBucket,
                SourceKey = s3Key,
                DestinationBucket = _s3Config.ImageBucket,
                DestinationKey = deletedKey
            };

            await _s3Client.CopyObjectAsync(copyRequest);

            // Delete original object
            var deleteRequest = new DeleteObjectRequest
            {
                BucketName = _s3Config.ImageBucket,
                Key = s3Key
            };

            await _s3Client.DeleteObjectAsync(deleteRequest);

            _logger.LogInformation("Image archived: {S3Key} -> {DeletedKey} for article {ArticleId} by user {UserId}",
                s3Key, deletedKey, articleId, userId);

            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to delete image {ImageId} for article {ArticleId}", imageId, articleId);
            return false;
        }
    }

    public async Task<string> GenerateCdnUrlAsync(string s3Key)
    {
        // Generate CDN URL using the configured base URL
        var cdnUrl = $"{_cdnConfig.BaseUrl.TrimEnd('/')}/{s3Key}";

        _logger.LogDebug("Generated CDN URL: {CdnUrl} for S3 key: {S3Key}", cdnUrl, s3Key);

        return await Task.FromResult(cdnUrl);
    }

    public async Task<bool> ValidateImageAsync(IFormFile file)
    {
        if (file == null || file.Length == 0)
            return false;

        // Check file size (max 10MB)
        if (file.Length > 10 * 1024 * 1024)
        {
            _logger.LogWarning("Image file too large: {Size} bytes", file.Length);
            return false;
        }

        // Check file extension
        var extension = Path.GetExtension(file.FileName);
        if (!_allowedExtensions.Contains(extension))
        {
            _logger.LogWarning("Invalid file extension: {Extension}", extension);
            return false;
        }

        // Check MIME type
        if (!_allowedMimeTypes.Contains(file.ContentType))
        {
            _logger.LogWarning("Invalid MIME type: {MimeType}", file.ContentType);
            return false;
        }

        return await Task.FromResult(true);
    }

    private async Task<(int width, int height)> GetImageDimensionsAsync(IFormFile file)
    {
        try
        {
            using var stream = file.OpenReadStream();
            return await GetImageDimensionsFromStreamAsync(stream);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to get image dimensions for {FileName}, using defaults", file.FileName);
            return (800, 600); // Default dimensions
        }
    }

    private async Task<(int width, int height)> GetImageDimensionsFromStreamAsync(Stream stream)
    {
        try
        {
            using var image = await Image.LoadAsync(stream);
            return (image.Width, image.Height);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to get image dimensions from stream, using defaults");
            return (800, 600); // Default dimensions
        }
    }

    private string GetExtensionFromMimeType(string mimeType)
    {
        return mimeType.ToLowerInvariant() switch
        {
            "image/jpeg" => ".jpg",
            "image/png" => ".png",
            "image/webp" => ".webp",
            "image/gif" => ".gif",
            _ => ".jpg"
        };
    }
}