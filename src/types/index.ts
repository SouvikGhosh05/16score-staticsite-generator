// ============================================================================
// CORE TYPES - 16Score Static Site Generator with Version Control
// ============================================================================

/**
 * Structured content from rich text editor (not HTML)
 * This is what gets stored in DynamoDB and converted to HTML by Lambda
 */
export interface StructuredContent {
  // Main content blocks (paragraphs, headings, lists, etc.)
  blocks: ContentBlock[];

  // Image positions within content (references to imageMetadata)
  imagePositions?: {
    afterBlock: number; // Index of block after which image appears
    imageId: string; // References image in imageMetadata.images
  }[];
}

/**
 * Individual content block from editor
 */
export interface ContentBlock {
  type: 'paragraph' | 'heading' | 'list' | 'quote' | 'code';
  content: string; // Plain text or minimal markup
  level?: number; // For headings (1-6)
  listType?: 'ordered' | 'unordered'; // For lists
  language?: string; // For code blocks
}

/**
 * Image metadata stored after .NET uploads to S3/CDN
 */
export interface ArticleImage {
  id: string; // Unique identifier for image reference
  cdnUrl: string; // CDN URL from .NET image processing
  alt: string; // Alt text for accessibility
  caption?: string; // Optional image caption
  width: number;
  height: number;
  s3Key?: string; // S3 key for reference (different path from static HTML)
}

/**
 * Article data structure with explicit status and structured content
 * Images are processed and stored with CDN URLs by .NET API
 * Status is computed by .NET from timestamps and stored explicitly
 */
export interface Article {
  id: number;
  title: string;
  content: StructuredContent; // Structured content from editor (not HTML)
  excerpt: string;
  slug: string;
  category: string;

  // EXPLICIT STATUS (computed by .NET from timestamps)
  status: ArticleStatus; // 'draft' | 'published' | 'deleted'

  // CONTENT VERSIONING (increments on every content change)
  contentVersion: number;

  // TIMESTAMPS FOR AUDIT (used by .NET to compute status)
  createdAt: string; // When article was first created
  updatedAt: string; // When content was last modified
  publishedAt?: string; // When last published (null if never published)
  deletedAt?: string; // When deleted (null if never deleted)

  // OWNERSHIP TRACKING
  createdBy: string;
  lastEditedBy: string; // Who made the last content change
  publishedBy?: string; // Who published it
  deletedBy?: string; // Who deleted it

  // PUBLISHED CONTENT TRACKING
  publishedContentVersion?: number; // Which content version was published

  // SEO fields
  metaTitle?: string;
  metaDescription?: string;
  keywords?: string[];

  // Featured image (one of the images from imageMetadata)
  featuredImageId?: string; // References an image in imageMetadata.images

  // All images in article (populated by .NET API after S3 upload)
  // Max 5 images per article as per requirements
  imageMetadata?: {
    totalImages: number; // Max 5
    images: ArticleImage[];
  };

  // GENERATION METADATA (updated by Lambda only)
  liveUrl?: string; // Live static site URL
  lastGenerated?: string; // ISO string - when Lambda last generated HTML
  generatedContentVersion?: number; // Which content version is currently live
}

/**
 * Article status derived from timestamps
 */
export type ArticleStatus = 'draft' | 'published' | 'deleted';

/**
 * Status information derived from DynamoDB timestamps
 */
export interface ArticleStatusInfo {
  articleId: number;
  currentStatus: ArticleStatus;
  contentVersion: number;
  publishedContentVersion?: number;
  lastEditedBy: string;
  lastEditedAt: string;
  lastPublishedAt?: string;
  lastDeletedAt?: string;
  lastGeneratedAt?: string;
  hasUnpublishedChanges: boolean;
  hasChangesAfterDeletion: boolean;
}

/**
 * Content version conflict information
 */
export interface ContentVersionConflict {
  hasConflict: boolean;
  expectedContentVersion: number;
  currentContentVersion: number;
  conflictingEditor?: string;
  conflictTime?: string;
  conflictType: 'none' | 'content_version_mismatch' | 'concurrent_edit';
  message: string;
  canOverride: boolean;
}

/**
 * Environment configuration (loaded from environment variables)
 */
export interface EnvironmentConfig {
  // AWS Configuration
  stage: string;
  nodeEnv: string;
  logLevel: string;
  
  // DynamoDB
  dynamoTable: string;
  dynamoRegion: string;
  
  // S3 Configuration
  s3BucketStatic: string;
  s3Region: string;
  
  // CDN Configuration
  cdnDomain: string;
  siteDomain: string;
  cloudfrontDistributionId?: string;
  
