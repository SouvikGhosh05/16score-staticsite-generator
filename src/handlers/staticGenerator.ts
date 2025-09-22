import { APIGatewayProxyEvent, APIGatewayProxyResult, Context } from 'aws-lambda';
import { DynamoService } from '../services/dynamoService';
import { HtmlGenerator } from '../services/htmlGenerator';
import { S3Service } from '../services/s3Service';
import { CloudFrontService } from '../services/cloudFrontService';
import { LambdaEvent, LambdaResponse, Article } from '../types';
import { getEnvironmentConfig } from '../utils/config';
import { toIndianISOString } from '../utils/timezone';

// Initialize services
const config = getEnvironmentConfig();
const dynamoService = new DynamoService(config);
const htmlGenerator = new HtmlGenerator(config);
const s3Service = new S3Service(config);
const cloudFrontService = new CloudFrontService(config);

export const handler = async (
  event: APIGatewayProxyEvent,
  context: Context
): Promise<APIGatewayProxyResult> => {
  const startTime = Date.now();

  try {
    console.log(`[${config.stage}] Lambda invocation started for static HTML generation`, {
      requestId: context.awsRequestId,
      stage: config.stage,
      logLevel: config.logLevel,
      httpMethod: event.httpMethod,
      path: event.path
    });

    // Only handle POST requests for HTML generation
    if (event.httpMethod === 'POST') {
      return await handlePostRequest(event, context);
    }

    return errorResponse('Method not allowed - only POST supported for HTML generation', 405);

  } catch (error) {
    console.error('Lambda error:', error);
    const errorMessage = error instanceof Error ? error.message : 'Internal server error';

    return errorResponse(errorMessage, 500, {
      requestId: context.awsRequestId,
      stage: config.stage
    });
  }
};


async function handlePostRequest(
  event: APIGatewayProxyEvent, 
  context: Context
): Promise<APIGatewayProxyResult> {
  const startTime = Date.now();

  if (!event.body) {
    return errorResponse('Request body is required', 400);
  }

  const requestData: LambdaEvent = JSON.parse(event.body);
  
  // Validate required fields
  if (!requestData.action || !requestData.articleId) {
    return errorResponse('Action and articleId are required', 400);
  }

  console.log(`Processing ${requestData.action} for article ${requestData.articleId}`, {
    triggerSource: requestData.triggerSource,
    adminUser: requestData.adminUser
  });

  let result: LambdaResponse;

  switch (requestData.action) {
    case 'generate_static_html':
      result = await generateStaticHTML(requestData);
      break;

    case 'delete_static_html':
      result = await deleteStaticHTML(requestData);
      break;

    default:
      return errorResponse(`Unknown action: ${requestData.action}. Supported actions: generate_static_html, delete_static_html`, 400);
  }

  const processingTime = Date.now() - startTime;
  result.generationTime = `${(processingTime / 1000).toFixed(2)}s`;

  console.log(`Operation completed`, {
    action: requestData.action,
    articleId: requestData.articleId,
    processingTime: result.generationTime,
    success: result.success
  });

  return successResponse(result, context);
}

