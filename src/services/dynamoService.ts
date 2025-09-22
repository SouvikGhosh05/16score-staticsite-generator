import { DynamoDBClient } from '@aws-sdk/client-dynamodb';
import { DynamoDBDocumentClient, GetCommand, UpdateCommand, ScanCommand } from '@aws-sdk/lib-dynamodb';
import { Article, EnvironmentConfig, GenerationMetadata, ArticleStatus, ArticleStatusInfo, StatusDetectionResult } from '../types';

export class DynamoService {
  private client: DynamoDBDocumentClient;
  private tableName: string;
  private config: EnvironmentConfig;

  constructor(config: EnvironmentConfig) {
    const dynamoClient = new DynamoDBClient({
      region: config.dynamoRegion
    });
    
    this.client = DynamoDBDocumentClient.from(dynamoClient);
    this.tableName = config.dynamoTable;
    this.config = config;
    
    console.log(`[${config.stage}] DynamoDB service initialized with explicit status field`, {
      table: this.tableName,
      region: config.dynamoRegion
    });
  }

  /**
   * Get a single article by ID with version information
   */
  async getArticle(articleId: number): Promise<Article | null> {
    try {
      const command = new GetCommand({
        TableName: this.tableName,
        Key: { id: articleId }
      });

      const response = await this.client.send(command);
      
      if (!response.Item) {
        console.log(`Article ${articleId} not found in DynamoDB`);
        return null;
      }

      const article = response.Item as Article;

      // Parse content JSON string to StructuredContent object
      if (typeof article.content === 'string') {
        try {
          article.content = JSON.parse(article.content);
        } catch (error) {
          console.error(`Failed to parse content JSON for article ${articleId}:`, error);
          throw new Error(`Invalid content format in article ${articleId}`);
        }
      }

      // Ensure keywords is an array (DynamoDB String Set gets converted to Set object by SDK)
      if (article.keywords && typeof article.keywords === 'object' && !Array.isArray(article.keywords)) {
        // Convert Set to Array if needed
        const keywordsObj = article.keywords as any;
        if (keywordsObj instanceof Set) {
          article.keywords = Array.from(keywordsObj);
        } else if (keywordsObj.values) {
          // Handle DynamoDB DocumentClient format
          article.keywords = Array.from(keywordsObj.values);
        } else {
          // Fallback: try to convert object to array
          article.keywords = Object.values(keywordsObj);
        }
      }

      // STRICT VALIDATION: imageMetadata MUST be an object (MAP format) or not exist
      // No other formats are accepted - no strings, no arrays, no other types
      if (article.imageMetadata) {
        // Only accept plain object (MAP format from DynamoDB)
        if (typeof article.imageMetadata !== 'object' || Array.isArray(article.imageMetadata)) {
          console.error(`CRITICAL ERROR: Article ${articleId} has incompatible imageMetadata format`, {
            id: article.id,
            title: article.title,
            imageMetadataType: typeof article.imageMetadata,
            isArray: Array.isArray(article.imageMetadata),
            createdBy: article.createdBy,
            lastEditedBy: article.lastEditedBy
          });

          throw new Error(
            `Data format error: Article ${articleId} has incompatible imageMetadata format. ` +
            `Only MAP/object format is accepted. Found: ${typeof article.imageMetadata}${Array.isArray(article.imageMetadata) ? ' (array)' : ''}. ` +
            `Article created/edited by: ${article.lastEditedBy || article.createdBy}`
          );
        }
      }

      console.log(`Article retrieved from DynamoDB (with content & keywords parsing)`, {
        id: article.id,
        title: article.title,
        currentStatus: article.status,
        category: article.category,
        contentVersion: article.contentVersion,
        generatedContentVersion: article.generatedContentVersion,
        hasImageMetadata: !!article.imageMetadata,
        imageCount: article.imageMetadata?.totalImages || 0,
        imageMetadataType: article.imageMetadata ? typeof article.imageMetadata : 'none',
        lastEditedBy: article.lastEditedBy,
        hasUnpublishedChanges: article.publishedContentVersion !== article.contentVersion
      });

      return article;
      
    } catch (error) {
      console.error(`Error fetching article ${articleId}:`, error);
      throw new Error(`Failed to fetch article ${articleId}: ${error}`);
    }
  }



