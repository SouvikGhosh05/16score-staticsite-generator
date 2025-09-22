import { S3Client, PutObjectCommand, DeleteObjectCommand } from '@aws-sdk/client-s3';
import { S3Metadata, EnvironmentConfig } from '../types';
import { toIndianISOString } from '../utils/timezone';

export class S3Service {
  private client: S3Client;
  private staticBucketName: string;
  private config: EnvironmentConfig;

  constructor(config: EnvironmentConfig) {
    this.client = new S3Client({
      region: config.s3Region
    });
    this.staticBucketName = config.s3BucketStatic;
    this.config = config;

    if (!this.staticBucketName) {
      throw new Error('S3_BUCKET_STATIC environment variable is required');
    }

    console.log(`S3 service initialized for static HTML files`, {
      staticBucket: this.staticBucketName,
      region: config.s3Region,
      stage: config.stage
    });
  }

  async uploadHTML(
    key: string,
    htmlContent: string,
    metadata: S3Metadata = {}
  ): Promise<void> {
    try {
      const command = new PutObjectCommand({
        Bucket: this.staticBucketName,
        Key: key,
        Body: htmlContent,
        ContentType: 'text/html; charset=utf-8',
        CacheControl: 'public, max-age=3600', // 1 hour cache for HTML
        Metadata: {
          ...metadata,
          'content-type': 'html',
          'uploaded-at': toIndianISOString(),
          'managed-by': 'lambda-static-generator',
          'stage': this.config.stage
        }
      });

      await this.client.send(command);
      console.log(`Static HTML uploaded successfully to s3://${this.staticBucketName}/${key}`, {
        size: Buffer.byteLength(htmlContent, 'utf8'),
        stage: this.config.stage,
        path: key.startsWith('static-site/') ? 'static-site' : 'other'
      });
    } catch (error) {
      console.error('Error uploading HTML to S3:', error);
      throw new Error(`Failed to upload HTML: ${error}`);
    }
  }


  async deleteHTML(key: string): Promise<void> {
    try {
      const command = new DeleteObjectCommand({
        Bucket: this.staticBucketName,
        Key: key
      });

      await this.client.send(command);
      console.log(`HTML deleted successfully from s3://${this.staticBucketName}/${key}`);
    } catch (error) {
      console.error('Error deleting HTML from S3:', error);
      throw new Error(`Failed to delete HTML: ${error}`);
    }
  }



  /**
   * Get static site URL (for live content)
   */
  getStaticUrl(key: string): string {
    return `https://${this.staticBucketName}.s3.amazonaws.com/${key}`;
  }

  /**
   * Get CDN URL for static content (if CloudFront is configured)
   */
  getCdnUrl(key: string): string {
    if (this.config.cdnDomain) {
      return `https://${this.config.cdnDomain}/${key}`;
    }

    // Fallback to direct S3 URL
    return this.getStaticUrl(key);
  }

  /**
   * Generate static site path structure
   * Format: static-site/{category}/{articleId}/{slug}/index.html
   */
  generateStaticSitePath(category: string, articleId: number, slug: string): string {
    return `static-site/${category}/${articleId}/${slug}/index.html`;
  }

  /**
   * Generate content version path for historical storage
   * Format: static-site-versions/{category}/{articleId}/{contentVersion}/index.html
   */
  generateVersionedPath(category: string, articleId: number, slug: string, contentVersion: number): string {
    return `static-site-versions/${category}/${articleId}/${contentVersion}/${slug}/index.html`;
  }

  /**
   * Get bucket info for debugging
   */
  getBucketInfo(): { staticBucket: string; cdnDomain: string; region: string } {
    return {
      staticBucket: this.staticBucketName,
      cdnDomain: this.config.cdnDomain,
      region: this.config.s3Region
    };
  }
}