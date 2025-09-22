using SixteenScore.Api.DTOs;
using SixteenScore.Api.Models;
using SixteenScore.Api.Repositories;
using Slugify;
using AutoMapper;
using System.Text.Json;

namespace SixteenScore.Api.Services;

public class ArticleService : IArticleService
{
    private readonly IArticleRepository _articleRepository;
    private readonly ILambdaIntegrationService _lambdaService;
    private readonly IImageUploadService _imageUploadService;
    private readonly IMapper _mapper;
    private readonly ISlugHelper _slugHelper;
    private readonly ILogger<ArticleService> _logger;

    public ArticleService(
        IArticleRepository articleRepository,
        ILambdaIntegrationService lambdaService,
        IImageUploadService imageUploadService,
        IMapper mapper,
        ISlugHelper slugHelper,
        ILogger<ArticleService> logger)
    {
        _articleRepository = articleRepository;
        _lambdaService = lambdaService;
        _imageUploadService = imageUploadService;
        _mapper = mapper;
        _slugHelper = slugHelper;
        _logger = logger;
    }

    public async Task<ArticleResponseDto?> GetByIdAsync(int id)
    {
        try
        {
            var article = await _articleRepository.GetByIdAsync(id);
            return article != null ? _mapper.Map<ArticleResponseDto>(article) : null;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting article by ID {ArticleId}", id);
            throw;
        }
    }

    public async Task<ArticleResponseDto?> GetBySlugAsync(string slug)
    {
        try
        {
            var article = await _articleRepository.GetBySlugAsync(slug);
            return article != null ? _mapper.Map<ArticleResponseDto>(article) : null;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting article by slug {Slug}", slug);
            throw;
        }
    }

    public async Task<List<ArticleListItemDto>> GetByCategoryAsync(string category, int page = 1, int pageSize = 20)
    {
        try
        {
            var articles = await _articleRepository.GetByCategoryAsync(category, pageSize);
            return _mapper.Map<List<ArticleListItemDto>>(articles);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting articles by category {Category}", category);
            throw;
        }
    }

    public async Task<List<ArticleListItemDto>> GetPublishedArticlesAsync(int page = 1, int pageSize = 20)
    {
        try
        {
            var articles = await _articleRepository.GetPublishedArticlesAsync(pageSize);
            return _mapper.Map<List<ArticleListItemDto>>(articles);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting published articles");
            throw;
        }
    }

    public async Task<List<ArticleListItemDto>> GetDraftArticlesAsync(int page = 1, int pageSize = 20)
    {
        try
        {
            var articles = await _articleRepository.GetDraftArticlesAsync(pageSize);
            return _mapper.Map<List<ArticleListItemDto>>(articles);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting draft articles");
            throw;
        }
    }

    public async Task<List<ArticleListItemDto>> GetArticlesNeedingRegenerationAsync(int page = 1, int pageSize = 20)
    {
        try
        {
            var articles = await _articleRepository.GetArticlesNeedingRegenerationAsync(pageSize);
            return _mapper.Map<List<ArticleListItemDto>>(articles);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting articles needing regeneration");
            throw;
        }
    }

    public async Task<ArticleResponseDto> CreateAsync(CreateArticleRequest request, string userId)
    {
        try
        {
            // Validate request
            var validationErrors = await ValidateArticleAsync(request);
            if (validationErrors.Any())
            {
                throw new ArgumentException($"Validation failed: {string.Join(", ", validationErrors)}");
            }

            // Validate DynamoDB attribute size limits for creation
            ValidateDynamoDbAttributeSizesForCreate(request);

            // Generate unique slug
            var baseSlug = _slugHelper.GenerateSlug(request.Title);
            var slug = await GenerateUniqueSlugAsync(baseSlug);

            // Map to entity
            var article = _mapper.Map<Article>(request);
            article.Slug = slug;
            article.Status = ArticleStatus.Draft;

            // Generate next ID (in real implementation, this would be handled by DynamoDB auto-increment or sequence)
            article.Id = await GenerateNextIdAsync();

            // Process images if any are uploaded
            if (request.Images?.Any() == true)
            {
                await ProcessUploadedImagesAsync(article, request.Images, request.ImageMetadata, userId);
            }

            // Create article
            var createdArticle = await _articleRepository.CreateAsync(article, userId);

            _logger.LogInformation("Created article {ArticleId} '{Title}' by user {UserId}",
                createdArticle.Id, createdArticle.Title, userId);

            return _mapper.Map<ArticleResponseDto>(createdArticle);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error creating article by user {UserId}", userId);
            throw;
        }
    }