  /**
   * Get articles by computed status
   */
  async getArticlesByStatus(status: ArticleStatus, limit: number = 50): Promise<Article[]> {
    try {
      const command = new ScanCommand({
        TableName: this.tableName,
        Limit: limit * 2 // Get more to filter by computed status
      });

      const response = await this.client.send(command);
      const allArticles = (response.Items || []) as Article[];

      // Filter by explicit status field
      const filteredArticles = allArticles
        .filter(article => article.status === status)
        .sort((a, b) => {
          // Sort by updatedAt for drafts, publishedAt for published, deletedAt for deleted
          let aTime: number, bTime: number;

          if (status === 'draft') {
            aTime = new Date(a.updatedAt).getTime();
            bTime = new Date(b.updatedAt).getTime();
          } else if (status === 'published') {
            aTime = a.publishedAt ? new Date(a.publishedAt).getTime() : 0;
            bTime = b.publishedAt ? new Date(b.publishedAt).getTime() : 0;
          } else { // deleted
            aTime = a.deletedAt ? new Date(a.deletedAt).getTime() : 0;
            bTime = b.deletedAt ? new Date(b.deletedAt).getTime() : 0;
          }

          return bTime - aTime; // Most recent first
        })
        .slice(0, limit);

      console.log(`Retrieved ${filteredArticles.length} articles with computed status: ${status}`);
      return filteredArticles;

    } catch (error) {
      console.error(`Error fetching articles by status ${status}:`, error);
      throw new Error(`Failed to fetch articles by status ${status}: ${error}`);
    }
  }

  /**
   * Get articles by category (filtering by computed status)
   */
  async getArticlesByCategory(category: string, limit: number = 50): Promise<Article[]> {
    try {
      const command = new ScanCommand({
        TableName: this.tableName,
        FilterExpression: 'category = :category',
        ExpressionAttributeValues: {
          ':category': category
        },
        Limit: limit * 2 // Get more to filter by computed status
      });

      const response = await this.client.send(command);
      const allArticles = (response.Items || []) as Article[];

      // Filter by explicit status field and sort by publishedAt
      const publishedArticles = allArticles
        .filter(article => article.status === 'published')
        .sort((a, b) => {
          const aPublished = a.publishedAt ? new Date(a.publishedAt).getTime() : 0;
          const bPublished = b.publishedAt ? new Date(b.publishedAt).getTime() : 0;
          return bPublished - aPublished; // Most recent first
        })
        .slice(0, limit);

      console.log(`Retrieved ${publishedArticles.length} published articles in category: ${category}`);
      return publishedArticles;

    } catch (error) {
      console.error(`Error fetching articles by category ${category}:`, error);
      throw new Error(`Failed to fetch articles by category ${category}: ${error}`);
    }
  }

  /**
   * Get recent published articles for homepage (using computed status)
   */
  async getRecentArticles(limit: number = 20): Promise<Article[]> {
    try {
      const command = new ScanCommand({
        TableName: this.tableName,
        Limit: limit * 3 // Get more to filter by computed status
      });

      const response = await this.client.send(command);
      const allArticles = (response.Items || []) as Article[];

      // Filter by explicit status field and sort by publishedAt
      const publishedArticles = allArticles
        .filter(article => article.status === 'published')
        .sort((a, b) => {
          const aPublished = a.publishedAt ? new Date(a.publishedAt).getTime() : 0;
          const bPublished = b.publishedAt ? new Date(b.publishedAt).getTime() : 0;
          return bPublished - aPublished; // Most recent first
        })
        .slice(0, limit);

      console.log(`Retrieved ${publishedArticles.length} recent published articles`);
      return publishedArticles;

    } catch (error) {
      console.error('Error fetching recent articles:', error);
      throw new Error(`Failed to fetch recent articles: ${error}`);
    }
  }

  /**
   * Get featured articles (most recent published)
   */
  async getFeaturedArticles(limit: number = 5): Promise<Article[]> {
    try {
      const recentArticles = await this.getRecentArticles(limit);
      console.log(`Retrieved ${recentArticles.length} featured articles`);
      return recentArticles;
      
    } catch (error) {
      console.error('Error fetching featured articles:', error);
      throw new Error(`Failed to fetch featured articles: ${error}`);
    }
  }

