using Amazon.DynamoDBv2;
using Amazon.DynamoDBv2.DocumentModel;
using Amazon.DynamoDBv2.Model;
using SixteenScore.Api.Configuration;
using SixteenScore.Api.Models;
using Microsoft.Extensions.Options;
using System.Text.Json;

namespace SixteenScore.Api.Repositories;

public class DynamoDbArticleRepository : IArticleRepository
{
    private readonly IAmazonDynamoDB _dynamoDb;
    private readonly DynamoDbConfig _config;
    private readonly ILogger<DynamoDbArticleRepository> _logger;

    public DynamoDbArticleRepository(
        IAmazonDynamoDB dynamoDb,
        IOptions<DynamoDbConfig> config,
        ILogger<DynamoDbArticleRepository> logger)
    {
        _dynamoDb = dynamoDb;
        _config = config.Value;
        _logger = logger;
    }

    public async Task<Article?> GetByIdAsync(int id)
    {
        try
        {
            var request = new GetItemRequest
            {
                TableName = _config.TableName,
                Key = new Dictionary<string, AttributeValue>
                {
                    { "id", new AttributeValue { N = id.ToString() } }
                }
            };

            var response = await _dynamoDb.GetItemAsync(request);
            return response.Item.Count > 0 ? MapFromDynamoDb(response.Item) : null;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting article by ID {ArticleId}", id);
            throw;
        }
    }

    public async Task<Article?> GetBySlugAsync(string slug)
    {
        try
        {
            var request = new ScanRequest
            {
                TableName = _config.TableName,
                FilterExpression = "slug = :slug",
                ExpressionAttributeValues = new Dictionary<string, AttributeValue>
                {
                    { ":slug", new AttributeValue { S = slug } }
                },
                Limit = 1
            };

            var response = await _dynamoDb.ScanAsync(request);
            return response.Items.FirstOrDefault() != null ? MapFromDynamoDb(response.Items.First()) : null;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting article by slug {Slug}", slug);
            throw;
        }
    }

    public async Task<List<Article>> GetByCategoryAsync(string category, int limit = 20, DateTime? lastEvaluatedKey = null)
    {
        try
        {
            var request = new QueryRequest
            {
                TableName = _config.TableName,
                IndexName = "CategoryUpdatedIndex",
                KeyConditionExpression = "category = :category",
                ExpressionAttributeValues = new Dictionary<string, AttributeValue>
                {
                    { ":category", new AttributeValue { S = category } }
                },
                Limit = limit,
                ScanIndexForward = false // Most recent first
            };

            if (lastEvaluatedKey.HasValue)
            {
                request.ExclusiveStartKey = new Dictionary<string, AttributeValue>
                {
                    { "category", new AttributeValue { S = category } },
                    { "updatedAt", new AttributeValue { S = lastEvaluatedKey.Value.ToString("O") } }
                };
            }

            var response = await _dynamoDb.QueryAsync(request);
            return response.Items.Select(MapFromDynamoDb).ToList();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting articles by category {Category}", category);
            throw;
        }
    }

    public async Task<List<Article>> GetPublishedArticlesAsync(int limit = 20, DateTime? lastEvaluatedKey = null)
    {
        try
        {
            var request = new ScanRequest
            {
                TableName = _config.TableName,
                FilterExpression = "#status = :status",
                ExpressionAttributeNames = new Dictionary<string, string>
                {
                    { "#status", "status" }
                },
                ExpressionAttributeValues = new Dictionary<string, AttributeValue>
                {
                    { ":status", new AttributeValue { S = ArticleStatus.Published.ToString().ToLowerInvariant() } }
                },
                Limit = limit
            };

            var response = await _dynamoDb.ScanAsync(request);
            return response.Items.Select(MapFromDynamoDb).OrderByDescending(a => a.PublishedAt).ToList();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting published articles");
            throw;
        }
    }

    public async Task<List<Article>> GetDraftArticlesAsync(int limit = 20, DateTime? lastEvaluatedKey = null)
    {
        try
        {
            var request = new ScanRequest
            {
                TableName = _config.TableName,
                FilterExpression = "#status = :status",
                ExpressionAttributeNames = new Dictionary<string, string>
                {
                    { "#status", "status" }
                },
                ExpressionAttributeValues = new Dictionary<string, AttributeValue>
                {
                    { ":status", new AttributeValue { S = ArticleStatus.Draft.ToString().ToLowerInvariant() } }
                },
                Limit = limit
            };

            var response = await _dynamoDb.ScanAsync(request);
            return response.Items.Select(MapFromDynamoDb).OrderByDescending(a => a.UpdatedAt).ToList();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting draft articles");
            throw;
        }
    }

    public async Task<List<Article>> GetArticlesNeedingRegenerationAsync(int limit = 20)
    {
        try
        {
            var request = new ScanRequest
            {
                TableName = _config.TableName,
                FilterExpression = "#status = :status AND (attribute_not_exists(generatedContentVersion) OR contentVersion > generatedContentVersion)",
                ExpressionAttributeNames = new Dictionary<string, string>
                {
                    { "#status", "status" }
                },
                ExpressionAttributeValues = new Dictionary<string, AttributeValue>
                {
                    { ":status", new AttributeValue { S = ArticleStatus.Published.ToString().ToLowerInvariant() } }
                },
                Limit = limit
            };

            var response = await _dynamoDb.ScanAsync(request);
            return response.Items.Select(MapFromDynamoDb).ToList();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting articles needing regeneration");
            throw;
        }
    }