    public async Task<ArticleResponseDto> UpdateAsync(int id, UpdateArticleRequest request, string userId)
    {
        try
        {
            // Validate request
            var validationErrors = await ValidateArticleUpdateAsync(id, request);
            if (validationErrors.Any())
            {
                throw new ArgumentException($"Validation failed: {string.Join(", ", validationErrors)}");
            }

            // Validate DynamoDB attribute size limits
            ValidateDynamoDbAttributeSizes(request);

            // Get existing article
            var existingArticle = await _articleRepository.GetByIdAsync(id);
            if (existingArticle == null)
            {
                throw new ArgumentException($"Article with ID {id} not found");
            }

            // Check version conflict
            if (await _articleRepository.HasVersionConflictAsync(id, request.ExpectedVersion))
            {
                throw new InvalidOperationException($"Version conflict: Article has been modified by another user. Expected version {request.ExpectedVersion}, current version {existingArticle.ContentVersion}");
            }

            // Image changes are handled through separate endpoints
            // UpdateArticleRequest doesn't include ImageMetadata for simplicity

            // Apply updates
            ApplyUpdatesToArticle(existingArticle, request);

            // Update slug if title changed
            if (!string.IsNullOrEmpty(request.Title) && request.Title != existingArticle.Title)
            {
                var newSlug = _slugHelper.GenerateSlug(request.Title);
                if (newSlug != existingArticle.Slug)
                {
                    existingArticle.Slug = await GenerateUniqueSlugAsync(newSlug, id);
                }
            }

            // Process image changes (uploads, deletions)
            if (request.Images?.Any() == true || request.ImagesToDelete?.Any() == true)
            {
                await ProcessImageChangesAsync(existingArticle, request, userId);
            }

            // Update article
            var updatedArticle = await _articleRepository.UpdateAsync(existingArticle, userId, request.ExpectedVersion);

            // Validate flag relationships after update
            ValidateArticleFlags(updatedArticle);

            _logger.LogInformation("Updated article {ArticleId} from version {OldVersion} to {NewVersion} by user {UserId}",
                id, request.ExpectedVersion, updatedArticle.ContentVersion, userId);

            return _mapper.Map<ArticleResponseDto>(updatedArticle);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error updating article {ArticleId} by user {UserId}", id, userId);
            throw;
        }
    }

    public async Task<ArticleResponseDto> PublishAsync(int id, PublishArticleRequest request, string userId)
    {
        try
        {
            var article = await _articleRepository.GetByIdAsync(id);
            if (article == null)
            {
                throw new ArgumentException($"Article with ID {id} not found");
            }

            // Check version conflict unless forced
            if (!request.ForcePublish && await _articleRepository.HasVersionConflictAsync(id, request.ExpectedVersion))
            {
                throw new InvalidOperationException($"Version conflict: Article has been modified by another user. Expected version {request.ExpectedVersion}, current version {article.ContentVersion}");
            }

            // Ensure article is available for generation (draft or published, but not deleted)
            if (article.Status == ArticleStatus.Deleted)
            {
                throw new InvalidOperationException($"Cannot publish deleted articles. Current status: {article.Status}");
            }

            _logger.LogInformation("Starting publish process for article {ArticleId} (status: {Status}) by user {UserId}. Lambda will be triggered first, then status updated.",
                id, article.Status, userId);

            // STEP 1: Trigger Lambda with current article (draft or published status)
            LambdaGenerationResponse lambdaResponse;
            try
            {
                _logger.LogInformation("Triggering Lambda generation for article {ArticleId} with status {Status}", id, article.Status);
                lambdaResponse = await _lambdaService.GenerateStaticHtmlAsync(id, userId, article.ContentVersion);

                if (!lambdaResponse.Success)
                {
                    _logger.LogError("Lambda generation failed for article {ArticleId}: {Message}", id, lambdaResponse.Message);
                    throw new InvalidOperationException($"Failed to generate static HTML: {lambdaResponse.Message}");
                }

                _logger.LogInformation("Lambda generation successful for article {ArticleId}, live URL: {LiveUrl}", id, lambdaResponse.Url);
            }
            catch (Exception lambdaEx)
            {
                _logger.LogError(lambdaEx, "Error during Lambda generation for article {ArticleId}", id);
                throw new InvalidOperationException($"Failed to generate static content: {lambdaEx.Message}", lambdaEx);
            }

            // STEP 2: Lambda succeeded, now atomically update DynamoDB with published status and generation metadata
            Article publishedArticle;
            try
            {
                _logger.LogInformation("Lambda succeeded, now updating article {ArticleId} to published status with generation metadata", id);

                publishedArticle = await _articleRepository.AtomicPublishAsync(
                    id,
                    userId,
                    request.ExpectedVersion);

                _logger.LogInformation("Article {ArticleId} successfully published by user {UserId}. Content is live and status updated.", id, userId);
            }
            catch (Exception dbEx)
            {
                _logger.LogCritical(dbEx,
                    "CRITICAL: Lambda generation succeeded but database update failed for article {ArticleId}. " +
                    "Article content is LIVE at {LiveUrl} but status not updated to published. Manual sync required.",
                    id, lambdaResponse.Url);

                throw new InvalidOperationException(
                    $"Publish partially succeeded - content is live at {lambdaResponse.Url} but database update failed. " +
                    $"Please use sync-status endpoint to fix. Article ID: {id}",
                    dbEx);
            }

            // Validate flag relationships after publish
            ValidateArticleFlags(publishedArticle);

            return _mapper.Map<ArticleResponseDto>(publishedArticle);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error publishing article {ArticleId} by user {UserId}", id, userId);
            throw;
        }
    }

