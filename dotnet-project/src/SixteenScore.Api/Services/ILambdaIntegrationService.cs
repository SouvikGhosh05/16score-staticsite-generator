using SixteenScore.Api.DTOs;

namespace SixteenScore.Api.Services;

public interface ILambdaIntegrationService
{
    /// <summary>
    /// Triggers Lambda function to generate static HTML for the specified article
    /// </summary>
    Task<LambdaGenerationResponse> GenerateStaticHtmlAsync(int articleId, string userId, int? expectedVersion = null, bool forceOverride = false);

    /// <summary>
    /// Triggers Lambda function to regenerate static HTML (for republishing)
    /// </summary>
    Task<LambdaGenerationResponse> RegenerateStaticHtmlAsync(int articleId, string userId);

    /// <summary>
    /// Triggers Lambda function to delete static HTML files for the article
    /// </summary>
    Task<LambdaGenerationResponse> DeleteStaticHtmlAsync(int articleId, string userId);

    // Note: Version info and conflict checking is handled by .NET API, not Lambda
    // Lambda only generates/deletes HTML based on DynamoDB data

    /// <summary>
    /// Triggers bulk regeneration for multiple articles (for admin operations)
    /// </summary>
    Task<List<LambdaGenerationResponse>> BulkRegenerateAsync(List<int> articleIds, string userId);

    /// <summary>
    /// Health check to verify Lambda function is responding
    /// </summary>
    Task<bool> IsLambdaHealthyAsync();
}