    public async Task<Article> CreateAsync(Article article, string userId)
    {
        try
        {
            // Get Indian timezone with safe fallback
            var indianTimeZone = GetIndianTimeZone();
            var indianTime = TimeZoneInfo.ConvertTime(DateTime.UtcNow, indianTimeZone);

            article.ContentVersion = 1;
            article.CreatedAt = indianTime;
            article.UpdatedAt = indianTime;
            article.CreatedBy = userId;
            article.LastEditedBy = userId;

            var item = MapToDynamoDb(article);

            var request = new PutItemRequest
            {
                TableName = _config.TableName,
                Item = item,
                ConditionExpression = "attribute_not_exists(id)" // Ensure no duplicate IDs
            };

            await _dynamoDb.PutItemAsync(request);
            _logger.LogInformation("Created article {ArticleId} by user {UserId}", article.Id, userId);

            return article;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error creating article {ArticleId}", article.Id);
            throw;
        }
    }

    public async Task<Article> UpdateAsync(Article article, string userId, int expectedVersion)
    {
        try
        {
            // First, get the current article to check if it's being resurrected from deleted status
            var currentArticle = await GetByIdAsync(article.Id);
            if (currentArticle == null)
            {
                throw new InvalidOperationException($"Article {article.Id} not found");
            }

            bool isResurrection = currentArticle.Status == ArticleStatus.Deleted && article.Status == ArticleStatus.Draft;

            // Increment version and update metadata
            article.ContentVersion = expectedVersion + 1;
            article.UpdatedAt = TimeZoneInfo.ConvertTime(DateTime.UtcNow, GetIndianTimeZone());
            article.LastEditedBy = userId;

            if (isResurrection)
            {
                // Use UPDATE expression to properly remove deletion metadata fields
                var updateExpression = "SET #status = :status, contentVersion = :newVersion, updatedAt = :updatedAt, lastEditedBy = :userId";
                var removeExpression = "REMOVE deletedAt, deletedBy, deletionReason";

                // Add all the fields we're updating
                var expressionAttributeValues = new Dictionary<string, AttributeValue>
                {
                    { ":status", new AttributeValue { S = article.Status.ToString().ToLowerInvariant() } },
                    { ":newVersion", new AttributeValue { N = article.ContentVersion.ToString() } },
                    { ":updatedAt", new AttributeValue { S = article.UpdatedAt.ToString("O") } },
                    { ":userId", new AttributeValue { S = userId } },
                    { ":expectedVersion", new AttributeValue { N = expectedVersion.ToString() } }
                };

                var expressionAttributeNames = new Dictionary<string, string>
                {
                    { "#status", "status" }
                };

                // Add other fields that might have been updated
                if (!string.IsNullOrEmpty(article.Title))
                {
                    updateExpression += ", title = :title";
                    expressionAttributeValues[":title"] = new AttributeValue { S = article.Title };
                }

                if (!string.IsNullOrEmpty(article.Category))
                {
                    updateExpression += ", category = :category";
                    expressionAttributeValues[":category"] = new AttributeValue { S = article.Category };
                }

                if (!string.IsNullOrEmpty(article.Excerpt))
                {
                    updateExpression += ", excerpt = :excerpt";
                    expressionAttributeValues[":excerpt"] = new AttributeValue { S = article.Excerpt };
                }

                if (article.Content != null)
                {
                    updateExpression += ", content = :content";
                    expressionAttributeValues[":content"] = new AttributeValue { S = JsonSerializer.Serialize(article.Content) };
                }

                if (article.Keywords != null && article.Keywords.Any())
                {
                    updateExpression += ", keywords = :keywords";
                    expressionAttributeValues[":keywords"] = new AttributeValue { SS = article.Keywords };
                }

                if (!string.IsNullOrEmpty(article.MetaTitle))
                {
                    updateExpression += ", metaTitle = :metaTitle";
                    expressionAttributeValues[":metaTitle"] = new AttributeValue { S = article.MetaTitle };
                }

                if (!string.IsNullOrEmpty(article.MetaDescription))
                {
                    updateExpression += ", metaDescription = :metaDescription";
                    expressionAttributeValues[":metaDescription"] = new AttributeValue { S = article.MetaDescription };
                }

                var updateRequest = new UpdateItemRequest
                {
                    TableName = _config.TableName,
                    Key = new Dictionary<string, AttributeValue>
                    {
                        { "id", new AttributeValue { N = article.Id.ToString() } }
                    },
                    UpdateExpression = $"{updateExpression} {removeExpression}",
                    ConditionExpression = "contentVersion = :expectedVersion",
                    ExpressionAttributeValues = expressionAttributeValues,
                    ExpressionAttributeNames = expressionAttributeNames,
                    ReturnValues = ReturnValue.ALL_NEW
                };

                var response = await _dynamoDb.UpdateItemAsync(updateRequest);
                _logger.LogInformation("Resurrected article {ArticleId} from Deleted to Draft, cleared deletion metadata, version {ExpectedVersion} to {NewVersion} by user {UserId}",
                    article.Id, expectedVersion, article.ContentVersion, userId);

                return MapFromDynamoDb(response.Attributes);
            }
            else
            {
                // Normal update using PutItem for non-resurrection cases
                var item = MapToDynamoDb(article);

                var request = new PutItemRequest
                {
                    TableName = _config.TableName,
                    Item = item,
                    ConditionExpression = "contentVersion = :expectedVersion",
                    ExpressionAttributeValues = new Dictionary<string, AttributeValue>
                    {
                        { ":expectedVersion", new AttributeValue { N = expectedVersion.ToString() } }
                    }
                };

                await _dynamoDb.PutItemAsync(request);
                _logger.LogInformation("Updated article {ArticleId} from version {ExpectedVersion} to {NewVersion} by user {UserId}",
                    article.Id, expectedVersion, article.ContentVersion, userId);

                return article;
            }
        }
        catch (ConditionalCheckFailedException)
        {
            _logger.LogWarning("Version conflict detected for article {ArticleId}. Expected version {ExpectedVersion}",
                article.Id, expectedVersion);
            throw new InvalidOperationException($"Version conflict: Article has been modified by another user. Expected version {expectedVersion}");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error updating article {ArticleId}", article.Id);
            throw;
        }
    }