    public async Task<ArticleResponseDto> UnpublishAsync(int id, string userId)
    {
        try
        {
            var article = await _articleRepository.GetByIdAsync(id);
            if (article == null)
            {
                throw new ArgumentException($"Article with ID {id} not found");
            }

            if (article.Status != ArticleStatus.Published)
            {
                throw new InvalidOperationException($"Article {id} is not currently published");
            }

            // Update status to draft
            var unpublishedArticle = await _articleRepository.UpdateStatusAsync(id, ArticleStatus.Draft, userId, article.ContentVersion);

            _logger.LogInformation("Unpublished article {ArticleId} by user {UserId}", id, userId);

            // Optionally delete static HTML files
            try
            {
                var lambdaResponse = await _lambdaService.DeleteStaticHtmlAsync(id, userId);
                if (lambdaResponse.Success)
                {
                    _logger.LogInformation("Static HTML deletion triggered successfully for article {ArticleId}", id);
                }
                else
                {
                    _logger.LogWarning("Static HTML deletion failed for article {ArticleId}: {Message}", id, lambdaResponse.Message);
                }
            }
            catch (Exception lambdaEx)
            {
                _logger.LogError(lambdaEx, "Error triggering Lambda deletion for article {ArticleId}", id);
            }

            return _mapper.Map<ArticleResponseDto>(unpublishedArticle);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error unpublishing article {ArticleId} by user {UserId}", id, userId);
            throw;
        }
    }

    public async Task<bool> DeleteAsync(int id, string userId)
    {
        try
        {
            var article = await _articleRepository.GetByIdAsync(id);
            if (article == null)
            {
                return false;
            }

            // Update status to deleted instead of hard delete
            await _articleRepository.UpdateStatusAsync(id, ArticleStatus.Deleted, userId, article.ContentVersion);

            _logger.LogInformation("Deleted article {ArticleId} by user {UserId}", id, userId);

            // Delete static HTML files if published
            if (article.Status == ArticleStatus.Published)
            {
                try
                {
                    await _lambdaService.DeleteStaticHtmlAsync(id, userId);
                }
                catch (Exception lambdaEx)
                {
                    _logger.LogError(lambdaEx, "Error deleting static HTML for deleted article {ArticleId}", id);
                }
            }

            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error deleting article {ArticleId} by user {UserId}", id, userId);
            throw;
        }
    }

    public async Task<bool> HasVersionConflictAsync(int id, int expectedVersion)
    {
        return await _articleRepository.HasVersionConflictAsync(id, expectedVersion);
    }

    public async Task<ArticleResponseDto?> GetVersionInfoAsync(int id)
    {
        try
        {
            var article = await _articleRepository.GetVersionInfoAsync(id);
            return article != null ? _mapper.Map<ArticleResponseDto>(article) : null;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting version info for article {ArticleId}", id);
            throw;
        }
    }

    public async Task<Article?> GetArticleAsync(int id)
    {
        return await _articleRepository.GetByIdAsync(id);
    }

    public async Task<ArticleResponseDto> UpdateArticleStatusAsync(int id, UpdateArticleStatusRequest request)
    {
        try
        {
            // Create a specialized update for deletion with proper metadata
            var updateExpression = new Dictionary<string, object>
            {
                ["status"] = request.Status.ToString(),
                ["contentVersion"] = request.ExpectedVersion + 1,
                ["updatedAt"] = DateTime.UtcNow
            };

            if (request.DeletedBy != null)
            {
                updateExpression["deletedBy"] = request.DeletedBy;
            }
            if (request.DeletedAt.HasValue)
            {
                updateExpression["deletedAt"] = request.DeletedAt.Value;
            }
            if (request.DeletionReason != null)
            {
                updateExpression["deletionReason"] = request.DeletionReason;
            }

            // Use existing repository method with enhanced parameters
            var article = await _articleRepository.UpdateStatusAsync(
                id,
                request.Status,
                request.DeletedBy ?? "system",
                request.ExpectedVersion
            );

            _logger.LogInformation("Updated article {ArticleId} status to {Status}", id, request.Status);

            return _mapper.Map<ArticleResponseDto>(article);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error updating article {ArticleId} status", id);
            throw;
        }
    }

