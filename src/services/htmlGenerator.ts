import * as Handlebars from 'handlebars';
import * as fs from 'fs';
import * as path from 'path';
import { Article, SEOTags, EnvironmentConfig, TemplateContext, StructuredContent, ContentBlock, ArticleImage } from '../types';
import { generateSEOTags } from '../utils/seo';
import { formatDate, truncateText, readingTimeFromContent } from '../utils/content';
import { toIndianISOString } from '../utils/timezone';

export class HtmlGenerator {
  private templates: Map<string, HandlebarsTemplateDelegate> = new Map();
  private config: EnvironmentConfig;
  private imageWarnings: string[] = []; // Track image warnings for response metadata

  constructor(config: EnvironmentConfig) {
    this.config = config;
    this.registerHelpers();
    this.loadTemplates();
  }

  /**
   * Get and clear image warnings for response metadata
   */
  public getImageWarnings(): string[] {
    const warnings = [...this.imageWarnings];
    this.imageWarnings = []; // Clear for next generation
    return warnings;
  }

  /**
   * Convert structured content to HTML
   */
  private convertContentToHTML(structuredContent: StructuredContent, images: ArticleImage[]): string {
    const imageMap = new Map(images.map(img => [img.id, img]));
    let html = '';

    structuredContent.blocks.forEach((block, index) => {
      // Add the content block
      html += this.renderContentBlock(block);

      // Check if there's an image to insert after this block
      const imagePosition = structuredContent.imagePositions?.find(pos => pos.afterBlock === index);
      if (imagePosition && imageMap.has(imagePosition.imageId)) {
        const image = imageMap.get(imagePosition.imageId)!;
        html += this.renderImage(image);
      }
    });

    return html;
  }

  /**
   * Render a single content block to HTML with semantic markup
   */
  private renderContentBlock(block: ContentBlock): string {
    switch (block.type) {
      case 'paragraph':
        // Add proper paragraph with good readability
        return `<p class="article-paragraph">${this.escapeHtml(block.content)}</p>\n`;

      case 'heading':
        const level = block.level || 2;
        // Ensure proper heading hierarchy for SEO
        const headingId = this.generateHeadingId(block.content);
        return `<h${level} id="${headingId}">${this.escapeHtml(block.content)}</h${level}>\n`;

      case 'list':
        // Handle both lowercase (Lambda format) and capitalized (.NET format)
        const isOrdered = block.listType?.toLowerCase() === 'ordered';
        const tag = isOrdered ? 'ol' : 'ul';
        const items = block.content.split('\n').map(item =>
          `  <li>${this.escapeHtml(item.trim())}</li>`
        ).join('\n');
        return `<${tag} class="article-list">\n${items}\n</${tag}>\n`;

      case 'quote':
        // Use proper blockquote with cite for better SEO
        return `<blockquote class="article-quote">
  <p>${this.escapeHtml(block.content)}</p>
</blockquote>\n`;

      case 'code':
        // Add proper code block with language for syntax highlighting
        const lang = block.language ? ` class="language-${block.language}"` : '';
        const dataLang = block.language ? ` data-lang="${block.language}"` : '';
        return `<div class="code-block"${dataLang}>
  <pre><code${lang}>${this.escapeHtml(block.content)}</code></pre>
</div>\n`;

      default:
        return `<p class="article-paragraph">${this.escapeHtml(block.content)}</p>\n`;
    }
  }

  /**
   * Generate SEO-friendly heading IDs for anchor links
   */
  private generateHeadingId(text: string): string {
    return text
      .toLowerCase()
      .replace(/[^a-z0-9\s-]/g, '')
      .replace(/\s+/g, '-')
      .replace(/-+/g, '-')
      .substring(0, 50);
  }