    public async Task<Article> UpdateStatusAsync(int articleId, ArticleStatus status, string userId, int expectedVersion)
    {
        try
        {
            var updateExpression = "SET #status = :status, contentVersion = contentVersion + :increment, updatedAt = :updatedAt, lastEditedBy = :userId";
            var expressionAttributeValues = new Dictionary<string, AttributeValue>
            {
                { ":status", new AttributeValue { S = status.ToString().ToLowerInvariant() } },
                { ":increment", new AttributeValue { N = "1" } },
                { ":updatedAt", new AttributeValue { S = TimeZoneInfo.ConvertTime(DateTime.UtcNow, GetIndianTimeZone()).ToString("O") } },
                { ":userId", new AttributeValue { S = userId } },
                { ":expectedVersion", new AttributeValue { N = expectedVersion.ToString() } }
            };

            var expressionAttributeNames = new Dictionary<string, string>
            {
                { "#status", "status" }
            };

            if (status == ArticleStatus.Published)
            {
                updateExpression += ", publishedAt = :publishedAt, publishedContentVersion = contentVersion, publishedBy = :publishedBy";
                expressionAttributeValues[":publishedAt"] = new AttributeValue { S = TimeZoneInfo.ConvertTime(DateTime.UtcNow, GetIndianTimeZone()).ToString("O") };
                expressionAttributeValues[":publishedBy"] = new AttributeValue { S = userId };
            }
            else if (status == ArticleStatus.Deleted)
            {
                updateExpression += ", deletedAt = :deletedAt, deletedBy = :deletedBy";
                expressionAttributeValues[":deletedAt"] = new AttributeValue { S = TimeZoneInfo.ConvertTime(DateTime.UtcNow, GetIndianTimeZone()).ToString("O") };
                expressionAttributeValues[":deletedBy"] = new AttributeValue { S = userId };
            }

            var request = new UpdateItemRequest
            {
                TableName = _config.TableName,
                Key = new Dictionary<string, AttributeValue>
                {
                    { "id", new AttributeValue { N = articleId.ToString() } }
                },
                UpdateExpression = updateExpression,
                ConditionExpression = "contentVersion = :expectedVersion",
                ExpressionAttributeValues = expressionAttributeValues,
                ExpressionAttributeNames = expressionAttributeNames,
                ReturnValues = ReturnValue.ALL_NEW
            };

            var response = await _dynamoDb.UpdateItemAsync(request);
            _logger.LogInformation("Updated article {ArticleId} status to {Status} by user {UserId}",
                articleId, status, userId);

            return MapFromDynamoDb(response.Attributes);
        }
        catch (ConditionalCheckFailedException)
        {
            _logger.LogWarning("Version conflict detected for article {ArticleId} status update. Expected version {ExpectedVersion}",
                articleId, expectedVersion);
            throw new InvalidOperationException($"Version conflict: Article has been modified by another user. Expected version {expectedVersion}");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error updating article {ArticleId} status", articleId);
            throw;
        }
    }

    public async Task<Article> UpdateForDeletionAsync(int articleId, string deletedBy, string? deletionReason, int expectedVersion)
    {
        try
        {
            var updateExpression = "SET #status = :status, contentVersion = contentVersion + :increment, updatedAt = :updatedAt, " +
                                   "deletedAt = :deletedAt, deletedBy = :deletedBy, lastEditedBy = :deletedBy";

            var expressionAttributeValues = new Dictionary<string, AttributeValue>
            {
                { ":status", new AttributeValue { S = ArticleStatus.Deleted.ToString() } },
                { ":increment", new AttributeValue { N = "1" } },
                { ":updatedAt", new AttributeValue { S = TimeZoneInfo.ConvertTime(DateTime.UtcNow, GetIndianTimeZone()).ToString("O") } },
                { ":deletedAt", new AttributeValue { S = TimeZoneInfo.ConvertTime(DateTime.UtcNow, GetIndianTimeZone()).ToString("O") } },
                { ":deletedBy", new AttributeValue { S = deletedBy } },
                { ":expectedVersion", new AttributeValue { N = expectedVersion.ToString() } }
            };

            var expressionAttributeNames = new Dictionary<string, string>
            {
                { "#status", "status" }
            };

            // Add deletion reason if provided
            if (!string.IsNullOrEmpty(deletionReason))
            {
                updateExpression += ", deletionReason = :deletionReason";
                expressionAttributeValues[":deletionReason"] = new AttributeValue { S = deletionReason };
            }

            // Clear image metadata and featured image on deletion to prevent broken CDN links
            updateExpression += " REMOVE imageMetadata, featuredImageId";

            var request = new UpdateItemRequest
            {
                TableName = _config.TableName,
                Key = new Dictionary<string, AttributeValue>
                {
                    { "id", new AttributeValue { N = articleId.ToString() } }
                },
                UpdateExpression = updateExpression,
                ConditionExpression = "contentVersion = :expectedVersion",
                ExpressionAttributeValues = expressionAttributeValues,
                ExpressionAttributeNames = expressionAttributeNames,
                ReturnValues = ReturnValue.ALL_NEW
            };

            var response = await _dynamoDb.UpdateItemAsync(request);
            _logger.LogInformation("Updated article {ArticleId} for deletion by user {UserId} with reason: {Reason}",
                articleId, deletedBy, deletionReason ?? "No reason provided");

            return MapFromDynamoDb(response.Attributes);
        }
        catch (ConditionalCheckFailedException)
        {
            _logger.LogWarning("Version conflict detected for article {ArticleId} deletion. Expected version {ExpectedVersion}",
                articleId, expectedVersion);
            throw new InvalidOperationException($"Version conflict: Article has been modified by another user. Expected version {expectedVersion}");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error updating article {ArticleId} for deletion", articleId);
            throw;
        }
    }