    public async Task<LambdaGenerationResponse> GenerateStaticHtmlAsync(int id, string userId, bool forceRegenerate = false)
    {
        try
        {
            var article = await _articleRepository.GetByIdAsync(id);
            if (article == null)
            {
                return new LambdaGenerationResponse
                {
                    Success = false,
                    Message = $"Article with ID {id} not found"
                };
            }

            if (article.Status != ArticleStatus.Published)
            {
                return new LambdaGenerationResponse
                {
                    Success = false,
                    Message = $"Article {id} is not published"
                };
            }

            return await _lambdaService.GenerateStaticHtmlAsync(id, userId, article.ContentVersion, forceRegenerate);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error generating static HTML for article {ArticleId}", id);
            return new LambdaGenerationResponse
            {
                Success = false,
                Message = $"Error generating static HTML: {ex.Message}"
            };
        }
    }

    public async Task<LambdaGenerationResponse> RegenerateStaticHtmlAsync(int id, string userId)
    {
        return await _lambdaService.RegenerateStaticHtmlAsync(id, userId);
    }

    public async Task<LambdaGenerationResponse> DeleteStaticHtmlAsync(int id, string userId)
    {
        return await _lambdaService.DeleteStaticHtmlAsync(id, userId);
    }

    public async Task<List<LambdaGenerationResponse>> BulkRegenerateAsync(List<int> articleIds, string userId)
    {
        return await _lambdaService.BulkRegenerateAsync(articleIds, userId);
    }


    private async Task ProcessImageChangesAsync(Article existingArticle, ArticleImageMetadataDto newImageMetadata, string userId)
    {
        var existingImages = existingArticle.ImageMetadata?.Images ?? new List<ArticleImage>();
        var newImages = newImageMetadata.Images ?? new List<ArticleImageDto>();

        // Create lookup dictionaries
        var existingImagesById = existingImages.ToDictionary(i => i.Id);
        var newImagesById = newImages.ToDictionary(i => i.Id);

        // 1. Find removed images
        var removedImageIds = existingImagesById.Keys.Except(newImagesById.Keys).ToList();
        foreach (var imageId in removedImageIds)
        {
            _logger.LogInformation("Detected removed image {ImageId} from article {ArticleId}", imageId, existingArticle.Id);
            // Archive the removed image
            var oldImage = existingImagesById[imageId];
            if (!string.IsNullOrEmpty(oldImage.S3Key))
            {
                await ArchiveOldImageAsync(oldImage.S3Key, existingArticle.Id, imageId);
            }
        }

        // 2. Find added images
        var addedImageIds = newImagesById.Keys.Except(existingImagesById.Keys).ToList();
        foreach (var imageId in addedImageIds)
        {
            _logger.LogInformation("Detected new image {ImageId} for article {ArticleId}", imageId, existingArticle.Id);
        }

        // 3. Find potentially replaced images (same ID but different CDN URL or S3 key)
        var commonImageIds = existingImagesById.Keys.Intersect(newImagesById.Keys).ToList();
        foreach (var imageId in commonImageIds)
        {
            var existingImage = existingImagesById[imageId];
            var newImage = newImagesById[imageId];

            // Check if image was replaced (different CDN URL or S3 key)
            if (existingImage.CdnUrl != newImage.CdnUrl || existingImage.S3Key != newImage.S3Key)
            {
                _logger.LogInformation("Detected replaced image {ImageId} in article {ArticleId}, keeping stable ID",
                    imageId, existingArticle.Id);

                // Archive the old version
                if (!string.IsNullOrEmpty(existingImage.S3Key))
                {
                    await ArchiveOldImageAsync(existingImage.S3Key, existingArticle.Id, imageId);
                }
            }
        }

        // 4. Update the article's image metadata with new data
        existingArticle.ImageMetadata = new ArticleImageMetadata
        {
            TotalImages = newImages.Count,
            Images = newImages.Select(dto => new ArticleImage
            {
                Id = dto.Id, // Preserve existing IDs for stable references
                CdnUrl = dto.CdnUrl,
                Alt = dto.Alt,
                Caption = dto.Caption,
                Width = dto.Width,
                Height = dto.Height,
                S3Key = dto.S3Key,
                UploadedAt = dto.UploadedAt,
                UploadedBy = dto.UploadedBy
            }).ToList()
        };

        // Featured image is managed separately through the root-level featuredImageId field

        _logger.LogInformation("Processed image changes for article {ArticleId}: {Added} added, {Removed} removed, {Total} total",
            existingArticle.Id, addedImageIds.Count, removedImageIds.Count, newImages.Count);
    }

