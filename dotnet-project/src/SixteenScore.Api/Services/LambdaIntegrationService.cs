using SixteenScore.Api.Configuration;
using SixteenScore.Api.DTOs;
using Microsoft.Extensions.Options;
using System.Net.Http.Json;
using System.Text.Json;

namespace SixteenScore.Api.Services;

public class LambdaIntegrationService : ILambdaIntegrationService
{
    private readonly HttpClient _httpClient;
    private readonly LambdaConfig _config;
    private readonly ILogger<LambdaIntegrationService> _logger;

    public LambdaIntegrationService(
        HttpClient httpClient,
        IOptions<LambdaConfig> config,
        ILogger<LambdaIntegrationService> logger)
    {
        _httpClient = httpClient;
        _config = config.Value;
        _logger = logger;
    }

    public async Task<LambdaGenerationResponse> GenerateStaticHtmlAsync(int articleId, string userId, int? expectedVersion = null, bool forceOverride = false)
    {
        try
        {
            var request = new LambdaGenerationRequest
            {
                Action = "generate_static_html", // Fixed to match Lambda
                ArticleId = articleId,
                TriggerSource = "admin-panel",
                AdminUser = userId
            };

            _logger.LogInformation("Triggering Lambda generation for article {ArticleId} by user {UserId}", articleId, userId);

            var response = await _httpClient.PostAsJsonAsync($"{_config.BaseUrl}/generate", request);
            var result = await response.Content.ReadFromJsonAsync<LambdaGenerationResponse>();

            if (result == null)
            {
                throw new InvalidOperationException("Lambda returned null response");
            }

            if (!result.Success)
            {
                _logger.LogWarning("Lambda generation failed for article {ArticleId}: {Message}", articleId, result.Message);
            }
            else
            {
                _logger.LogInformation("Lambda generation successful for article {ArticleId}. URL: {Url}", articleId, result.Url);
            }

            return result;
        }
        catch (HttpRequestException ex)
        {
            _logger.LogError(ex, "HTTP error calling Lambda for article {ArticleId}", articleId);
            return new LambdaGenerationResponse
            {
                Success = false,
                Message = $"Failed to communicate with Lambda function: {ex.Message}"
            };
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error generating static HTML for article {ArticleId}", articleId);
            return new LambdaGenerationResponse
            {
                Success = false,
                Message = $"Unexpected error: {ex.Message}"
            };
        }
    }

    public async Task<LambdaGenerationResponse> RegenerateStaticHtmlAsync(int articleId, string userId)
    {
        try
        {
            var request = new LambdaGenerationRequest
            {
                Action = "generate_static_html", // Use same action as Lambda expects
                ArticleId = articleId,
                TriggerSource = "admin-panel",
                AdminUser = userId
            };

            _logger.LogInformation("Triggering Lambda regeneration for article {ArticleId} by user {UserId}", articleId, userId);

            var response = await _httpClient.PostAsJsonAsync($"{_config.BaseUrl}/generate", request);
            var result = await response.Content.ReadFromJsonAsync<LambdaGenerationResponse>();

            if (result == null)
            {
                throw new InvalidOperationException("Lambda returned null response");
            }

            _logger.LogInformation("Lambda regeneration completed for article {ArticleId}. Success: {Success}", articleId, result.Success);

            return result;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error regenerating static HTML for article {ArticleId}", articleId);
            return new LambdaGenerationResponse
            {
                Success = false,
                Message = $"Regeneration failed: {ex.Message}"
            };
        }
    }

    public async Task<LambdaGenerationResponse> DeleteStaticHtmlAsync(int articleId, string userId)
    {
        try
        {
            var request = new LambdaGenerationRequest
            {
                Action = "delete_static_html", // Fixed to match Lambda
                ArticleId = articleId,
                TriggerSource = "admin-panel",
                AdminUser = userId
            };

            _logger.LogInformation("Triggering Lambda deletion for article {ArticleId} by user {UserId}", articleId, userId);

            var response = await _httpClient.PostAsJsonAsync($"{_config.BaseUrl}/generate", request);
            var result = await response.Content.ReadFromJsonAsync<LambdaGenerationResponse>();

            if (result == null)
            {
                throw new InvalidOperationException("Lambda returned null response");
            }

            _logger.LogInformation("Lambda deletion completed for article {ArticleId}. Success: {Success}", articleId, result.Success);

            return result;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error deleting static HTML for article {ArticleId}", articleId);
            return new LambdaGenerationResponse
            {
                Success = false,
                Message = $"Deletion failed: {ex.Message}"
            };
        }
    }

    // Version info and conflict checking removed - handled by .NET API directly
    // Lambda only handles HTML generation and deletion

    public async Task<List<LambdaGenerationResponse>> BulkRegenerateAsync(List<int> articleIds, string userId)
    {
        var results = new List<LambdaGenerationResponse>();

        _logger.LogInformation("Starting bulk regeneration for {Count} articles by user {UserId}", articleIds.Count, userId);

        // Process articles in parallel (but with some throttling to avoid overwhelming Lambda)
        var semaphore = new SemaphoreSlim(5); // Max 5 concurrent requests
        var tasks = articleIds.Select(async articleId =>
        {
            await semaphore.WaitAsync();
            try
            {
                return await RegenerateStaticHtmlAsync(articleId, userId);
            }
            finally
            {
                semaphore.Release();
            }
        });

        results.AddRange(await Task.WhenAll(tasks));

        var successCount = results.Count(r => r.Success);
        _logger.LogInformation("Bulk regeneration completed. {SuccessCount}/{TotalCount} articles regenerated successfully",
            successCount, articleIds.Count);

        return results;
    }

    public async Task<bool> IsLambdaHealthyAsync()
    {
        try
        {
            // Use a simple test with a non-existent article to test Lambda connectivity
            var request = new LambdaGenerationRequest
            {
                Action = "generate_static_html",
                ArticleId = -1, // Non-existent ID for health check
                TriggerSource = "health-check",
                AdminUser = "system"
            };

            _logger.LogDebug("Performing Lambda health check");

            var response = await _httpClient.PostAsJsonAsync($"{_config.BaseUrl}/generate", request,
                cancellationToken: new CancellationTokenSource(TimeSpan.FromSeconds(10)).Token);

            // Lambda is healthy if it responds (even with an error about missing article)
            var isHealthy = response.IsSuccessStatusCode || response.StatusCode == System.Net.HttpStatusCode.BadRequest;
            _logger.LogDebug("Lambda health check result: {IsHealthy} (Status: {StatusCode})", isHealthy, response.StatusCode);

            return isHealthy;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Lambda health check failed");
            return false;
        }
    }
}