    public async Task<Article> UpdateGenerationMetadataAsync(int articleId, int generatedVersion, string? liveUrl, DateTime? lastGenerated)
    {
        try
        {
            var updateExpression = "SET generatedContentVersion = :generatedVersion";
            var expressionAttributeValues = new Dictionary<string, AttributeValue>
            {
                { ":generatedVersion", new AttributeValue { N = generatedVersion.ToString() } }
            };

            if (!string.IsNullOrEmpty(liveUrl))
            {
                updateExpression += ", liveUrl = :liveUrl";
                expressionAttributeValues[":liveUrl"] = new AttributeValue { S = liveUrl };
            }

            if (lastGenerated.HasValue)
            {
                updateExpression += ", lastGenerated = :lastGenerated";
                expressionAttributeValues[":lastGenerated"] = new AttributeValue { S = lastGenerated.Value.ToString("O") };
            }

            var request = new UpdateItemRequest
            {
                TableName = _config.TableName,
                Key = new Dictionary<string, AttributeValue>
                {
                    { "id", new AttributeValue { N = articleId.ToString() } }
                },
                UpdateExpression = updateExpression,
                ExpressionAttributeValues = expressionAttributeValues,
                ReturnValues = ReturnValue.ALL_NEW
            };

            var response = await _dynamoDb.UpdateItemAsync(request);
            _logger.LogInformation("Updated generation metadata for article {ArticleId} to version {GeneratedVersion}",
                articleId, generatedVersion);

            return MapFromDynamoDb(response.Attributes);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error updating generation metadata for article {ArticleId}", articleId);
            throw;
        }
    }

    public async Task<Article> AddImageAsync(int articleId, ArticleImage image, string userId)
    {
        try
        {
            var article = await GetByIdAsync(articleId);
            if (article == null)
            {
                throw new ArgumentException($"Article with ID {articleId} not found");
            }

            // Initialize image metadata if needed
            article.ImageMetadata ??= new ArticleImageMetadata();

            // Check max images limit
            if (article.ImageMetadata.TotalImages >= 5)
            {
                throw new InvalidOperationException("Maximum 5 images allowed per article");
            }

            // Add the new image
            article.ImageMetadata.Images.Add(image);
            article.ImageMetadata.TotalImages = article.ImageMetadata.Images.Count;

            // Update article with new image
            var updateRequest = new UpdateItemRequest
            {
                TableName = _config.TableName,
                Key = new Dictionary<string, AttributeValue>
                {
                    { "id", new AttributeValue { N = articleId.ToString() } }
                },
                UpdateExpression = "SET imageMetadata = :imageMetadata, lastEditedBy = :userId, updatedAt = :now, contentVersion = contentVersion + :inc",
                ExpressionAttributeValues = new Dictionary<string, AttributeValue>
                {
                    [":imageMetadata"] = MapImageMetadataToDynamoDb(article.ImageMetadata),
                    [":userId"] = new AttributeValue { S = userId },
                    [":now"] = new AttributeValue { S = TimeZoneInfo.ConvertTime(DateTime.UtcNow, GetIndianTimeZone()).ToString("O") },
                    [":inc"] = new AttributeValue { N = "1" }
                },
                ReturnValues = ReturnValue.ALL_NEW
            };

            var response = await _dynamoDb.UpdateItemAsync(updateRequest);
            return MapFromDynamoDb(response.Attributes);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error adding image to article {ArticleId}", articleId);
            throw;
        }
    }

