import { EnvironmentConfig } from '../types';

/**
 * Load environment configuration with validation
 * ALL configuration must come from environment variables
 * No hardcoded defaults - everything is controlled by .env
 */
export function getEnvironmentConfig(): EnvironmentConfig {
  // All required environment variables - no defaults
  const requiredEnvVars = [
    'STAGE',
    'NODE_ENV',
    'LOG_LEVEL',
    'DYNAMO_TABLE',
    'DYNAMO_REGION',
    'S3_BUCKET_STATIC',
    'S3_REGION',
    'CDN_DOMAIN',
    'SITE_DOMAIN',
    'SITE_NAME',
    'SITE_DESCRIPTION',
    'SITE_LOGO_URL',
    'TWITTER_HANDLE',
    'DEFAULT_META_TITLE_SUFFIX',
    'DEFAULT_KEYWORDS'
  ];

  // Check for missing required variables
  const missingVars = requiredEnvVars.filter(varName => !process.env[varName]);

  if (missingVars.length > 0) {
    throw new Error(`Missing required environment variables: ${missingVars.join(', ')}\nPlease ensure all variables are set in your .env file`);
  }

  // Build configuration from environment variables only
  const config: EnvironmentConfig = {
    // Environment
    stage: process.env.STAGE!,
    nodeEnv: process.env.NODE_ENV!,
    logLevel: process.env.LOG_LEVEL!,

    // DynamoDB
    dynamoTable: process.env.DYNAMO_TABLE!,
    dynamoRegion: process.env.DYNAMO_REGION!,

    // S3
    s3BucketStatic: process.env.S3_BUCKET_STATIC!,
    s3Region: process.env.S3_REGION!,

    // CDN
    cdnDomain: process.env.CDN_DOMAIN!,
    siteDomain: process.env.SITE_DOMAIN!,
    cloudfrontDistributionId: process.env.CLOUDFRONT_DISTRIBUTION_ID || undefined,

    // Site Metadata
    siteName: process.env.SITE_NAME!,
    siteDescription: process.env.SITE_DESCRIPTION!,
    siteLogoUrl: process.env.SITE_LOGO_URL!,
    twitterHandle: process.env.TWITTER_HANDLE!,
    defaultMetaTitleSuffix: process.env.DEFAULT_META_TITLE_SUFFIX!,
    defaultKeywords: process.env.DEFAULT_KEYWORDS!
  };

  // Log configuration (excluding sensitive data)
  console.log('Environment configuration loaded:', {
    stage: config.stage,
    nodeEnv: config.nodeEnv,
    logLevel: config.logLevel,
    dynamoTable: config.dynamoTable,
    s3BucketStatic: config.s3BucketStatic,
    siteDomain: config.siteDomain,
    cdnDomain: config.cdnDomain,
    siteName: config.siteName,
    cloudfrontConfigured: !!config.cloudfrontDistributionId
  });

  return config;
}

/**
 * Validate configuration for specific operations
 */
export function validateConfigForOperation(config: EnvironmentConfig, operation: string): void {
  switch (operation) {
    case 'cloudfront_invalidation':
      if (!config.cloudfrontDistributionId) {
        throw new Error('CloudFront distribution ID is required for cache invalidation');
      }
      break;

    case 'static_generation':
      if (!config.cdnDomain || !config.siteDomain) {
        throw new Error('CDN domain and site domain are required for static generation');
      }
      break;

    default:
      break;
  }
}

/**
 * Check if running in development mode
 * Based on NODE_ENV environment variable
 */
export function isDevelopment(config: EnvironmentConfig): boolean {
  return config.nodeEnv === 'development';
}

/**
 * Check if running in production mode
 * Based on NODE_ENV environment variable
 */
export function isProduction(config: EnvironmentConfig): boolean {
  return config.nodeEnv === 'production';
}

/**
 * Check if debug logging is enabled
 */
export function isDebugEnabled(config: EnvironmentConfig): boolean {
  return config.logLevel === 'debug';
}