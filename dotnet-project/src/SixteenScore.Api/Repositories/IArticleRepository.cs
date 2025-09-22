using SixteenScore.Api.Models;

namespace SixteenScore.Api.Repositories;

public interface IArticleRepository
{
    // CRUD Operations
    Task<Article?> GetByIdAsync(int id);
    Task<Article?> GetBySlugAsync(string slug);
    Task<List<Article>> GetByCategoryAsync(string category, int limit = 20, DateTime? lastEvaluatedKey = null);
    Task<List<Article>> GetPublishedArticlesAsync(int limit = 20, DateTime? lastEvaluatedKey = null);
    Task<List<Article>> GetDraftArticlesAsync(int limit = 20, DateTime? lastEvaluatedKey = null);
    Task<List<Article>> GetArticlesNeedingRegenerationAsync(int limit = 20);

    // Version Control
    Task<Article> CreateAsync(Article article, string userId);
    Task<Article> UpdateAsync(Article article, string userId, int expectedVersion);
    Task<Article> UpdateStatusAsync(int articleId, ArticleStatus status, string userId, int expectedVersion);
    Task<Article> UpdateForDeletionAsync(int articleId, string deletedBy, string? deletionReason, int expectedVersion);
    Task<Article> UpdateGenerationMetadataAsync(int articleId, int generatedVersion, string? liveUrl, DateTime? lastGenerated);

    // Atomic operations for publish flow
    Task<Article> AtomicPublishAsync(int articleId, string userId, int expectedVersion);

    // Image Management
    Task<Article> AddImageAsync(int articleId, ArticleImage image, string userId);
    Task<Article> RemoveImageAsync(int articleId, string imageId, string userId);
    Task<Article> ReplaceImageAsync(int articleId, string imageId, ArticleImage newImage, string userId);
    Task<Article> SetFeaturedImageAsync(int articleId, string imageId, string userId);

    // Advanced Queries
    Task<bool> ExistsAsync(int id);
    Task<bool> SlugExistsAsync(string slug, int? excludeId = null);
    Task<List<Article>> SearchAsync(string query, string? category = null, int limit = 20);

    // Version Conflict Detection
    Task<bool> HasVersionConflictAsync(int articleId, int expectedVersion);
    Task<Article?> GetVersionInfoAsync(int articleId);
}