    private void ValidateDynamoDbAttributeSizes(UpdateArticleRequest request)
    {
        // const int MAX_ATTRIBUTE_SIZE = 400 * 1024; // 400KB per attribute - for future use
        const int MAX_SAFE_CONTENT_SIZE = 300 * 1024; // 300KB for content, leaving room for growth

        // Validate content size (largest likely attribute)
        if (request.Content != null)
        {
            var contentJson = JsonSerializer.Serialize(request.Content);
            var contentSize = System.Text.Encoding.UTF8.GetByteCount(contentJson);

            if (contentSize > MAX_SAFE_CONTENT_SIZE)
            {
                throw new ArgumentException(
                    $"Article content too large ({contentSize:N0} bytes). " +
                    $"Maximum allowed: {MAX_SAFE_CONTENT_SIZE:N0} bytes. " +
                    $"Consider splitting into multiple articles or reducing content size.");
            }

            _logger.LogDebug("Content size validation passed: {ContentSize} bytes", contentSize);
        }

        // Validate other string fields
        ValidateStringField(request.Title, "Title", 1000);
        ValidateStringField(request.Excerpt, "Excerpt", 5000);
        ValidateStringField(request.MetaTitle, "Meta Title", 200);
        ValidateStringField(request.MetaDescription, "Meta Description", 500);

        // Validate keywords array
        if (request.Keywords != null)
        {
            var keywordsSize = request.Keywords.Sum(k => k?.Length ?? 0) + (request.Keywords.Count * 10); // Overhead
            if (keywordsSize > 5000)
            {
                throw new ArgumentException(
                    $"Keywords too large ({keywordsSize:N0} characters). " +
                    $"Maximum 5000 characters total. Consider reducing number of keywords.");
            }
        }
    }

    private void ValidateDynamoDbAttributeSizesForCreate(CreateArticleRequest request)
    {
        const int MAX_SAFE_CONTENT_SIZE = 300 * 1024; // 300KB for content

        // Validate content size (largest likely attribute)
        if (request.Content != null)
        {
            var contentJson = JsonSerializer.Serialize(request.Content);
            var contentSize = System.Text.Encoding.UTF8.GetByteCount(contentJson);

            if (contentSize > MAX_SAFE_CONTENT_SIZE)
            {
                throw new ArgumentException(
                    $"Article content too large ({contentSize:N0} bytes). " +
                    $"Maximum allowed: {MAX_SAFE_CONTENT_SIZE:N0} bytes. " +
                    $"Consider splitting into multiple articles or reducing content size.");
            }
        }

        // Validate other fields
        ValidateStringField(request.Title, "Title", 1000);
        ValidateStringField(request.Excerpt, "Excerpt", 5000);
        ValidateStringField(request.MetaTitle, "Meta Title", 200);
        ValidateStringField(request.MetaDescription, "Meta Description", 500);

        // Validate keywords
        if (request.Keywords != null)
        {
            var keywordsSize = request.Keywords.Sum(k => k?.Length ?? 0) + (request.Keywords.Count * 10);
            if (keywordsSize > 5000)
            {
                throw new ArgumentException(
                    $"Keywords too large ({keywordsSize:N0} characters). Maximum 5000 characters total.");
            }
        }
    }

    private void ValidateStringField(string? value, string fieldName, int maxLength)
    {
        if (value != null && value.Length > maxLength)
        {
            throw new ArgumentException(
                $"{fieldName} too long ({value.Length:N0} characters). " +
                $"Maximum allowed: {maxLength:N0} characters.");
        }
    }

    private void ValidateArticleFlags(Article article)
    {
        // Critical Flag Relationship Validation

        // Rule 1: Version consistency
        if (article.PublishedContentVersion.HasValue &&
            article.PublishedContentVersion > article.ContentVersion)
        {
            throw new InvalidOperationException(
                $"Invalid state: Published version ({article.PublishedContentVersion}) " +
                $"cannot be greater than content version ({article.ContentVersion})");
        }

        if (article.GeneratedContentVersion.HasValue &&
            article.GeneratedContentVersion > article.ContentVersion)
        {
            throw new InvalidOperationException(
                $"Invalid state: Generated version ({article.GeneratedContentVersion}) " +
                $"cannot be greater than content version ({article.ContentVersion})");
        }

        // Rule 2: Published status consistency
        if (article.Status == ArticleStatus.Published)
        {
            if (!article.PublishedContentVersion.HasValue)
            {
                throw new InvalidOperationException(
                    "Published articles must have a published content version");
            }

            if (string.IsNullOrEmpty(article.LiveUrl))
            {
                _logger.LogWarning("Published article {ArticleId} missing live URL", article.Id);
            }

            if (!article.GeneratedContentVersion.HasValue ||
                article.GeneratedContentVersion != article.PublishedContentVersion)
            {
                _logger.LogWarning("Published article {ArticleId} has version mismatch: " +
                    "published={PublishedVersion}, generated={GeneratedVersion}",
                    article.Id, article.PublishedContentVersion, article.GeneratedContentVersion);
            }
        }

        // Rule 3: Deleted status consistency
        if (article.Status == ArticleStatus.Deleted)
        {
            if (!string.IsNullOrEmpty(article.LiveUrl))
            {
                throw new InvalidOperationException(
                    "Deleted articles should not have live URLs");
            }

            if (article.GeneratedContentVersion.HasValue && article.GeneratedContentVersion > 0)
            {
                throw new InvalidOperationException(
                    "Deleted articles should not have active generated content");
            }
        }

        // Rule 4: Draft status consistency
        if (article.Status == ArticleStatus.Draft)
        {
            // Draft can have publishedContentVersion if it was previously published
            // But if it has unpublished changes, warn about potential confusion
            if (article.PublishedContentVersion.HasValue &&
                article.PublishedContentVersion == article.ContentVersion &&
                !string.IsNullOrEmpty(article.LiveUrl))
            {
                _logger.LogWarning("Article {ArticleId} marked as draft but appears to be live " +
                    "with matching versions. Possible status inconsistency.", article.Id);
            }
        }
    }