  // Site Configuration
  siteName: string;
  siteDescription: string;
  siteLogoUrl: string;
  twitterHandle: string;
  defaultMetaTitleSuffix: string;
  defaultKeywords: string;
}

/**
 * Lambda event structure from .NET API (simplified)
 * No version conflict checking - handled by .NET
 */
export interface LambdaEvent {
  action: 'generate_static_html' | 'delete_static_html';
  articleId: number;
  triggerSource?: string; // e.g., 'publish', 'admin-panel'
  adminUser?: string; // User who triggered the action
}

/**
 * Lambda response structure (simplified)
 */
export interface LambdaResponse {
  success: boolean;
  message: string;
  url?: string; // Live static site URL
  generationTime?: string;
  metadata?: {
    s3Key?: string; // Static site S3 key
    category?: string;
    slug?: string;
    title?: string;
    htmlSize?: number;
    cachePaths?: string[];
    imagesFromCDN?: number; // Images managed by .NET
    contentVersion?: number; // Article content version
    currentStatus?: string; // Current computed status
    note?: string;
  };
}

/**
 * SEO tags for HTML head
 */
export interface SEOTags {
  title: string;
  description: string;
  keywords: string;
  canonicalUrl: string;
  ogTitle: string;
  ogDescription: string;
  ogImage?: string;
  ogUrl: string;
  twitterCard: string;
  twitterTitle: string;
  twitterDescription: string;
  twitterImage?: string;
  structuredData?: string; // JSON-LD
}

/**
 * S3 upload metadata for static HTML files
 */
export interface S3Metadata {
  [key: string]: string;
}

/**
 * Content utilities return types
 */
export interface ReadingTimeResult {
  minutes: number;
  text: string; // e.g., "5 min read"
}

/**
 * Template context for Handlebars with version information
 */
export interface TemplateContext {
  article?: Article;
  articles?: Article[];
  featuredArticles?: Article[];
  recentArticles?: Article[];
  category?: string;
  categoryTitle?: string;
  seo: SEOTags;
  site: {
    name: string;
    domain: string;
    cdnDomain: string;
    description: string;
    logoUrl: string;
    twitterHandle: string;
  };
  meta: {
    generatedAt: string;
    generator: string;
    stage: string;
    version?: string;
    articleContentVersion?: number;
    sourceContentVersion?: number;
    articleStatus?: string;
  };
  config?: {
    stage: string;
    nodeEnv: string;
    logLevel: string;
  };
}

/**
 * DynamoDB query parameters with version control
 */
export interface DynamoQueryParams {
  TableName: string;
  Key?: Record<string, any>;
  IndexName?: string;
  KeyConditionExpression?: string;
  FilterExpression?: string;
  ConditionExpression?: string; // For version conflict prevention
  ExpressionAttributeNames?: Record<string, string>;
  ExpressionAttributeValues?: Record<string, any>;
  Limit?: number;
  ScanIndexForward?: boolean;
}

/**
 * DynamoDB update parameters with version control
 */
export interface DynamoUpdateParams {
  TableName: string;
  Key: Record<string, any>;
  UpdateExpression: string;
  ConditionExpression?: string; // For optimistic locking
  ExpressionAttributeNames?: Record<string, string>;
  ExpressionAttributeValues?: Record<string, any>;
  ReturnValues?: string;
}

/**
 * CloudFront invalidation result
 */
export interface InvalidationResult {
  invalidationId: string | null;
  status: 'created' | 'skipped' | 'error';
  paths: string[];
  message?: string;
}

/**
 * Generation metadata for DynamoDB updates
 */
export interface GenerationMetadata {
  liveUrl: string; // Live static site URL (empty string to clear)
  lastGenerated: string; // ISO string (empty string to clear)
  generatedContentVersion: number; // Content version that was generated (0 to clear)
}

/**
 * Content snapshot for version history
 */
export interface ArticleContentSnapshot {
  articleId: number;
  contentVersion: number;
  title: string;
  content: string;
  excerpt: string;
  imageMetadata?: {
    totalImages: number;
    images: {
      id: string;
      cdnUrl: string;
      alt: string;
      width: number;
      height: number;
      s3Key?: string;
    }[];
  };
  createdAt: string;
  createdBy: string;
  snapshotReason: 'content_change' | 'pre_publish' | 'pre_delete';
}

/**
 * Status detection utilities
 */
export interface StatusDetectionResult {
  status: ArticleStatus;
  mostRecentAction: 'created' | 'updated' | 'published' | 'deleted';
  mostRecentTimestamp: string;
  hasUnpublishedChanges: boolean;
  hasChangesAfterDeletion: boolean;
}