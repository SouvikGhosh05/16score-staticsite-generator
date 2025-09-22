using SixteenScore.Api.DTOs;
using SixteenScore.Api.Models;

namespace SixteenScore.Api.Services;

public interface IArticleService
{
    // CRUD Operations
    Task<ArticleResponseDto?> GetByIdAsync(int id);
    Task<ArticleResponseDto?> GetBySlugAsync(string slug);
    Task<List<ArticleListItemDto>> GetByCategoryAsync(string category, int page = 1, int pageSize = 20);
    Task<List<ArticleListItemDto>> GetPublishedArticlesAsync(int page = 1, int pageSize = 20);
    Task<List<ArticleListItemDto>> GetDraftArticlesAsync(int page = 1, int pageSize = 20);
    Task<List<ArticleListItemDto>> GetArticlesNeedingRegenerationAsync(int page = 1, int pageSize = 20);

    // Article Management
    Task<ArticleResponseDto> CreateAsync(CreateArticleRequest request, string userId);
    Task<ArticleResponseDto> UpdateAsync(int id, UpdateArticleRequest request, string userId);
    Task<ArticleResponseDto> PublishAsync(int id, PublishArticleRequest request, string userId);
    Task<ArticleResponseDto> UnpublishAsync(int id, string userId);
    Task<bool> DeleteAsync(int id, string userId);

    // Version Control
    Task<bool> HasVersionConflictAsync(int id, int expectedVersion);
    Task<ArticleResponseDto?> GetVersionInfoAsync(int id);

    // Internal methods for ArticleDeletionService
    Task<Article?> GetArticleAsync(int id);
    Task<ArticleResponseDto> UpdateArticleStatusAsync(int id, UpdateArticleStatusRequest request);
    Task<ArticleResponseDto> ForceStatusUpdateAsync(int id, ArticleStatus status, string userId, string reason);

    // Static HTML Management
    Task<LambdaGenerationResponse> GenerateStaticHtmlAsync(int id, string userId, bool forceRegenerate = false);
    Task<LambdaGenerationResponse> RegenerateStaticHtmlAsync(int id, string userId);
    Task<LambdaGenerationResponse> DeleteStaticHtmlAsync(int id, string userId);

    // Bulk Operations
    Task<List<LambdaGenerationResponse>> BulkRegenerateAsync(List<int> articleIds, string userId);
    Task<List<ArticleListItemDto>> BulkUpdateStatusAsync(List<int> articleIds, ArticleStatus status, string userId);

    // Validation
    Task<bool> ValidateSlugAsync(string slug, int? excludeId = null);
    Task<List<string>> ValidateArticleAsync(CreateArticleRequest request);
    Task<List<string>> ValidateArticleUpdateAsync(int id, UpdateArticleRequest request);
}