    private void ValidateImageMetadataSize(ArticleImageMetadataDto imageMetadata)
    {
        // const int MAX_DYNAMODB_ITEM_SIZE = 400 * 1024; // 400KB - for future use
        const int MAX_SAFE_IMAGE_METADATA_SIZE = 50 * 1024; // 50KB for images, leaving room for other article data

        // Estimate image metadata size
        var estimatedSize = 0;
        foreach (var image in imageMetadata.Images)
        {
            estimatedSize += image.Id?.Length ?? 0;
            estimatedSize += image.CdnUrl?.Length ?? 0;
            estimatedSize += image.Alt?.Length ?? 0;
            estimatedSize += image.Caption?.Length ?? 0;
            estimatedSize += image.S3Key?.Length ?? 0;
            estimatedSize += image.UploadedBy?.Length ?? 0;
            estimatedSize += 200; // Overhead for DynamoDB structure, numbers, timestamps
        }

        if (estimatedSize > MAX_SAFE_IMAGE_METADATA_SIZE)
        {
            throw new ArgumentException(
                $"Image metadata too large ({estimatedSize:N0} bytes estimated). " +
                $"Maximum allowed: {MAX_SAFE_IMAGE_METADATA_SIZE:N0} bytes. " +
                $"Consider shortening image captions or descriptions.");
        }

        // Check individual image caption size
        foreach (var image in imageMetadata.Images)
        {
            if ((image.Caption?.Length ?? 0) > 1000)
            {
                throw new ArgumentException(
                    $"Image caption too long for image {image.Id}. " +
                    $"Maximum 1000 characters, got {image.Caption!.Length}.");
            }

            if ((image.Alt?.Length ?? 0) > 500)
            {
                throw new ArgumentException(
                    $"Image alt text too long for image {image.Id}. " +
                    $"Maximum 500 characters, got {image.Alt!.Length}.");
            }
        }

        _logger.LogDebug("Image metadata size validation passed: {EstimatedSize} bytes for {ImageCount} images",
            estimatedSize, imageMetadata.Images.Count);
    }

    private async Task ArchiveOldImageAsync(string s3Key, int articleId, string imageId)
    {
        try
        {
            _logger.LogInformation("Archiving old image {S3Key} for article {ArticleId}", s3Key, articleId);

            // Create archived version of the old image with timestamp suffix
            var archivedKey = $"{s3Key}_replaced_{DateTime.UtcNow:yyyyMMddHHmmss}";

            // For now, just log the operation since we don't have S3 service injected here
            // In full implementation, this would copy the image with new key
            _logger.LogInformation("Old image would be archived as: {ArchivedKey}", archivedKey);

            // Simulate async operation
            await Task.Delay(10);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error archiving old image {S3Key} for article {ArticleId}", s3Key, articleId);
            // Don't throw - archiving failure shouldn't block the main operation
        }
    }