async function generateStaticHTML(requestData: LambdaEvent): Promise<LambdaResponse> {
  try {
    const { articleId, adminUser = 'lambda' } = requestData;

    // 1. Fetch article from DynamoDB (CDN URLs already embedded by .NET)
    const article = await dynamoService.getArticle(articleId);
    if (!article) {
      throw new Error(`Article with ID ${articleId} not found`);
    }

    // SAFETY CHECKS: Validate article is ready for HTML generation
    if (article.status === 'deleted') {
      console.error(`SAFETY CHECK: Attempted to generate HTML for deleted article`, {
        articleId,
        status: article.status,
        deletedAt: article.deletedAt
      });
      throw new Error(`Cannot generate static HTML: Article ${articleId} is deleted`);
    }

    // Allow draft articles for publishing workflow (status will be updated after Lambda succeeds)
    if (article.status !== 'published' && article.status !== 'draft') {
      console.error(`SAFETY CHECK: Attempted to generate HTML for article with invalid status`, {
        articleId,
        status: article.status,
        contentVersion: article.contentVersion,
        publishedContentVersion: article.publishedContentVersion
      });
      throw new Error(`Cannot generate static HTML: Article ${articleId} has status '${article.status}', expected 'published' or 'draft'`);
    }

    // Additional validation: for draft articles being published, version mismatch is expected
    if (article.status === 'published' && article.contentVersion !== article.publishedContentVersion) {
      console.warn(`Version mismatch detected for published article ${articleId}`, {
        contentVersion: article.contentVersion,
        publishedContentVersion: article.publishedContentVersion,
        note: "This might indicate a race condition or incomplete publish process"
      });
    } else if (article.status === 'draft') {
      console.log(`Publishing draft article ${articleId}`, {
        contentVersion: article.contentVersion,
        publishedContentVersion: article.publishedContentVersion || 0,
        note: "Draft article being published - version update expected after Lambda succeeds"
      });
    }

    // Status is already computed and stored by .NET

    console.log(`Generating static HTML for article: ${article.title}`, {
      category: article.category,
      currentStatus: article.status,
      contentVersion: article.contentVersion,
      publishedContentVersion: article.publishedContentVersion,
      totalImages: article.imageMetadata?.totalImages || 0,
      lastEditedBy: article.lastEditedBy,
      publishedBy: article.publishedBy,
      publishedAt: article.publishedAt,
      isRepublish: article.status === 'published' && article.contentVersion > (article.publishedContentVersion || 0),
      isFirstPublish: article.status === 'draft',
      versionsInSync: article.contentVersion === article.publishedContentVersion
    });

    // 2. Generate static HTML (images already have CDN URLs from .NET)
    const html = await htmlGenerator.generateArticleHTML(article);

    // Get image warnings for response metadata (warnings only, no errors)
    const imageWarnings = htmlGenerator.getImageWarnings();

    // 3. Upload static HTML to S3 using static site path structure
    const s3Key = `static-site/${article.category}/${article.id}/${article.slug}/index.html`;
    await s3Service.uploadHTML(s3Key, html, {
      'article-id': article.id.toString(),
      'article-version': article.contentVersion.toString(),
      'generated-at': toIndianISOString(),
      'generated-by': adminUser,
      'images-count': article.imageMetadata?.totalImages?.toString() || '0',
      'category': article.category,
      'html-size': Buffer.byteLength(html, 'utf8').toString()
    });

    // 4. Invalidate CloudFront cache if configured
    const cachePaths = [
      // Internal S3 paths (for current architecture)
      `/static-site/${article.category}/${article.id}/${article.slug}/*`,
      `/static-site/${article.category}/${article.id}/${article.slug}/index.html`,
      `/static-site/`, // Homepage might include this article
      `/static-site/${article.category}/`, // Category page might include this article
      // Clean public URLs (for Lambda@Edge rewritten paths)
      `/${article.category}/${article.id}/${article.slug}/*`,
      `/${article.category}/${article.id}/${article.slug}/`,
      `/`, // Homepage
      `/${article.category}/` // Category page
    ];
    if (config.cloudfrontDistributionId) {
      await cloudFrontService.invalidateCache(cachePaths);
    } else {
      console.log('CloudFront distribution not configured, skipping cache invalidation');
    }

    // 5. Update ONLY generation metadata in DynamoDB (not article status)
    await dynamoService.updateGenerationMetadata(articleId, {
      liveUrl: `https://${config.siteDomain}/${article.category}/${article.id}/${article.slug}/`,
      lastGenerated: toIndianISOString(),
      generatedContentVersion: article.contentVersion
    });

    // Prepare success message and metadata
    const validImages = (article.imageMetadata?.totalImages || 0) - imageWarnings.length;
    const baseMessage = 'Static HTML generated successfully';
    const message = imageWarnings.length > 0
      ? `${baseMessage} with ${imageWarnings.length} image warning(s)`
      : baseMessage;

    const note = imageWarnings.length > 0
      ? `Images served from CDN (managed by .NET), ${imageWarnings.length} image(s) replaced with placeholders due to invalid URLs`
      : 'Images served from CDN (managed by .NET), static HTML generated by Lambda';

    return {
      success: true,
      message,
      url: `https://${config.siteDomain}/${article.category}/${article.id}/${article.slug}/`,
      metadata: {
        s3Key,
        category: article.category,
        slug: article.slug,
        title: article.title,
        htmlSize: Buffer.byteLength(html, 'utf8'),
        cachePaths,
        imagesFromCDN: validImages,
        contentVersion: article.contentVersion,
        currentStatus: article.status,
        note
      }
    };

  } catch (error) {
    console.error('Error generating static HTML:', error);
    return {
      success: false,
      message: `Failed to generate static HTML: ${error}`
    };
  }
}