  /**
   * Render an image to HTML with SEO optimizations and graceful error handling
   */
  private renderImage(image: ArticleImage): string {
    // Graceful handling for missing/invalid CDN URLs - LOG WARNINGS, DON'T THROW ERRORS
    if (!image.cdnUrl || !this.isValidImageUrl(image.cdnUrl)) {
      const warningMsg = `Invalid or missing CDN URL for image ${image.id}: ${image.cdnUrl}`;
      console.warn(warningMsg); // CloudWatch warning log
      this.imageWarnings.push(`Image ${image.id}: Invalid CDN URL`);
      return this.renderPlaceholderImage(image);
    }

    // Ensure alt text is meaningful for SEO
    const altText = this.escapeHtml(image.alt || 'Article image');

    // Add caption for better context (good for SEO)
    const caption = image.caption ?
      `\n  <figcaption>${this.escapeHtml(image.caption)}</figcaption>` : '';

    // Generate srcset for responsive images (better Core Web Vitals)
    const srcset = this.generateSrcSet(image.cdnUrl, image.width);

    // Use native lazy loading for better performance
    // Include width/height to prevent CLS (Cumulative Layout Shift)
    return `<figure class="article-image">
  <img src="${image.cdnUrl}"
       srcset="${srcset}"
       sizes="(max-width: 768px) 100vw, (max-width: 1200px) 80vw, 800px"
       alt="${altText}"
       width="${image.width}"
       height="${image.height}"
       loading="lazy"
       decoding="async"
       onerror="this.style.display='none'; this.nextElementSibling?.remove();">${caption}
</figure>\n`;
  }

  /**
   * Validate if the image URL is potentially valid
   */
  private isValidImageUrl(url: string): boolean {
    try {
      const parsedUrl = new URL(url);
      const validExtensions = ['.jpg', '.jpeg', '.png', '.webp', '.gif', '.svg'];
      const pathname = parsedUrl.pathname.toLowerCase();

      // Check if URL has valid protocol and potentially valid image extension
      return (parsedUrl.protocol === 'https:' || parsedUrl.protocol === 'http:') &&
             (validExtensions.some(ext => pathname.includes(ext)) ||
              parsedUrl.searchParams.has('w') || // CDN resize parameter
              pathname.includes('/images/') || // Common CDN path
              parsedUrl.hostname.includes('cdn') || // CDN domain
              parsedUrl.hostname.includes('cloudfront')); // AWS CloudFront
    } catch {
      return false;
    }
  }

  /**
   * Render a placeholder when image is missing or invalid
   */
  private renderPlaceholderImage(image: ArticleImage): string {
    const altText = this.escapeHtml(image.alt || 'Article image');
    const caption = image.caption ?
      `\n  <figcaption>${this.escapeHtml(image.caption)} <em>(Image unavailable)</em></figcaption>` : '';

    // Use a placeholder service or local placeholder
    const placeholderUrl = `https://via.placeholder.com/${image.width}x${image.height}/f0f0f0/666666?text=Image+Unavailable`;

    return `<figure class="article-image article-image--placeholder">
  <img src="${placeholderUrl}"
       alt="${altText}"
       width="${image.width}"
       height="${image.height}"
       loading="lazy"
       style="opacity: 0.6; border: 2px dashed #ccc;">${caption}
</figure>\n`;
  }

  /**
   * Generate srcset for responsive images
   */
  private generateSrcSet(cdnUrl: string, originalWidth: number): string {
    // Generate multiple sizes for responsive loading
    const sizes = [400, 800, 1200, 1600];
    const srcsetEntries: string[] = [];

    sizes.forEach(size => {
      if (size <= originalWidth) {
        // Assuming CDN supports width parameter (common with CloudFront + Lambda@Edge)
        const resizedUrl = cdnUrl.includes('?') ?
          `${cdnUrl}&w=${size}` : `${cdnUrl}?w=${size}`;
        srcsetEntries.push(`${resizedUrl} ${size}w`);
      }
    });

    // Add original size
    srcsetEntries.push(`${cdnUrl} ${originalWidth}w`);

    return srcsetEntries.join(', ');
  }

