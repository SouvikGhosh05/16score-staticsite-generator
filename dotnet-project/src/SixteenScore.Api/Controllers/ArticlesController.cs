using Microsoft.AspNetCore.Mvc;
using SixteenScore.Api.DTOs;
using SixteenScore.Api.Models;
using SixteenScore.Api.Services;
using Microsoft.AspNetCore.Authorization; // For Authorize attribute
// using System.Security.Claims; // Uncomment for JWT claims
// using System.IdentityModel.Tokens.Jwt; // Uncomment for JWT standard claims

namespace SixteenScore.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
// [Authorize] // Uncomment to require JWT authentication for all endpoints
public class ArticlesController : ControllerBase
{
    private readonly IArticleService _articleService;
    private readonly IArticleDeletionService _deletionService;
    private readonly IImageUploadService _imageUploadService;
    private readonly ILogger<ArticlesController> _logger;

    public ArticlesController(
        IArticleService articleService,
        IArticleDeletionService deletionService,
        IImageUploadService imageUploadService,
        ILogger<ArticlesController> logger)
    {
        _articleService = articleService;
        _deletionService = deletionService;
        _imageUploadService = imageUploadService;
        _logger = logger;
    }

    /// <summary>
    /// Get all published articles
    /// </summary>
    [HttpGet]
    public async Task<ActionResult<List<ArticleListItemDto>>> GetPublishedArticles(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20)
    {
        try
        {
            var articles = await _articleService.GetPublishedArticlesAsync(page, pageSize);
            return Ok(articles);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting published articles");
            return StatusCode(500, "Internal server error");
        }
    }

    /// <summary>
    /// Get articles by category
    /// </summary>
    [HttpGet("category/{category}")]
    public async Task<ActionResult<List<ArticleListItemDto>>> GetByCategory(
        string category,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20)
    {
        try
        {
            var articles = await _articleService.GetByCategoryAsync(category, page, pageSize);
            return Ok(articles);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting articles by category {Category}", category);
            return StatusCode(500, "Internal server error");
        }
    }

    /// <summary>
    /// Get draft articles (admin only)
    /// </summary>
    [HttpGet("drafts")]
    // [Authorize(Roles = "Admin,Editor")] // Uncomment for role-based access
    public async Task<ActionResult<List<ArticleListItemDto>>> GetDraftArticles(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20)
    {
        try
        {
            var articles = await _articleService.GetDraftArticlesAsync(page, pageSize);
            return Ok(articles);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting draft articles");
            return StatusCode(500, "Internal server error");
        }
    }

    /// <summary>
    /// Get articles needing regeneration (admin only)
    /// </summary>
    [HttpGet("needs-regeneration")]
    // [Authorize(Roles = "Admin")] // Uncomment for admin-only access
    public async Task<ActionResult<List<ArticleListItemDto>>> GetArticlesNeedingRegeneration(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20)
    {
        try
        {
            var articles = await _articleService.GetArticlesNeedingRegenerationAsync(page, pageSize);
            return Ok(articles);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting articles needing regeneration");
            return StatusCode(500, "Internal server error");
        }
    }

    /// <summary>
    /// Get article by ID
    /// </summary>
    [HttpGet("{id}")]
    public async Task<ActionResult<ArticleResponseDto>> GetById(int id)
    {
        try
        {
            var article = await _articleService.GetByIdAsync(id);
            if (article == null)
            {
                return NotFound($"Article with ID {id} not found");
            }
            return Ok(article);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting article {ArticleId}", id);
            return StatusCode(500, "Internal server error");
        }
    }

    /// <summary>
    /// Get article by slug
    /// </summary>
    [HttpGet("slug/{slug}")]
    public async Task<ActionResult<ArticleResponseDto>> GetBySlug(string slug)
    {
        try
        {
            var article = await _articleService.GetBySlugAsync(slug);
            if (article == null)
            {
                return NotFound($"Article with slug '{slug}' not found");
            }
            return Ok(article);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting article by slug {Slug}", slug);
            return StatusCode(500, "Internal server error");
        }
    }

    /// <summary>
    /// Create new article
    /// </summary>
    [HttpPost]
    public async Task<ActionResult<ArticleResponseDto>> Create([FromForm] CreateArticleRequest request)
    {
        try
        {
            var userId = GetCurrentUserId(); // Implementation depends on your auth system
            var article = await _articleService.CreateAsync(request, userId);
            return CreatedAtAction(nameof(GetById), new { id = article.Id }, article);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(ex.Message);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error creating article");
            return StatusCode(500, "Internal server error");
        }
    }

