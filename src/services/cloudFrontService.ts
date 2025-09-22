import { CloudFrontClient, CreateInvalidationCommand } from '@aws-sdk/client-cloudfront';
import { EnvironmentConfig } from '../types';

export class CloudFrontService {
  private client: CloudFrontClient;
  private distributionId: string | null;
  private config: EnvironmentConfig;

  constructor(config: EnvironmentConfig) {
    this.client = new CloudFrontClient({ 
      region: 'us-east-1' // CloudFront is always us-east-1
    });
    
    this.distributionId = config.cloudfrontDistributionId || null;
    this.config = config;
    
    if (!this.distributionId) {
      console.warn(`[${config.stage}] CloudFront distribution ID not configured - cache invalidation will be skipped`);
    } else {
      console.log(`[${config.stage}] CloudFront service initialized with distribution: ${this.distributionId}`);
    }
  }

  async invalidateCache(paths: string[]): Promise<string | null> {
    if (!this.distributionId) {
      console.log('CloudFront distribution ID not configured, skipping cache invalidation', {
        stage: this.config.stage,
        paths
      });
      return null;
    }

    try {
      // Generate unique caller reference
      const callerReference = `lambda-${this.config.stage}-${Date.now()}-${Math.random().toString(36).substring(2, 11)}`;
      
      const command = new CreateInvalidationCommand({
        DistributionId: this.distributionId,
        InvalidationBatch: {
          Paths: {
            Quantity: paths.length,
            Items: paths
          },
          CallerReference: callerReference
        }
      });

      const response = await this.client.send(command);
      const invalidationId = response.Invalidation?.Id;

      console.log('Cache invalidation created successfully', {
        invalidationId,
        distributionId: this.distributionId,
        paths: paths,
        stage: this.config.stage,
        callerReference
      });
      
      return invalidationId || null;
    } catch (error) {
      console.error('Error creating cache invalidation:', error);
      throw new Error(`Failed to invalidate cache: ${error}`);
    }
  }

  async invalidateArticle(category: string, id: number, slug: string): Promise<string | null> {
    const paths = [
      `/static-site/${category}/${id}/${slug}/*`,
      `/static-site/${category}/${id}/${slug}/index.html`,
      `/static-site/`, // Homepage might include this article
      `/static-site/${category}/` // Category page might include this article
    ];

    console.log(`Invalidating cache for article ${id}`, {
      category,
      slug,
      paths: paths.length,
      note: 'Using full S3 paths with /static-site/ prefix'
    });

    return this.invalidateCache(paths);
  }

  async invalidateHomepage(): Promise<string | null> {
    const paths = [
      '/static-site/',
      '/static-site/index.html'
    ];

    console.log('Invalidating homepage cache with full S3 paths');
    return this.invalidateCache(paths);
  }

  async invalidateCategory(category: string): Promise<string | null> {
    const paths = [
      `/static-site/${category}/`,
      `/static-site/${category}/index.html`,
      `/static-site/${category}/*`
    ];

    console.log(`Invalidating cache for category: ${category} with full S3 paths`);
    return this.invalidateCache(paths);
  }

  async invalidateAll(): Promise<string | null> {
    const paths = ['/*'];
    
    console.warn(`Invalidating ALL cache for distribution ${this.distributionId}`, {
      stage: this.config.stage,
      warning: 'This may incur significant CloudFront costs'
    });
    
    return this.invalidateCache(paths);
  }

  /**
   * Check if CloudFront is configured
   */
  isConfigured(): boolean {
    return !!this.distributionId;
  }

  /**
   * Get distribution info for debugging
   */
  getDistributionInfo(): { distributionId: string | null; configured: boolean; stage: string } {
    return {
      distributionId: this.distributionId,
      configured: this.isConfigured(),
      stage: this.config.stage
    };
  }
}