    public async Task<Article> RemoveImageAsync(int articleId, string imageId, string userId)
    {
        try
        {
            var article = await GetByIdAsync(articleId);
            if (article == null)
            {
                throw new ArgumentException($"Article with ID {articleId} not found");
            }

            if (article.ImageMetadata == null || !article.ImageMetadata.Images.Any(i => i.Id == imageId))
            {
                throw new ArgumentException($"Image with ID {imageId} not found in article {articleId}");
            }

            // Remove the image
            article.ImageMetadata.Images.RemoveAll(i => i.Id == imageId);
            article.ImageMetadata.TotalImages = article.ImageMetadata.Images.Count;

            // Clear featured image if it was the removed one
            var clearFeatured = article.FeaturedImageId == imageId;

            // Update article
            var updateRequest = new UpdateItemRequest
            {
                TableName = _config.TableName,
                Key = new Dictionary<string, AttributeValue>
                {
                    { "id", new AttributeValue { N = articleId.ToString() } }
                },
                UpdateExpression = clearFeatured
                    ? "SET imageMetadata = :imageMetadata, lastEditedBy = :userId, updatedAt = :now, contentVersion = contentVersion + :inc REMOVE featuredImageId"
                    : "SET imageMetadata = :imageMetadata, lastEditedBy = :userId, updatedAt = :now, contentVersion = contentVersion + :inc",
                ExpressionAttributeValues = new Dictionary<string, AttributeValue>
                {
                    [":imageMetadata"] = article.ImageMetadata.TotalImages > 0
                        ? MapImageMetadataToDynamoDb(article.ImageMetadata)
                        : new AttributeValue { NULL = true },
                    [":userId"] = new AttributeValue { S = userId },
                    [":now"] = new AttributeValue { S = TimeZoneInfo.ConvertTime(DateTime.UtcNow, GetIndianTimeZone()).ToString("O") },
                    [":inc"] = new AttributeValue { N = "1" }
                },
                ReturnValues = ReturnValue.ALL_NEW
            };

            var response = await _dynamoDb.UpdateItemAsync(updateRequest);
            return MapFromDynamoDb(response.Attributes);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error removing image from article {ArticleId}", articleId);
            throw;
        }
    }

    public async Task<Article> ReplaceImageAsync(int articleId, string imageId, ArticleImage newImage, string userId)
    {
        try
        {
            var article = await GetByIdAsync(articleId);
            if (article == null)
            {
                throw new ArgumentException($"Article with ID {articleId} not found");
            }

            if (article.ImageMetadata == null || !article.ImageMetadata.Images.Any(i => i.Id == imageId))
            {
                throw new ArgumentException($"Image with ID {imageId} not found in article {articleId}");
            }

            // Find the index of the image to replace
            var imageIndex = article.ImageMetadata.Images.FindIndex(i => i.Id == imageId);

            // Preserve the original ID to maintain references
            newImage.Id = imageId;

            // Replace at the same position
            article.ImageMetadata.Images[imageIndex] = newImage;

            // Update article with replaced image
            var updateRequest = new UpdateItemRequest
            {
                TableName = _config.TableName,
                Key = new Dictionary<string, AttributeValue>
                {
                    { "id", new AttributeValue { N = articleId.ToString() } }
                },
                UpdateExpression = "SET imageMetadata = :imageMetadata, lastEditedBy = :userId, updatedAt = :now, contentVersion = contentVersion + :inc",
                ExpressionAttributeValues = new Dictionary<string, AttributeValue>
                {
                    [":imageMetadata"] = MapImageMetadataToDynamoDb(article.ImageMetadata),
                    [":userId"] = new AttributeValue { S = userId },
                    [":now"] = new AttributeValue { S = TimeZoneInfo.ConvertTime(DateTime.UtcNow, GetIndianTimeZone()).ToString("O") },
                    [":inc"] = new AttributeValue { N = "1" }
                },
                ReturnValues = ReturnValue.ALL_NEW
            };

            var response = await _dynamoDb.UpdateItemAsync(updateRequest);

            _logger.LogInformation("Replaced image {ImageId} in article {ArticleId}, maintaining stable ID", imageId, articleId);

            return MapFromDynamoDb(response.Attributes);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error replacing image in article {ArticleId}", articleId);
            throw;
        }
    }

    public async Task<Article> SetFeaturedImageAsync(int articleId, string imageId, string userId)
    {
        try
        {
            var article = await GetByIdAsync(articleId);
            if (article == null)
            {
                throw new ArgumentException($"Article with ID {articleId} not found");
            }

            // Verify image exists in article
            if (article.ImageMetadata == null || !article.ImageMetadata.Images.Any(i => i.Id == imageId))
            {
                throw new ArgumentException($"Image with ID {imageId} not found in article {articleId}");
            }

            // Update featured image
            var updateRequest = new UpdateItemRequest
            {
                TableName = _config.TableName,
                Key = new Dictionary<string, AttributeValue>
                {
                    { "id", new AttributeValue { N = articleId.ToString() } }
                },
                UpdateExpression = "SET featuredImageId = :imageId, lastEditedBy = :userId, updatedAt = :now, contentVersion = contentVersion + :inc",
                ExpressionAttributeValues = new Dictionary<string, AttributeValue>
                {
                    [":imageId"] = new AttributeValue { S = imageId },
                    [":userId"] = new AttributeValue { S = userId },
                    [":now"] = new AttributeValue { S = TimeZoneInfo.ConvertTime(DateTime.UtcNow, GetIndianTimeZone()).ToString("O") },
                    [":inc"] = new AttributeValue { N = "1" }
                },
                ReturnValues = ReturnValue.ALL_NEW
            };

            var response = await _dynamoDb.UpdateItemAsync(updateRequest);
            return MapFromDynamoDb(response.Attributes);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error setting featured image for article {ArticleId}", articleId);
            throw;
        }
    }

    public async Task<bool> ExistsAsync(int id)
    {
        try
        {
            var article = await GetByIdAsync(id);
            return article != null;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error checking if article {ArticleId} exists", id);
            throw;
        }
    }

    public async Task<bool> SlugExistsAsync(string slug, int? excludeId = null)
    {
        try
        {
            var article = await GetBySlugAsync(slug);
            return article != null && (excludeId == null || article.Id != excludeId);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error checking if slug {Slug} exists", slug);
            throw;
        }
    }