  /**
   * Escape HTML special characters
   */
  private escapeHtml(text: string): string {
    const escapeMap: Record<string, string> = {
      '&': '&amp;',
      '<': '&lt;',
      '>': '&gt;',
      '"': '&quot;',
      "'": '&#39;'
    };
    return text.replace(/[&<>"']/g, char => escapeMap[char]);
  }

  /**
   * Get featured image from article
   */
  private getFeaturedImage(article: Article): ArticleImage | undefined {
    if (!article.featuredImageId || !article.imageMetadata?.images) {
      return undefined;
    }
    return article.imageMetadata.images.find(img => img.id === article.featuredImageId);
  }

  private registerHelpers(): void {
    // Date formatting helper
    Handlebars.registerHelper('formatDate', (date: string, format?: string) => {
      return formatDate(date, format);
    });

    // Text truncation helper
    Handlebars.registerHelper('truncate', (text: string, length: number) => {
      return truncateText(text, length);
    });

    // Reading time helper
    Handlebars.registerHelper('readingTime', (content: string) => {
      return readingTimeFromContent(content);
    });

    // URL generation helper
    Handlebars.registerHelper('articleUrl', (category: string, id: number, slug: string) => {
      return `/${category}/${id}/${slug}/`;
    });

    // CDN URL helper
    Handlebars.registerHelper('cdnUrl', (path: any) => {
      if (!path || typeof path !== 'string') {
        console.warn('cdnUrl helper called with non-string path:', typeof path, path);
        return `https://${this.config.cdnDomain}/`;
      }
      const cleanPath = path.startsWith('/') ? path.substring(1) : path;
      return `https://${this.config.cdnDomain}/${cleanPath}`;
    });

    // Site URL helper
    Handlebars.registerHelper('siteUrl', (path: any = '') => {
      if (path && typeof path !== 'string') {
        console.warn('siteUrl helper called with non-string path:', typeof path, path);
        path = '';
      }
      const cleanPath = path.startsWith('/') ? path : `/${path}`;
      return `https://${this.config.siteDomain}${cleanPath}`;
    });

    // JSON stringification helper
    Handlebars.registerHelper('json', (context: any) => {
      return JSON.stringify(context);
    });

    // Conditional helper
    Handlebars.registerHelper('ifEquals', function(this: any, arg1: any, arg2: any, options: any) {
      return (arg1 === arg2) ? options.fn(this) : options.inverse(this);
    });

    // Unless equals helper (opposite of ifEquals)
    Handlebars.registerHelper('unless', function(this: any, conditional: any, options: any) {
      return !conditional ? options.fn(this) : options.inverse(this);
    });

    // Loop with index helper
    Handlebars.registerHelper('forEachWithIndex', function(array: any[], options: any) {
      let result = '';
      for (let i = 0; i < array.length; i++) {
        result += options.fn({ ...array[i], index: i });
      }
      return result;
    });

    // Array slice helper for pagination
    Handlebars.registerHelper('slice', function(array: any[], start: number, end: number) {
      if (!Array.isArray(array)) return [];
      return array.slice(start, end);
    });

    // Category display name helper
    Handlebars.registerHelper('categoryDisplayName', (category: string) => {
      const categoryMap: Record<string, string> = {
        'mobile-gaming': 'Mobile Gaming',
        'pc-gaming': 'PC Gaming',
        'console-gaming': 'Console Gaming',
        'esports': 'Esports',
        'reviews': 'Game Reviews',
        'news': 'Gaming News',
        'indie-games': 'Indie Games',
        'hardware': 'Gaming Hardware',
        'industry': 'Gaming Industry'
      };
      
      return categoryMap[category] || category.replace(/-/g, ' ').replace(/\b\w/g, l => l.toUpperCase());
    });

    // Status detection helpers using timestamps
    // Status detection helpers using timestamps (standalone functions)
    Handlebars.registerHelper('getArticleStatus', (article: Article) => {
      if (!article.publishedAt) return 'draft';

      const updatedAt = new Date(article.updatedAt);
      const publishedAt = new Date(article.publishedAt);
      const deletedAt = article.deletedAt ? new Date(article.deletedAt) : null;

      let mostRecent = publishedAt;
      let status = 'published';

      if (deletedAt && deletedAt > mostRecent) {
        mostRecent = deletedAt;
        status = 'deleted';
      }

      if (updatedAt > mostRecent) {
        status = 'draft';
      }

      return status;
    });

    Handlebars.registerHelper('hasUnpublishedChanges', (article: Article) => {
      if (!article.publishedAt) return false;
      return new Date(article.updatedAt) > new Date(article.publishedAt);
    });

    Handlebars.registerHelper('hasChangesAfterDeletion', (article: Article) => {
      if (!article.deletedAt) return false;
      return new Date(article.updatedAt) > new Date(article.deletedAt);
    });

    Handlebars.registerHelper('statusBadge', (article: Article) => {
      if (!article.publishedAt) return 'draft';

      const updatedAt = new Date(article.updatedAt);
      const publishedAt = new Date(article.publishedAt);
      const deletedAt = article.deletedAt ? new Date(article.deletedAt) : null;

      let mostRecent = publishedAt;
      let status = 'published';

      if (deletedAt && deletedAt > mostRecent) {
        mostRecent = deletedAt;
        status = 'deleted';
      }

      if (updatedAt > mostRecent) {
        status = 'draft';
      }

      return status;
    });

    // Environment config helpers
    Handlebars.registerHelper('siteName', () => this.config.siteName);
    Handlebars.registerHelper('siteDescription', () => this.config.siteDescription);
    Handlebars.registerHelper('siteLogoUrl', () => this.config.siteLogoUrl);
    Handlebars.registerHelper('twitterHandle', () => this.config.twitterHandle);
    Handlebars.registerHelper('stage', () => this.config.stage);
  }

  private loadTemplates(): void {
    try {
      // Load main templates - templates should be copied to dist during build
      const templatesDir = path.join(__dirname, '..', 'templates');
      
      const templateFiles = [
        'article.hbs',
        'homepage.hbs',
        'category.hbs'
      ];

      templateFiles.forEach(filename => {
        const templatePath = path.join(templatesDir, filename);
        if (fs.existsSync(templatePath)) {
          const templateContent = fs.readFileSync(templatePath, 'utf8');
          const templateName = path.basename(filename, '.hbs');
          this.templates.set(templateName, Handlebars.compile(templateContent));
          console.log(`Template loaded: ${templateName}`);
        } else {
          console.warn(`Template not found: ${templatePath}`);
        }
      });

      // Load partials
      const partialsDir = path.join(templatesDir, 'partials');
      if (fs.existsSync(partialsDir)) {
        const partialFiles = fs.readdirSync(partialsDir);
        partialFiles.forEach(filename => {
          if (filename.endsWith('.hbs')) {
            const partialPath = path.join(partialsDir, filename);
            const partialContent = fs.readFileSync(partialPath, 'utf8');
            const partialName = path.basename(filename, '.hbs');
            Handlebars.registerPartial(partialName, partialContent);
            console.log(`Partial loaded: ${partialName}`);
          }
        });
      }

      console.log(`Templates initialized: ${this.templates.size} templates, ${Object.keys(Handlebars.partials).length} partials`);
    } catch (error) {
      console.error('Error loading templates:', error);
      throw new Error(`Failed to load templates: ${error}`);
    }
  }

  async generateArticleHTML(article: Article): Promise<string> {
    try {
      const template = this.templates.get('article');
      if (!template) {
        throw new Error('Article template not found');
      }

      // Convert structured content to HTML
      const htmlContent = this.convertContentToHTML(
        article.content,
        article.imageMetadata?.images || []
      );

      // Get featured image
      const featuredImage = this.getFeaturedImage(article);

      // Create article with HTML content for template
      const articleForTemplate = {
        ...article,
        content: htmlContent, // Override structured content with HTML
        featuredImage // Add featured image for easier access
      };

      // Generate SEO tags using environment config
      const seoTags = generateSEOTags(articleForTemplate as any, this.config);

      // Prepare template context with version control information
      const context: TemplateContext = {
        article: articleForTemplate as any,
        seo: seoTags,
        site: {
          name: this.config.siteName,
          domain: this.config.siteDomain,
          cdnDomain: this.config.cdnDomain,
          description: this.config.siteDescription,
          logoUrl: this.config.siteLogoUrl,
          twitterHandle: this.config.twitterHandle
        },
        meta: {
          generatedAt: toIndianISOString(),
          generator: 'lambda-static-generator',
          stage: this.config.stage,
          version: process.env.npm_package_version || '1.2.0',
          articleContentVersion: article.contentVersion,
          sourceContentVersion: article.contentVersion,
          articleStatus: article.status // Use explicit status field
        },
        config: {
          stage: this.config.stage,
          nodeEnv: this.config.nodeEnv,
          logLevel: this.config.logLevel
        }
      };

      const html = template(context);

      console.log(`Article HTML generated successfully`, {
        articleId: article.id,
        title: article.title,
        contentVersion: article.contentVersion,
        currentStatus: article.status,
        publishedContentVersion: article.publishedContentVersion,
        generatedContentVersion: article.generatedContentVersion,
        htmlSize: Buffer.byteLength(html, 'utf8'),
        imagesInMetadata: article.imageMetadata?.totalImages || 0,
        hasUnpublishedChanges: article.publishedContentVersion !== article.contentVersion
      });

      return html;
    } catch (error) {
      console.error('Error generating article HTML:', error);
      throw new Error(`Failed to generate article HTML: ${error}`);
    }
  }

  async generateHomepageHTML(featuredArticles: Article[], recentArticles: Article[]): Promise<string> {
    try {
      const template = this.templates.get('homepage');
      if (!template) {
        throw new Error('Homepage template not found');
      }

      const context: TemplateContext = {
        featuredArticles,
        recentArticles,
        seo: {
          title: this.config.siteName,
          description: this.config.siteDescription,
          keywords: this.config.defaultKeywords,
          canonicalUrl: `https://${this.config.siteDomain}/`,
          ogTitle: this.config.siteName,
          ogDescription: this.config.siteDescription,
          ogImage: this.config.siteLogoUrl,
          ogUrl: `https://${this.config.siteDomain}/`,
          twitterCard: 'summary',
          twitterTitle: this.config.siteName,
          twitterDescription: this.config.siteDescription,
          twitterImage: this.config.siteLogoUrl
        },
        site: {
          name: this.config.siteName,
          domain: this.config.siteDomain,
          cdnDomain: this.config.cdnDomain,
          description: this.config.siteDescription,
          logoUrl: this.config.siteLogoUrl,
          twitterHandle: this.config.twitterHandle
        },
        meta: {
          generatedAt: toIndianISOString(),
          generator: 'lambda-static-generator',
          stage: this.config.stage,
          version: process.env.npm_package_version || '1.2.0'
        }
      };

      const html = template(context);
      
      console.log('Homepage HTML generated successfully', {
        featuredArticles: featuredArticles.length,
        recentArticles: recentArticles.length,
        htmlSize: Buffer.byteLength(html, 'utf8'),
        stage: this.config.stage
      });

      return html;
    } catch (error) {
      console.error('Error generating homepage HTML:', error);
      throw new Error(`Failed to generate homepage HTML: ${error}`);
    }
  }

  async generateCategoryHTML(category: string, articles: Article[]): Promise<string> {
    try {
      const template = this.templates.get('category');
      if (!template) {
        throw new Error('Category template not found');
      }

      const categoryTitle = category.replace(/-/g, ' ').replace(/\b\w/g, l => l.toUpperCase());

      const context: TemplateContext = {
        category,
        categoryTitle,
        articles,
        seo: {
          title: `${categoryTitle} News${this.config.defaultMetaTitleSuffix}`,
          description: `Latest ${categoryTitle.toLowerCase()} news, updates, and insights from the gaming world.`,
          keywords: `${category}, gaming news, ${categoryTitle.toLowerCase()}`,
          canonicalUrl: `https://${this.config.siteDomain}/${category}/`,
          ogTitle: `${categoryTitle} Gaming News`,
          ogDescription: `Latest ${categoryTitle.toLowerCase()} news, updates, and insights from the gaming world.`,
          ogImage: this.config.siteLogoUrl,
          ogUrl: `https://${this.config.siteDomain}/${category}/`,
          twitterCard: 'summary',
          twitterTitle: `${categoryTitle} Gaming News`,
          twitterDescription: `Latest ${categoryTitle.toLowerCase()} news, updates, and insights from the gaming world.`,
          twitterImage: this.config.siteLogoUrl
        },
        site: {
          name: this.config.siteName,
          domain: this.config.siteDomain,
          cdnDomain: this.config.cdnDomain,
          description: this.config.siteDescription,
          logoUrl: this.config.siteLogoUrl,
          twitterHandle: this.config.twitterHandle
        },
        meta: {
          generatedAt: toIndianISOString(),
          generator: 'lambda-static-generator',
          stage: this.config.stage,
          version: process.env.npm_package_version || '1.2.0'
        }
      };

      const html = template(context);
      
      console.log(`Category HTML generated successfully`, {
        category,
        categoryTitle,
        articlesCount: articles.length,
        htmlSize: Buffer.byteLength(html, 'utf8'),
        stage: this.config.stage
      });

      return html;
    } catch (error) {
      console.error('Error generating category HTML:', error);
      throw new Error(`Failed to generate category HTML: ${error}`);
    }
  }

  async generate404HTML(): Promise<string> {
    try {
      // Simple 404 page without template dependency
      const html = `
<!DOCTYPE html>
<html lang="en">
<head>
    <meta charset="UTF-8">
    <meta name="viewport" content="width=device-width, initial-scale=1.0">
    <title>Page Not Found${this.config.defaultMetaTitleSuffix}</title>
    <meta name="description" content="The requested gaming news article could not be found. Browse our latest gaming content.">
    <meta name="robots" content="noindex, follow">
    <link rel="canonical" href="https://${this.config.siteDomain}/404.html">
    <style>
        body { 
            font-family: -apple-system, BlinkMacSystemFont, 'Segoe UI', Roboto, sans-serif; 
            margin: 0; 
            padding: 40px 20px; 
            text-align: center; 
            background: #1a1a1a; 
            color: #fff; 
        }
        .container { max-width: 600px; margin: 0 auto; }
        h1 { color: #ff6b35; margin-bottom: 20px; font-size: 2.5rem; }
        p { margin-bottom: 30px; line-height: 1.6; }
        a { color: #ff6b35; text-decoration: none; }
        a:hover { text-decoration: underline; }
        .logo { margin-bottom: 40px; }
        .logo h2 { color: #ff6b35; margin: 0; }
        .version-info { margin-top: 2rem; opacity: 0.6; font-size: 0.8rem; }
    </style>
</head>
<body>
    <div class="container">
        <div class="logo">
            <h2>${this.config.siteName}</h2>
        </div>
        <h1>Page Not Found</h1>
        <p>The gaming content you're looking for might have been moved or no longer exists.</p>
        <p><a href="https://${this.config.siteDomain}/">Return to Homepage</a> to discover the latest gaming news and updates.</p>
        <div class="version-info">
            <p><small>Generated on ${this.config.stage} environment</small></p>
            <p><small>Version: ${process.env.npm_package_version || '1.2.0'} | Generated: ${toIndianISOString()}</small></p>
        </div>
    </div>
</body>
</html>`;

      console.log('404 HTML generated successfully with version info');
      return html;
    } catch (error) {
      console.error('Error generating 404 HTML:', error);
      throw new Error(`Failed to generate 404 HTML: ${error}`);
    }
  }

  /**
   * Get template info for debugging
   */
  getTemplateInfo(): { templates: string[]; partials: string[]; config: any; versionControl: boolean } {
    return {
      templates: Array.from(this.templates.keys()),
      partials: Object.keys(Handlebars.partials),
      config: {
        siteName: this.config.siteName,
        stage: this.config.stage,
        domain: this.config.siteDomain,
        cdnDomain: this.config.cdnDomain,
        nodeEnv: this.config.nodeEnv
      },
      versionControl: true
    };
  }
}