async function deleteStaticHTML(requestData: LambdaEvent): Promise<LambdaResponse> {
  try {
    const { articleId } = requestData;

    // 1. Get article details
    const article = await dynamoService.getArticle(articleId);
    if (!article) {
      throw new Error(`Article with ID ${articleId} not found`);
    }

    // SAFETY CHECK: Only allow deletion for articles with 'deleted' status
    if (article.status !== 'deleted') {
      console.error(`SAFETY CHECK FAILED: Attempted to delete static content for non-deleted article`, {
        articleId,
        currentStatus: article.status,
        expectedStatus: 'deleted'
      });
      throw new Error(`Cannot delete static content: Article ${articleId} status is '${article.status}', expected 'deleted'. Article must be marked as deleted before removing static content.`);
    }

    console.log(`Deleting static HTML for deleted article: ${article.title}`, {
      category: article.category,
      slug: article.slug,
      contentVersion: article.contentVersion,
      currentStatus: article.status,
      deletedAt: article.deletedAt,
      deletedBy: article.deletedBy
    });

    // 2. Delete static HTML from S3 (images remain in CDN, managed by .NET)
    const s3Key = `static-site/${article.category}/${article.id}/${article.slug}/index.html`;
    await s3Service.deleteHTML(s3Key);

    // 3. Update DynamoDB: Clear generation metadata
    await dynamoService.updateGenerationMetadata(articleId, {
      liveUrl: '', // Clear live URL (empty string)
      lastGenerated: toIndianISOString(), // Track when deletion occurred
      generatedContentVersion: 0 // No content version is live (0 to clear)
    });

    // 4. Invalidate CloudFront cache
    const cachePaths = [
      // Internal S3 paths (for current architecture)
      `/static-site/${article.category}/${article.id}/${article.slug}/*`,
      `/static-site/${article.category}/${article.id}/${article.slug}/index.html`,
      `/static-site/`, // Homepage might include this article
      `/static-site/${article.category}/`, // Category page might include this article
      // Clean public URLs (for Lambda@Edge rewritten paths)
      `/${article.category}/${article.id}/${article.slug}/*`,
      `/${article.category}/${article.id}/${article.slug}/`,
      `/`, // Homepage
      `/${article.category}/` // Category page
    ];
    if (config.cloudfrontDistributionId) {
      await cloudFrontService.invalidateCache(cachePaths);
    }

    console.log(`Static HTML deleted for article ${articleId}. Images preserved in CDN.`);

    return {
      success: true,
      message: 'Static HTML deleted successfully (images preserved in CDN)',
      metadata: {
        s3Key,
        category: article.category,
        slug: article.slug,
        title: article.title,
        htmlSize: 0,
        cachePaths,
        contentVersion: article.contentVersion,
        currentStatus: article.status,
        note: 'Images preserved in CDN (managed by .NET), only static HTML removed'
      }
    };

  } catch (error) {
    console.error('Error deleting static HTML:', error);
    return {
      success: false,
      message: `Failed to delete static HTML: ${error}`
    };
  }
}



function successResponse(
  data: LambdaResponse, 
  context: Context
): APIGatewayProxyResult {
  return {
    statusCode: 200,
    headers: {
      'Content-Type': 'application/json',
      'X-Request-ID': context.awsRequestId,
      'X-Generator': 'lambda-static-html-generator'
    },
    body: JSON.stringify(data)
  };
}

function errorResponse(
  message: string, 
  statusCode: number, 
  additionalInfo?: Record<string, any>
): APIGatewayProxyResult {
  const errorResponse = {
    success: false,
    error: message,
    timestamp: toIndianISOString(),
    stage: config.stage,
    ...additionalInfo
  };

  return {
    statusCode,
    headers: {
      'Content-Type': 'application/json'
    },
    body: JSON.stringify(errorResponse)
  };
}