    public Task<List<Article>> SearchAsync(string query, string? category = null, int limit = 20)
    {
        // Implementation for search functionality
        // This would typically use DynamoDB's scan with filters or integrate with Amazon CloudSearch/Elasticsearch
        throw new NotImplementedException("Search functionality to be implemented based on requirements");
    }

    public async Task<bool> HasVersionConflictAsync(int articleId, int expectedVersion)
    {
        try
        {
            var article = await GetVersionInfoAsync(articleId);
            return article != null && article.ContentVersion != expectedVersion;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error checking version conflict for article {ArticleId}", articleId);
            throw;
        }
    }

    public async Task<Article?> GetVersionInfoAsync(int articleId)
    {
        try
        {
            var request = new GetItemRequest
            {
                TableName = _config.TableName,
                Key = new Dictionary<string, AttributeValue>
                {
                    { "id", new AttributeValue { N = articleId.ToString() } }
                },
                ProjectionExpression = "id, contentVersion, generatedContentVersion, #status, lastEditedBy, updatedAt",
                ExpressionAttributeNames = new Dictionary<string, string>
                {
                    { "#status", "status" }
                }
            };

            var response = await _dynamoDb.GetItemAsync(request);
            return response.Item.Count > 0 ? MapVersionInfoFromDynamoDb(response.Item) : null;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error getting version info for article {ArticleId}", articleId);
            throw;
        }
    }

    private Dictionary<string, AttributeValue> MapToDynamoDb(Article article)
    {
        var item = new Dictionary<string, AttributeValue>
        {
            { "id", new AttributeValue { N = article.Id.ToString() } },
            { "title", new AttributeValue { S = article.Title } },
            { "slug", new AttributeValue { S = article.Slug } },
            { "category", new AttributeValue { S = article.Category } },
            { "content", new AttributeValue { S = JsonSerializer.Serialize(article.Content) } },
            { "status", new AttributeValue { S = article.Status.ToString().ToLowerInvariant() } },
            { "contentVersion", new AttributeValue { N = article.ContentVersion.ToString() } },
            { "createdAt", new AttributeValue { S = article.CreatedAt.ToString("O") } },
            { "updatedAt", new AttributeValue { S = article.UpdatedAt.ToString("O") } }
        };

        if (!string.IsNullOrEmpty(article.Excerpt))
            item["excerpt"] = new AttributeValue { S = article.Excerpt };

        if (article.GeneratedContentVersion.HasValue)
            item["generatedContentVersion"] = new AttributeValue { N = article.GeneratedContentVersion.ToString() };

        if (article.ImageMetadata != null)
            item["imageMetadata"] = MapImageMetadataToDynamoDb(article.ImageMetadata);

        if (!string.IsNullOrEmpty(article.FeaturedImageId))
            item["featuredImageId"] = new AttributeValue { S = article.FeaturedImageId };

        if (article.PublishedAt.HasValue)
            item["publishedAt"] = new AttributeValue { S = article.PublishedAt.Value.ToString("O") };

        if (!string.IsNullOrEmpty(article.MetaTitle))
            item["metaTitle"] = new AttributeValue { S = article.MetaTitle };

        if (!string.IsNullOrEmpty(article.MetaDescription))
            item["metaDescription"] = new AttributeValue { S = article.MetaDescription };

        if (article.Keywords.Any())
            item["keywords"] = new AttributeValue { SS = article.Keywords };

        if (!string.IsNullOrEmpty(article.LiveUrl))
            item["liveUrl"] = new AttributeValue { S = article.LiveUrl };

        if (article.LastGenerated.HasValue)
            item["lastGenerated"] = new AttributeValue { S = article.LastGenerated.Value.ToString("O") };

        if (!string.IsNullOrEmpty(article.LastEditedBy))
            item["lastEditedBy"] = new AttributeValue { S = article.LastEditedBy };


        // New fields matching Lambda expected format
        if (article.PublishedContentVersion.HasValue)
            item["publishedContentVersion"] = new AttributeValue { N = article.PublishedContentVersion.ToString() };

        if (article.DeletedAt.HasValue)
            item["deletedAt"] = new AttributeValue { S = article.DeletedAt.Value.ToString("O") };

        if (!string.IsNullOrEmpty(article.CreatedBy))
            item["createdBy"] = new AttributeValue { S = article.CreatedBy };

        if (!string.IsNullOrEmpty(article.PublishedBy))
            item["publishedBy"] = new AttributeValue { S = article.PublishedBy };

        if (!string.IsNullOrEmpty(article.DeletedBy))
            item["deletedBy"] = new AttributeValue { S = article.DeletedBy };

        if (!string.IsNullOrEmpty(article.DeletionReason))
            item["deletionReason"] = new AttributeValue { S = article.DeletionReason };

        return item;
    }