  /**
   * Get article status information
   * Status is already computed by .NET and stored explicitly in DynamoDB
   * This method simply reads and returns the pre-computed status
   */
  getArticleStatus(article: Article): StatusDetectionResult {
    // Status is already pre-computed by .NET, just return it
    const hasUnpublishedChanges = article.publishedContentVersion !== undefined &&
                                   article.contentVersion > article.publishedContentVersion;

    // Determine most recent action based on timestamps (for info only)
    let mostRecentAction: 'created' | 'updated' | 'published' | 'deleted' = 'created';
    let mostRecentTimestamp = article.createdAt;

    if (article.updatedAt && article.updatedAt > mostRecentTimestamp) {
      mostRecentTimestamp = article.updatedAt;
      mostRecentAction = 'updated';
    }

    if (article.publishedAt && article.publishedAt > mostRecentTimestamp) {
      mostRecentTimestamp = article.publishedAt;
      mostRecentAction = 'published';
    }

    if (article.deletedAt && article.deletedAt > mostRecentTimestamp) {
      mostRecentTimestamp = article.deletedAt;
      mostRecentAction = 'deleted';
    }

    return {
      status: article.status, // Use explicit status field
      mostRecentAction,
      mostRecentTimestamp,
      hasUnpublishedChanges,
      hasChangesAfterDeletion: false // .NET handles this
    };
  }

  /**
   * Get detailed status information for an article
   */
  async getArticleStatusInfo(articleId: number): Promise<ArticleStatusInfo | null> {
    try {
      const article = await this.getArticle(articleId);
      if (!article) return null;

      return {
        articleId: article.id,
        currentStatus: article.status, // Use explicit status field
        contentVersion: article.contentVersion,
        publishedContentVersion: article.publishedContentVersion,
        lastEditedBy: article.lastEditedBy,
        lastEditedAt: article.updatedAt,
        lastPublishedAt: article.publishedAt,
        lastDeletedAt: article.deletedAt,
        lastGeneratedAt: article.lastGenerated,
        hasUnpublishedChanges: article.publishedContentVersion !== article.contentVersion,
        hasChangesAfterDeletion: false // .NET handles this
      };

    } catch (error) {
      console.error(`Error getting status info for article ${articleId}:`, error);
      throw new Error(`Failed to get status info: ${error}`);
    }
  }

  /**
   * Update ONLY generation metadata (not article content/status)
   * This is the ONLY write operation Lambda should perform
   */
  async updateGenerationMetadata(
    articleId: number,
    metadata: GenerationMetadata
  ): Promise<void> {
    try {
      const updateExpression = 'SET liveUrl = :liveUrl, lastGenerated = :lastGenerated, generatedContentVersion = :generatedContentVersion';

      const command = new UpdateCommand({
        TableName: this.tableName,
        Key: { id: articleId },
        UpdateExpression: updateExpression,
        ExpressionAttributeValues: {
          ':liveUrl': metadata.liveUrl,
          ':lastGenerated': metadata.lastGenerated,
          ':generatedContentVersion': metadata.generatedContentVersion
        },
        ReturnValues: 'NONE'
      });

      await this.client.send(command);

      console.log(`Generation metadata updated for article ${articleId}`, {
        liveUrl: metadata.liveUrl,
        lastGenerated: metadata.lastGenerated,
        generatedContentVersion: metadata.generatedContentVersion
      });

    } catch (error) {
      console.error(`Error updating generation metadata for article ${articleId}:`, error);
      throw new Error(`Failed to update generation metadata: ${error}`);
    }
  }



  /**
   * Check if article exists and get basic info
   */
  async articleExists(articleId: number): Promise<boolean> {
    try {
      const command = new GetCommand({
        TableName: this.tableName,
        Key: { id: articleId },
        ProjectionExpression: 'id'
      });

      const response = await this.client.send(command);
      return !!response.Item;

    } catch (error) {
      console.error(`Error checking if article ${articleId} exists:`, error);
      return false;
    }
  }
}