    /// <summary>
    /// Update article
    /// </summary>
    [HttpPut("{id}")]
    public async Task<ActionResult<ArticleResponseDto>> Update(int id, [FromForm] UpdateArticleRequest request)
    {
        try
        {
            var userId = GetCurrentUserId();
            var article = await _articleService.UpdateAsync(id, request, userId);
            return Ok(article);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(ex.Message);
        }
        catch (InvalidOperationException ex) when (ex.Message.Contains("Version conflict"))
        {
            return Conflict(new { message = ex.Message, type = "version_conflict" });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error updating article {ArticleId}", id);
            return StatusCode(500, "Internal server error");
        }
    }

    /// <summary>
    /// Publish article (triggers Lambda for HTML generation)
    /// </summary>
    [HttpPost("{id}/publish")]
    public async Task<ActionResult<ArticleResponseDto>> Publish(int id, [FromBody] PublishArticleRequest request)
    {
        try
        {
            var userId = GetCurrentUserId();
            var article = await _articleService.PublishAsync(id, request, userId);
            return Ok(article);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(ex.Message);
        }
        catch (InvalidOperationException ex) when (ex.Message.Contains("Version conflict"))
        {
            return Conflict(new { message = ex.Message, type = "version_conflict" });
        }
        catch (InvalidOperationException ex) when (ex.Message.Contains("Publish partially succeeded"))
        {
            // Article is live but DB update failed - this is a partial success
            return StatusCode(207, new {
                message = ex.Message,
                type = "partial_success",
                success = true,
                note = "Content is live but status update failed. Try sync-status endpoint."
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error publishing article {ArticleId}", id);
            return StatusCode(500, new { message = "Internal server error", error = ex.Message });
        }
    }

    /// <summary>
    /// Unpublish article (removes from live site)
    /// </summary>
    [HttpPost("{id}/unpublish")]
    public async Task<ActionResult<ArticleResponseDto>> Unpublish(int id)
    {
        try
        {
            var userId = GetCurrentUserId();
            var article = await _articleService.UnpublishAsync(id, userId);
            return Ok(article);
        }
        catch (ArgumentException ex)
        {
            return BadRequest(ex.Message);
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(ex.Message);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error unpublishing article {ArticleId}", id);
            return StatusCode(500, "Internal server error");
        }
    }

    /// <summary>
    /// Delete article with image archival and static content cleanup
    /// </summary>
    [HttpDelete("{id}")]
    public async Task<IActionResult> Delete(int id, [FromBody] DeleteArticleRequest request)
    {
        try
        {
            var userId = GetCurrentUserId();
            var success = await _deletionService.DeleteArticleAsync(id, request, userId);
            if (!success)
            {
                return NotFound($"Article with ID {id} not found");
            }

            _logger.LogInformation("Article {ArticleId} deleted by {UserId} with image archival: {ArchiveImages}",
                id, userId, request.ArchiveImages);

            return NoContent();
        }
        catch (InvalidOperationException ex) when (ex.Message.Contains("Version conflict"))
        {
            return Conflict(new { message = ex.Message, type = "version_conflict" });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error deleting article {ArticleId}", id);
            return StatusCode(500, "Internal server error");
        }
    }


    /// <summary>
    /// Get deletion audit trail for an article
    /// </summary>
    [HttpGet("{id}/deletion-audit")]
    // [Authorize(Roles = "Admin")] // Uncomment for admin-only access
    public async Task<ActionResult<List<string>>> GetDeletionAudit(int id)
    {
        try
        {
            var auditTrail = await _deletionService.GetDeletionAuditTrailAsync(id);
            return Ok(new { articleId = id, auditTrail });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting deletion audit for article {ArticleId}", id);
            return StatusCode(500, "Internal server error");
        }
    }

    /// <summary>
    /// Get version information for article
    /// </summary>
    [HttpGet("{id}/version")]
    public async Task<ActionResult<ArticleResponseDto>> GetVersionInfo(int id)
    {
        try
        {
            var article = await _articleService.GetVersionInfoAsync(id);
            if (article == null)
            {
                return NotFound($"Article with ID {id} not found");
            }
            return Ok(article);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting version info for article {ArticleId}", id);
            return StatusCode(500, "Internal server error");
        }
    }

    /// <summary>
    /// Sync article status with generated content (Admin recovery action)
    /// Used when Lambda succeeded but status update failed
    /// </summary>
    [HttpPost("{id}/sync-status")]
    [Authorize(Roles = "Admin")]
    public async Task<ActionResult<ArticleResponseDto>> SyncArticleStatus(
        int id,
        [FromBody] SyncStatusRequest request)
    {
        try
        {
            var userId = GetCurrentUserId();

            // Verify that content actually exists in Lambda/S3
            var article = await _articleService.GetArticleAsync(id);
            if (article == null)
            {
                return NotFound($"Article {id} not found");
            }

            // Check if generation metadata indicates content is live
            if (article.GeneratedContentVersion != article.ContentVersion)
            {
                return BadRequest($"Generated content version ({article.GeneratedContentVersion}) doesn't match current version ({article.ContentVersion})");
            }

            // Force update status to match live content
            var result = await _articleService.ForceStatusUpdateAsync(id, ArticleStatus.Published, userId, request.Reason);

            _logger.LogWarning("Admin manually synced status for article {ArticleId} to published. Reason: {Reason}",
                id, request.Reason);

            return Ok(result);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error syncing article {ArticleId} status", id);
            return StatusCode(500, "Failed to sync article status");
        }
    }

    /// <summary>
    /// Generate static HTML for article (manual trigger)
    /// </summary>
    [HttpPost("{id}/generate-html")]
    public async Task<ActionResult<LambdaGenerationResponse>> GenerateStaticHtml(
        int id,
        [FromQuery] bool forceRegenerate = false)
    {
        try
        {
            var userId = GetCurrentUserId();
            var result = await _articleService.GenerateStaticHtmlAsync(id, userId, forceRegenerate);

            if (!result.Success)
            {
                return BadRequest(result);
            }

            return Ok(result);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error generating static HTML for article {ArticleId}", id);
            return StatusCode(500, "Internal server error");
        }
    }

    /// <summary>
    /// Regenerate static HTML for article
    /// </summary>
    [HttpPost("{id}/regenerate-html")]
    public async Task<ActionResult<LambdaGenerationResponse>> RegenerateStaticHtml(int id)
    {
        try
        {
            var userId = GetCurrentUserId();
            var result = await _articleService.RegenerateStaticHtmlAsync(id, userId);
            return Ok(result);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error regenerating static HTML for article {ArticleId}", id);
            return StatusCode(500, "Internal server error");
        }
    }

    /// <summary>
    /// Delete static HTML files for article
    /// </summary>
    [HttpDelete("{id}/static-html")]
    public async Task<ActionResult<LambdaGenerationResponse>> DeleteStaticHtml(int id)
    {
        try
        {
            var userId = GetCurrentUserId();
            var result = await _articleService.DeleteStaticHtmlAsync(id, userId);
            return Ok(result);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error deleting static HTML for article {ArticleId}", id);
            return StatusCode(500, "Internal server error");
        }
    }

    /// <summary>
    /// Bulk regenerate static HTML for multiple articles
    /// </summary>
    [HttpPost("bulk/regenerate-html")]
    // [Authorize(Roles = "Admin")] // Uncomment for admin-only access
    public async Task<ActionResult<List<LambdaGenerationResponse>>> BulkRegenerateStaticHtml(
        [FromBody] List<int> articleIds)
    {
        try
        {
            var userId = GetCurrentUserId();
            var results = await _articleService.BulkRegenerateAsync(articleIds, userId);
            return Ok(results);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error bulk regenerating static HTML");
            return StatusCode(500, "Internal server error");
        }
    }

    /// <summary>
    /// Bulk update article status
    /// </summary>
    [HttpPost("bulk/update-status")]
    // [Authorize(Roles = "Admin,Editor")] // Uncomment for role-based access
    public async Task<ActionResult<List<ArticleListItemDto>>> BulkUpdateStatus(
        [FromBody] BulkUpdateStatusRequest request)
    {
        try
        {
            var userId = GetCurrentUserId();
            var results = await _articleService.BulkUpdateStatusAsync(request.ArticleIds, request.Status, userId);
            return Ok(results);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error bulk updating article status");
            return StatusCode(500, "Internal server error");
        }
    }

    /// <summary>
    /// Validate article slug
    /// </summary>
    [HttpGet("validate-slug/{slug}")]
    public async Task<ActionResult<bool>> ValidateSlug(string slug, [FromQuery] int? excludeId = null)
    {
        try
        {
            var isValid = await _articleService.ValidateSlugAsync(slug, excludeId);
            return Ok(new { isValid, slug });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error validating slug {Slug}", slug);
            return StatusCode(500, "Internal server error");
        }
    }

    private string GetCurrentUserId()
    {
        // For localhost testing, use environment variables
        if (Environment.GetEnvironmentVariable("AUTH_DISABLED") == "true")
        {
            return Environment.GetEnvironmentVariable("DEFAULT_USER_ID") ?? "test-user";
        }

        // JWT Integration: Replace this with your actual JWT claims extraction
        // Examples of common JWT claim patterns:

        // Option 1: User ID from JWT claims
        // return User?.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? "system";

        // Option 2: Email from JWT claims
        // return User?.FindFirst(ClaimTypes.Email)?.Value ?? "system";

        // Option 3: Custom claim type
        // return User?.FindFirst("user_id")?.Value ?? "system";

        // Option 4: Sub claim (standard JWT)
        // return User?.FindFirst(JwtRegisteredClaimNames.Sub)?.Value ?? "system";

        // DEMO FALLBACK: Replace with your JWT implementation
        return User?.Identity?.Name ?? User?.FindFirst("sub")?.Value ?? "demo-user";
    }
}

public class BulkUpdateStatusRequest
{
    public List<int> ArticleIds { get; set; } = new();
    public ArticleStatus Status { get; set; }
}