    private Article MapFromDynamoDb(Dictionary<string, AttributeValue> item)
    {
        var article = new Article
        {
            Id = int.Parse(item["id"].N),
            Title = item["title"].S,
            Slug = item["slug"].S,
            Category = item["category"].S,
            Status = Enum.Parse<ArticleStatus>(item["status"].S, true), // ignoreCase: true for compatibility
            ContentVersion = int.Parse(item["contentVersion"].N),
            CreatedAt = DateTime.Parse(item["createdAt"].S),
            UpdatedAt = DateTime.Parse(item["updatedAt"].S)
        };

        if (item.ContainsKey("excerpt") && item["excerpt"].S != null)
            article.Excerpt = item["excerpt"].S;

        if (item.ContainsKey("content") && item["content"].S != null)
            article.Content = JsonSerializer.Deserialize<StructuredContent>(item["content"].S) ?? new StructuredContent();

        if (item.ContainsKey("generatedContentVersion") && item["generatedContentVersion"].N != null)
            article.GeneratedContentVersion = int.Parse(item["generatedContentVersion"].N);

        if (item.ContainsKey("imageMetadata") && item["imageMetadata"].M != null)
            article.ImageMetadata = MapImageMetadataFromDynamoDb(item["imageMetadata"]);

        if (item.ContainsKey("featuredImageId") && item["featuredImageId"].S != null)
            article.FeaturedImageId = item["featuredImageId"].S;

        if (item.ContainsKey("publishedAt") && item["publishedAt"].S != null)
            article.PublishedAt = DateTime.Parse(item["publishedAt"].S);

        if (item.ContainsKey("metaTitle") && item["metaTitle"].S != null)
            article.MetaTitle = item["metaTitle"].S;

        if (item.ContainsKey("metaDescription") && item["metaDescription"].S != null)
            article.MetaDescription = item["metaDescription"].S;

        if (item.ContainsKey("keywords") && item["keywords"].SS != null)
            article.Keywords = item["keywords"].SS;

        if (item.ContainsKey("liveUrl") && item["liveUrl"].S != null)
            article.LiveUrl = item["liveUrl"].S;

        if (item.ContainsKey("lastGenerated") && item["lastGenerated"].S != null)
            article.LastGenerated = DateTime.Parse(item["lastGenerated"].S);

        if (item.ContainsKey("lastEditedBy") && item["lastEditedBy"].S != null)
            article.LastEditedBy = item["lastEditedBy"].S;


        // New fields matching Lambda expected format
        if (item.ContainsKey("publishedContentVersion") && item["publishedContentVersion"].N != null)
            article.PublishedContentVersion = int.Parse(item["publishedContentVersion"].N);

        if (item.ContainsKey("deletedAt") && item["deletedAt"].S != null)
            article.DeletedAt = DateTime.Parse(item["deletedAt"].S);

        if (item.ContainsKey("createdBy") && item["createdBy"].S != null)
            article.CreatedBy = item["createdBy"].S;

        if (item.ContainsKey("publishedBy") && item["publishedBy"].S != null)
            article.PublishedBy = item["publishedBy"].S;

        if (item.ContainsKey("deletedBy") && item["deletedBy"].S != null)
            article.DeletedBy = item["deletedBy"].S;

        if (item.ContainsKey("deletionReason") && item["deletionReason"].S != null)
            article.DeletionReason = item["deletionReason"].S;

        return article;
    }

    private AttributeValue MapImageMetadataToDynamoDb(ArticleImageMetadata metadata)
    {
        var metadataMap = new Dictionary<string, AttributeValue>
        {
            ["totalImages"] = new AttributeValue { N = metadata.TotalImages.ToString() }
        };

        if (metadata.Images != null && metadata.Images.Any())
        {
            var imagesList = new List<AttributeValue>();
            foreach (var image in metadata.Images)
            {
                var imageMap = new Dictionary<string, AttributeValue>
                {
                    ["id"] = new AttributeValue { S = image.Id },
                    ["cdnUrl"] = new AttributeValue { S = image.CdnUrl },
                    ["alt"] = new AttributeValue { S = image.Alt }
                };

                if (!string.IsNullOrEmpty(image.Caption))
                    imageMap["caption"] = new AttributeValue { S = image.Caption };

                imageMap["width"] = new AttributeValue { N = image.Width.ToString() };
                imageMap["height"] = new AttributeValue { N = image.Height.ToString() };

                if (!string.IsNullOrEmpty(image.S3Key))
                    imageMap["s3Key"] = new AttributeValue { S = image.S3Key };

                imageMap["uploadedAt"] = new AttributeValue { S = image.UploadedAt.ToString("O") };
                imageMap["uploadedBy"] = new AttributeValue { S = image.UploadedBy };

                imagesList.Add(new AttributeValue { M = imageMap });
            }

            metadataMap["images"] = new AttributeValue { L = imagesList };
        }

        return new AttributeValue { M = metadataMap };
    }

    private Article MapVersionInfoFromDynamoDb(Dictionary<string, AttributeValue> item)
    {
        var article = new Article
        {
            Id = int.Parse(item["id"].N),
            Status = Enum.Parse<ArticleStatus>(item["status"].S, true),
            ContentVersion = int.Parse(item["contentVersion"].N),
            // Set required fields to empty values since they're not projected
            Title = "",
            Slug = "",
            Category = "",
            CreatedAt = TimeZoneInfo.ConvertTime(DateTime.UtcNow, GetIndianTimeZone()),
            UpdatedAt = TimeZoneInfo.ConvertTime(DateTime.UtcNow, GetIndianTimeZone())
        };

        if (item.ContainsKey("generatedContentVersion") && item["generatedContentVersion"].N != null)
            article.GeneratedContentVersion = int.Parse(item["generatedContentVersion"].N);

        if (item.ContainsKey("lastEditedBy") && item["lastEditedBy"].S != null)
            article.LastEditedBy = item["lastEditedBy"].S;


        return article;
    }

