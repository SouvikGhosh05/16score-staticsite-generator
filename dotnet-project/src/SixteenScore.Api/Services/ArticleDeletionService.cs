using SixteenScore.Api.DTOs;
using SixteenScore.Api.Models;
using SixteenScore.Api.Repositories;
using AutoMapper;

namespace SixteenScore.Api.Services;

public interface IArticleDeletionService
{
    Task<bool> DeleteArticleAsync(int articleId, DeleteArticleRequest request, string deletedBy);
    Task<List<string>> GetDeletionAuditTrailAsync(int articleId);
}

public class ArticleDeletionService : IArticleDeletionService
{
    private readonly IArticleService _articleService;
    private readonly IArticleRepository _articleRepository;
    private readonly IS3ImageArchivalService _imageArchivalService;
    private readonly ILambdaIntegrationService _lambdaService;
    private readonly IMapper _mapper;
    private readonly ILogger<ArticleDeletionService> _logger;

    public ArticleDeletionService(
        IArticleService articleService,
        IArticleRepository articleRepository,
        IS3ImageArchivalService imageArchivalService,
        ILambdaIntegrationService lambdaService,
        IMapper mapper,
        ILogger<ArticleDeletionService> logger)
    {
        _articleService = articleService;
        _articleRepository = articleRepository;
        _imageArchivalService = imageArchivalService;
        _lambdaService = lambdaService;
        _mapper = mapper;
        _logger = logger;
    }

    /// <summary>
    /// Complete article deletion workflow with image archival and static page cleanup
    /// </summary>
    public async Task<bool> DeleteArticleAsync(int articleId, DeleteArticleRequest request, string deletedBy)
    {
        using var activity = _logger.BeginScope("Deleting article {ArticleId}", articleId);

        try
        {
            // 1. Get current article
            var article = await _articleService.GetArticleAsync(articleId);
            if (article == null)
            {
                _logger.LogWarning("Article {ArticleId} not found for deletion", articleId);
                return false;
            }

            // Check if already deleted
            if (article.Status == ArticleStatus.Deleted)
            {
                _logger.LogWarning("Article {ArticleId} is already deleted", articleId);
                return false;
            }

            // 2. Version check for optimistic locking
            if (article.ContentVersion != request.ExpectedVersion)
            {
                throw new InvalidOperationException(
                    $"Version conflict: Expected {request.ExpectedVersion}, but current version is {article.ContentVersion}");
            }

            _logger.LogInformation("Starting deletion for article: {Title} (ID: {ArticleId})",
                                  article.Title, articleId);

            // 3. Rename S3 images with _deleted-content suffix if requested and images exist
            bool imageArchivalSuccess = true;
            if (request.ArchiveImages && article.ImageMetadata != null)
            {
                _logger.LogInformation("Renaming {ImageCount} images with deletion suffix for article {ArticleId}",
                                      article.ImageMetadata.TotalImages, articleId);

                var imageMetadataDto = _mapper.Map<ArticleImageMetadataDto>(article.ImageMetadata);
                imageArchivalSuccess = await _imageArchivalService.ArchiveArticleImagesAsync(
                    articleId, imageMetadataDto);

                if (!imageArchivalSuccess)
                {
                    _logger.LogWarning("Some images could not be renamed for article {ArticleId}, continuing with deletion", articleId);
                }
            }

            // 4. Update article status in DynamoDB (mark as deleted with reason)
            var updatedArticle = await _articleRepository.UpdateForDeletionAsync(
                articleId,
                deletedBy,
                request.DeletionReason,
                request.ExpectedVersion);

            // 5. Trigger Lambda to delete static HTML page
            try
            {
                var lambdaResponse = await _lambdaService.DeleteStaticHtmlAsync(articleId, deletedBy);

                if (lambdaResponse.Success)
                {
                    _logger.LogInformation("Static HTML deleted successfully for article {ArticleId}: {Message}",
                                          articleId, lambdaResponse.Message);
                }
                else
                {
                    _logger.LogError("Lambda deletion failed for article {ArticleId}: {Message}",
                                    articleId, lambdaResponse.Message);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to trigger Lambda deletion for article {ArticleId}", articleId);
                // Don't fail the entire operation if Lambda fails
            }

            _logger.LogInformation("Article deletion completed for {ArticleId}. Images renamed: {ImageRenamed}, Image metadata cleared from DynamoDB",
                                  articleId, imageArchivalSuccess);

            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to delete article {ArticleId}", articleId);
            return false;
        }
    }


    /// <summary>
    /// Get deletion audit trail for an article
    /// </summary>
    public async Task<List<string>> GetDeletionAuditTrailAsync(int articleId)
    {
        var auditTrail = new List<string>();

        try
        {
            // Get article deletion info
            var article = await _articleService.GetArticleAsync(articleId);
            if (article?.DeletedAt.HasValue == true)
            {
                auditTrail.Add($"Article deleted at {article.DeletedAt.Value:yyyy-MM-dd HH:mm:ss} UTC by {article.DeletedBy}");
            }

            // Get archived image info
            var archivedImages = await _imageArchivalService.GetArchivedImageKeysAsync(articleId);
            if (archivedImages.Any())
            {
                auditTrail.Add($"Archived {archivedImages.Count} images:");
                auditTrail.AddRange(archivedImages.Select(key => $"  - {key}"));
            }

            return auditTrail;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to get deletion audit trail for article {ArticleId}", articleId);
            return new List<string> { "Error retrieving audit trail" };
        }
    }
}

// Additional DTOs needed
public class UpdateArticleStatusRequest
{
    public ArticleStatus Status { get; set; }
    public string? DeletedBy { get; set; }
    public DateTime? DeletedAt { get; set; }
    public string? DeletionReason { get; set; }
    public int ExpectedVersion { get; set; }
}