    public async Task<List<ArticleListItemDto>> BulkUpdateStatusAsync(List<int> articleIds, ArticleStatus status, string userId)
    {
        var results = new List<ArticleListItemDto>();

        foreach (var articleId in articleIds)
        {
            try
            {
                var article = await _articleRepository.GetByIdAsync(articleId);
                if (article != null)
                {
                    var updatedArticle = await _articleRepository.UpdateStatusAsync(articleId, status, userId, article.ContentVersion);
                    results.Add(_mapper.Map<ArticleListItemDto>(updatedArticle));
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error updating status for article {ArticleId}", articleId);
            }
        }

        return results;
    }

    public async Task<bool> ValidateSlugAsync(string slug, int? excludeId = null)
    {
        return !await _articleRepository.SlugExistsAsync(slug, excludeId);
    }

    public async Task<List<string>> ValidateArticleAsync(CreateArticleRequest request)
    {
        var errors = new List<string>();

        if (string.IsNullOrWhiteSpace(request.Title))
        {
            errors.Add("Title is required");
        }
        else
        {
            // Validate slug uniqueness asynchronously
            var slug = _slugHelper.GenerateSlug(request.Title);
            var slugExists = await _articleRepository.SlugExistsAsync(slug);
            if (slugExists)
            {
                errors.Add("Article with this title already exists (slug conflict)");
            }
        }

        if (string.IsNullOrWhiteSpace(request.Category))
        {
            errors.Add("Category is required");
        }

        if (request.Content?.Blocks == null || !request.Content.Blocks.Any())
        {
            errors.Add("Content is required");
        }

        return errors;
    }

    public async Task<List<string>> ValidateArticleUpdateAsync(int id, UpdateArticleRequest request)
    {
        var errors = new List<string>();

        var exists = await _articleRepository.ExistsAsync(id);
        if (!exists)
        {
            errors.Add($"Article with ID {id} does not exist");
        }

        if (!string.IsNullOrEmpty(request.Title))
        {
            var newSlug = _slugHelper.GenerateSlug(request.Title);
            var slugValid = await ValidateSlugAsync(newSlug, id);
            if (!slugValid)
            {
                errors.Add("Generated slug already exists");
            }
        }

        return errors;
    }

    private void ApplyUpdatesToArticle(Article article, UpdateArticleRequest request)
    {
        if (!string.IsNullOrEmpty(request.Title))
            article.Title = request.Title;

        if (!string.IsNullOrEmpty(request.Category))
            article.Category = request.Category;

        if (!string.IsNullOrEmpty(request.Excerpt))
            article.Excerpt = request.Excerpt;

        if (request.Content != null)
            article.Content = _mapper.Map<StructuredContent>(request.Content);

        if (request.Keywords != null)
            article.Keywords = request.Keywords;

        if (!string.IsNullOrEmpty(request.MetaTitle))
            article.MetaTitle = request.MetaTitle;

        if (!string.IsNullOrEmpty(request.MetaDescription))
            article.MetaDescription = request.MetaDescription;

        // Status transition logic when content is edited:
        // Published -> Draft: Content is newer than what's live on the site
        // Deleted -> Draft: Article has been updated after deletion, resurrect as draft
        if (article.Status == ArticleStatus.Published)
        {
            article.Status = ArticleStatus.Draft;
            _logger.LogInformation("Article {ArticleId} status changed from Published to Draft due to content edit", article.Id);
        }
        else if (article.Status == ArticleStatus.Deleted)
        {
            article.Status = ArticleStatus.Draft;
            // Clear deletion metadata when resurrecting
            article.DeletedAt = null;
            article.DeletedBy = null;
            article.DeletionReason = null;
            _logger.LogInformation("Article {ArticleId} status changed from Deleted to Draft due to content edit - article resurrected", article.Id);
        }
    }

    private async Task<string> GenerateUniqueSlugAsync(string baseSlug, int? excludeId = null)
    {
        var slug = baseSlug;
        var counter = 1;

        while (!await ValidateSlugAsync(slug, excludeId))
        {
            slug = $"{baseSlug}-{counter}";
            counter++;
        }

        return slug;
    }

    private async Task<int> GenerateNextIdAsync()
    {
        // In a real implementation, this would use DynamoDB sequences or auto-increment
        // For now, generate a random ID (not recommended for production)
        var random = new Random();
        int id;
        do
        {
            id = random.Next(1000, 999999);
        } while (await _articleRepository.ExistsAsync(id));

        return id;
    }

    public async Task<ArticleResponseDto> ForceStatusUpdateAsync(int id, ArticleStatus status, string userId, string reason)
    {
        try
        {
            var article = await _articleRepository.GetByIdAsync(id);
            if (article == null)
            {
                throw new ArgumentException($"Article with ID {id} not found");
            }

            // Force update status without version checks (admin recovery operation)
            var updatedArticle = await _articleRepository.UpdateStatusAsync(id, status, userId, article.ContentVersion);

            _logger.LogWarning("Admin force status update for article {ArticleId} to {Status} by {UserId}. Reason: {Reason}",
                id, status, userId, reason);

            return _mapper.Map<ArticleResponseDto>(updatedArticle);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error in force status update for article {ArticleId}", id);
            throw;
        }
    }

    private async Task ProcessUploadedImagesAsync(Article article, List<IFormFile> images, List<UploadImageMetadataDto>? metadata, string userId)
    {
        var uploadedImages = new List<ArticleImage>();
        var imagePositions = new List<ImagePosition>();

        // Validate max 5 images
        if (images.Count > 5)
        {
            throw new ArgumentException("Maximum 5 images allowed per article");
        }

        for (int i = 0; i < images.Count; i++)
        {
            var file = images[i];
            var meta = metadata?.ElementAtOrDefault(i);

            // Upload image to S3 and get CDN URL
            var uploadedImageDto = await _imageUploadService.UploadImageAsync(article.Id, file, userId);

            // Create ArticleImage for DynamoDB storage
            var articleImage = new ArticleImage
            {
                Id = uploadedImageDto.Id,
                CdnUrl = uploadedImageDto.CdnUrl,
                Alt = meta?.Alt ?? uploadedImageDto.Alt,
                Caption = meta?.Caption,
                Width = uploadedImageDto.Width,
                Height = uploadedImageDto.Height,
                S3Key = uploadedImageDto.S3Key,
                UploadedAt = uploadedImageDto.UploadedAt,
                UploadedBy = uploadedImageDto.UploadedBy
            };

            // Add to image positions if specified
            if (meta?.InsertAfterBlock.HasValue == true)
            {
                imagePositions.Add(new ImagePosition
                {
                    AfterBlock = meta.InsertAfterBlock.Value,
                    ImageId = articleImage.Id
                });
            }

            // Set as featured image if specified
            if (meta?.IsFeatured == true)
            {
                article.FeaturedImageId = articleImage.Id;
            }

            uploadedImages.Add(articleImage);
        }

        // Update article's image metadata
        if (uploadedImages.Any())
        {
            article.ImageMetadata = new ArticleImageMetadata
            {
                TotalImages = uploadedImages.Count,
                Images = uploadedImages
            };

            // Update content image positions
            if (imagePositions.Any())
            {
                article.Content.ImagePositions = imagePositions;
            }

            _logger.LogInformation("Processed {ImageCount} images for article {ArticleId}", uploadedImages.Count, article.Id);
        }
    }

    private async Task ProcessImageChangesAsync(Article existingArticle, UpdateArticleRequest request, string userId)
    {
        var existingImages = existingArticle.ImageMetadata?.Images ?? new List<ArticleImage>();
        var imagesToDelete = new List<string>();
        var newImages = new List<ArticleImage>();

        // Handle image deletions
        if (request.ImagesToDelete?.Any() == true)
        {
            foreach (var imageId in request.ImagesToDelete)
            {
                var existingImage = existingImages.FirstOrDefault(img => img.Id == imageId);
                if (existingImage != null)
                {
                    // Archive the image in S3
                    await _imageUploadService.DeleteImageAsync(existingArticle.Id, imageId, userId);
                    imagesToDelete.Add(imageId);
                    _logger.LogInformation("Marked image {ImageId} for deletion from article {ArticleId}", imageId, existingArticle.Id);
                }
            }

            // Remove deleted images from the list
            existingImages = existingImages.Where(img => !imagesToDelete.Contains(img.Id)).ToList();
        }

        // Handle new image uploads
        if (request.Images?.Any() == true)
        {
            // Check total image count
            var totalImages = existingImages.Count + request.Images.Count;
            if (totalImages > 5)
            {
                throw new ArgumentException($"Maximum 5 images allowed per article. Current: {existingImages.Count}, Trying to add: {request.Images.Count}");
            }

            for (int i = 0; i < request.Images.Count; i++)
            {
                var file = request.Images[i];
                var meta = request.ImageMetadata?.ElementAtOrDefault(i);

                // Upload new image
                var uploadedImageDto = await _imageUploadService.UploadImageAsync(existingArticle.Id, file, userId);

                // Create ArticleImage for DynamoDB
                var articleImage = new ArticleImage
                {
                    Id = uploadedImageDto.Id,
                    CdnUrl = uploadedImageDto.CdnUrl,
                    Alt = meta?.Alt ?? uploadedImageDto.Alt,
                    Caption = meta?.Caption,
                    Width = uploadedImageDto.Width,
                    Height = uploadedImageDto.Height,
                    S3Key = uploadedImageDto.S3Key,
                    UploadedAt = uploadedImageDto.UploadedAt,
                    UploadedBy = uploadedImageDto.UploadedBy
                };

                newImages.Add(articleImage);

                // Update featured image if specified
                if (meta?.IsFeatured == true)
                {
                    existingArticle.FeaturedImageId = articleImage.Id;
                }

                // Add to image positions if specified
                if (meta?.InsertAfterBlock.HasValue == true)
                {
                    existingArticle.Content.ImagePositions ??= new List<ImagePosition>();
                    existingArticle.Content.ImagePositions.Add(new ImagePosition
                    {
                        AfterBlock = meta.InsertAfterBlock.Value,
                        ImageId = articleImage.Id
                    });
                }
            }
        }

        // Update article's image metadata
        var allImages = existingImages.Concat(newImages).ToList();
        if (allImages.Any())
        {
            existingArticle.ImageMetadata = new ArticleImageMetadata
            {
                TotalImages = allImages.Count,
                Images = allImages
            };
        }
        else
        {
            existingArticle.ImageMetadata = null;
        }

        _logger.LogInformation("Updated images for article {ArticleId}: {DeletedCount} deleted, {AddedCount} added, {TotalCount} total",
            existingArticle.Id, imagesToDelete.Count, newImages.Count, allImages.Count);
    }
}