    private ArticleImageMetadata? MapImageMetadataFromDynamoDb(AttributeValue metadataValue)
    {
        if (metadataValue.M == null)
            return null;

        var metadata = new ArticleImageMetadata();
        var metadataMap = metadataValue.M;

        // Parse totalImages
        if (metadataMap.ContainsKey("totalImages") && metadataMap["totalImages"].N != null)
        {
            metadata.TotalImages = int.Parse(metadataMap["totalImages"].N);
        }

        // Parse images array
        if (metadataMap.ContainsKey("images") && metadataMap["images"].L != null)
        {
            foreach (var imageValue in metadataMap["images"].L)
            {
                if (imageValue.M != null)
                {
                    var imageMap = imageValue.M;
                    var image = new ArticleImage();

                    // Required fields
                    if (imageMap.ContainsKey("id") && imageMap["id"].S != null)
                        image.Id = imageMap["id"].S;

                    if (imageMap.ContainsKey("cdnUrl") && imageMap["cdnUrl"].S != null)
                        image.CdnUrl = imageMap["cdnUrl"].S;

                    if (imageMap.ContainsKey("alt") && imageMap["alt"].S != null)
                        image.Alt = imageMap["alt"].S;

                    // Optional fields
                    if (imageMap.ContainsKey("caption") && imageMap["caption"].S != null)
                        image.Caption = imageMap["caption"].S;

                    if (imageMap.ContainsKey("width") && imageMap["width"].N != null)
                        image.Width = int.Parse(imageMap["width"].N);

                    if (imageMap.ContainsKey("height") && imageMap["height"].N != null)
                        image.Height = int.Parse(imageMap["height"].N);

                    if (imageMap.ContainsKey("s3Key") && imageMap["s3Key"].S != null)
                        image.S3Key = imageMap["s3Key"].S;

                    if (imageMap.ContainsKey("uploadedAt") && imageMap["uploadedAt"].S != null)
                        image.UploadedAt = DateTime.Parse(imageMap["uploadedAt"].S);

                    if (imageMap.ContainsKey("uploadedBy") && imageMap["uploadedBy"].S != null)
                        image.UploadedBy = imageMap["uploadedBy"].S;

                    metadata.Images.Add(image);
                }
            }
        }

        return metadata;
    }

    public async Task<Article> AtomicPublishAsync(int articleId, string userId, int expectedVersion)
    {
        try
        {
            var now = TimeZoneInfo.ConvertTime(DateTime.UtcNow, GetIndianTimeZone()).ToString("O");

            // Use DynamoDB Transaction to atomically update both status and generation metadata
            var transactRequest = new Amazon.DynamoDBv2.Model.TransactWriteItemsRequest
            {
                TransactItems = new List<Amazon.DynamoDBv2.Model.TransactWriteItem>
                {
                    new Amazon.DynamoDBv2.Model.TransactWriteItem
                    {
                        Update = new Amazon.DynamoDBv2.Model.Update
                        {
                            TableName = _config.TableName,
                            Key = new Dictionary<string, AttributeValue>
                            {
                                { "id", new AttributeValue { N = articleId.ToString() } }
                            },
                            UpdateExpression = "SET #status = :published, publishedBy = :userId, publishedAt = :now, publishedContentVersion = contentVersion",
                            ConditionExpression = "contentVersion = :expectedVersion AND #status <> :deleted AND (#status = :draft OR #status = :published)",
                            ExpressionAttributeNames = new Dictionary<string, string>
                            {
                                ["#status"] = "status"
                            },
                            ExpressionAttributeValues = new Dictionary<string, AttributeValue>
                            {
                                [":published"] = new AttributeValue { S = "published" },
                                [":deleted"] = new AttributeValue { S = "deleted" },
                                [":draft"] = new AttributeValue { S = "draft" },
                                [":userId"] = new AttributeValue { S = userId },
                                [":now"] = new AttributeValue { S = now },
                                [":expectedVersion"] = new AttributeValue { N = expectedVersion.ToString() }
                            }
                        }
                    }
                }
            };

            await _dynamoDb.TransactWriteItemsAsync(transactRequest);

            // Return the updated article
            return await GetByIdAsync(articleId) ?? throw new InvalidOperationException($"Article {articleId} not found after atomic update");
        }
        catch (Amazon.DynamoDBv2.Model.TransactionCanceledException ex)
        {
            // Handle version conflicts or condition failures
            var reasons = ex.CancellationReasons?.FirstOrDefault();
            if (reasons?.Code == "ConditionalCheckFailed")
            {
                throw new InvalidOperationException($"Atomic publish failed: Version conflict or article was deleted. Expected version {expectedVersion}");
            }
            throw new InvalidOperationException($"Atomic publish failed: {ex.Message}", ex);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error in atomic publish for article {ArticleId}", articleId);
            throw;
        }
    }

    private static TimeZoneInfo GetIndianTimeZone()
    {
        try
        {
            // Try Linux/Unix timezone first
            return TimeZoneInfo.FindSystemTimeZoneById("Asia/Kolkata");
        }
        catch (TimeZoneNotFoundException)
        {
            try
            {
                // Fallback to Windows timezone
                return TimeZoneInfo.FindSystemTimeZoneById("India Standard Time");
            }
            catch (TimeZoneNotFoundException)
            {
                // Final fallback: create custom timezone
                return TimeZoneInfo.CreateCustomTimeZone(
                    "IST",
                    TimeSpan.FromHours(5.5),
                    "India Standard Time",
                    "IST"
                );
            }
        }
    }
}