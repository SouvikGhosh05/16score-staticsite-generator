import { Article, SEOTags, EnvironmentConfig } from '../types';
import { generateMetaDescription, extractKeywords, truncateText, extractTextFromStructuredContent, formatCategoryName } from './content';

/**
 * Generate comprehensive SEO tags for an article
 */
export function generateSEOTags(article: Article, config: EnvironmentConfig): SEOTags {
  const articleUrl = `https://${config.siteDomain}/${article.category}/${article.id}/${article.slug}/`;
  
  // Meta title (with fallback)
  const metaTitle = article.metaTitle || 
    `${article.title}${config.defaultMetaTitleSuffix}`;
  
  // Meta description (with multiple fallbacks)
  const plainTextContent = typeof article.content === 'string' ?
    article.content : extractTextFromStructuredContent(article.content);
  const metaDescription = article.metaDescription ||
    generateMetaDescription(plainTextContent, article.excerpt);
  
  // Keywords (combine custom keywords with extracted ones)
  const customKeywords = article.keywords || [];
  const extractedKeywords = extractKeywords(article.title, plainTextContent, article.category);
  const allKeywords = [...new Set([...customKeywords, ...extractedKeywords])];
  const keywordsString = allKeywords.slice(0, 10).join(', ');
  
  // Open Graph title (slightly different from meta title)
  const ogTitle = article.metaTitle || article.title;
  
  // Featured image for social sharing
  const featuredImage = article.featuredImageId && article.imageMetadata?.images ?
    article.imageMetadata.images.find(img => img.id === article.featuredImageId) : undefined;
  const ogImage = featuredImage?.cdnUrl || config.siteLogoUrl;
  
  // Twitter card type based on image availability
  const twitterCard = featuredImage ? 'summary_large_image' : 'summary';
  
  // Generate structured data (JSON-LD)
  const structuredData = generateArticleStructuredData(article, config, articleUrl, plainTextContent, featuredImage);

  return {
    title: metaTitle,
    description: metaDescription,
    keywords: keywordsString,
    canonicalUrl: articleUrl,
    
    // Open Graph tags
    ogTitle: truncateText(ogTitle, 60),
    ogDescription: truncateText(metaDescription, 155),
    ogImage: ogImage,
    ogUrl: articleUrl,
    
    // Twitter Card tags
    twitterCard,
    twitterTitle: truncateText(ogTitle, 70),
    twitterDescription: truncateText(metaDescription, 200),
    twitterImage: ogImage,
    
    // Structured data
    structuredData: JSON.stringify(structuredData, null, 2)
  };
}

/**
 * Generate JSON-LD structured data for article
 */
function generateArticleStructuredData(
  article: Article,
  config: EnvironmentConfig,
  articleUrl: string,
  plainTextContent: string,
  featuredImage?: any
): object {
  const publishedDate = article.publishedAt || article.createdAt;
  const modifiedDate = article.updatedAt;
  
  const structuredData: any = {
    "@context": "https://schema.org",
    "@type": "NewsArticle",
    "headline": article.title,
    "description": article.metaDescription || generateMetaDescription(plainTextContent, article.excerpt),
    "url": articleUrl,
    "datePublished": publishedDate,
    "dateModified": modifiedDate,
    "author": {
      "@type": "Organization",
      "name": config.siteName,
      "url": `https://${config.siteDomain}`
    },
    "publisher": {
      "@type": "Organization",
      "name": config.siteName,
      "url": `https://${config.siteDomain}`,
      "logo": {
        "@type": "ImageObject",
        "url": config.siteLogoUrl
      }
    },
    "mainEntityOfPage": {
      "@type": "WebPage",
      "@id": articleUrl
    },
    "articleSection": article.category,
    "keywords": article.keywords ? article.keywords.join(', ') : extractKeywords(article.title, plainTextContent, article.category).join(', ')
  };

  // Add featured image if available (required for rich results)
  if (featuredImage) {
    structuredData.image = {
      "@type": "ImageObject",
      "url": featuredImage.cdnUrl,
      "width": featuredImage.width,
      "height": featuredImage.height,
      "caption": featuredImage.alt || article.title
    };
  } else {
    // Fallback to logo if no featured image (Google requires an image)
    structuredData.image = {
      "@type": "ImageObject",
      "url": config.siteLogoUrl,
      "width": 1200,
      "height": 630
    };
  }

  // Add breadcrumb for better SEO
  structuredData.breadcrumb = {
    "@type": "BreadcrumbList",
    "itemListElement": [
      {
        "@type": "ListItem",
        "position": 1,
        "name": "Home",
        "item": `https://${config.siteDomain}`
      },
      {
        "@type": "ListItem",
        "position": 2,
        "name": formatCategoryName(article.category),
        "item": `https://${config.siteDomain}/${article.category}`
      },
      {
        "@type": "ListItem",
        "position": 3,
        "name": article.title,
        "item": articleUrl
      }
    ]
  };

  // Add article body for rich snippets
  structuredData.articleBody = plainTextContent.slice(0, 1500); // First 1500 chars

  return structuredData;
}

/**
 * Generate SEO tags for homepage
 */
export function generateHomepageSEO(config: EnvironmentConfig): SEOTags {
  const homepageUrl = `https://${config.siteDomain}/`;
  
  return {
    title: `${config.siteName} - ${config.siteDescription}`,
    description: config.siteDescription,
    keywords: config.defaultKeywords,
    canonicalUrl: homepageUrl,
    
    ogTitle: config.siteName,
    ogDescription: config.siteDescription,
    ogImage: config.siteLogoUrl,
    ogUrl: homepageUrl,
    
    twitterCard: 'summary',
    twitterTitle: config.siteName,
    twitterDescription: config.siteDescription,
    twitterImage: config.siteLogoUrl,
    
    structuredData: JSON.stringify({
      "@context": "https://schema.org",
      "@type": "WebSite",
      "name": config.siteName,
      "description": config.siteDescription,
      "url": homepageUrl,
      "publisher": {
        "@type": "Organization",
        "name": config.siteName,
        "url": homepageUrl,
        "logo": {
          "@type": "ImageObject",
          "url": config.siteLogoUrl
        }
      },
      "potentialAction": {
        "@type": "SearchAction",
        "target": `${homepageUrl}search?q={search_term_string}`,
        "query-input": "required name=search_term_string"
      }
    }, null, 2)
  };
}

/**
 * Generate SEO tags for category pages
 */
export function generateCategorySEO(
  category: string, 
  config: EnvironmentConfig, 
  articlesCount: number = 0
): SEOTags {
  const categoryTitle = category.replace(/-/g, ' ').replace(/\b\w/g, l => l.toUpperCase());
  const categoryUrl = `https://${config.siteDomain}/${category}/`;
  
  const title = `${categoryTitle} News${config.defaultMetaTitleSuffix}`;
  const description = `Latest ${categoryTitle.toLowerCase()} news, reviews, and insights from the gaming world.${articlesCount ? ` Browse ${articlesCount} articles.` : ''}`;
  const keywords = `${category}, gaming news, ${categoryTitle.toLowerCase()}, ${config.defaultKeywords}`;

  return {
    title,
    description,
    keywords,
    canonicalUrl: categoryUrl,
    
    ogTitle: `${categoryTitle} Gaming News`,
    ogDescription: description,
    ogImage: config.siteLogoUrl,
    ogUrl: categoryUrl,
    
    twitterCard: 'summary',
    twitterTitle: `${categoryTitle} Gaming News`,
    twitterDescription: truncateText(description, 200),
    twitterImage: config.siteLogoUrl,
    
    structuredData: JSON.stringify({
      "@context": "https://schema.org",
      "@type": "CollectionPage",
      "name": `${categoryTitle} News`,
      "description": description,
      "url": categoryUrl,
      "publisher": {
        "@type": "Organization",
        "name": config.siteName,
        "url": `https://${config.siteDomain}`,
        "logo": {
          "@type": "ImageObject",
          "url": config.siteLogoUrl
        }
      },
      "mainEntity": {
        "@type": "ItemList",
        "name": `${categoryTitle} Articles`,
        "numberOfItems": articlesCount
      }
    }, null, 2)
  };
}

/**
 * Validate and clean SEO data
 */
export function validateSEOTags(seoTags: SEOTags): { valid: boolean; warnings: string[] } {
  const warnings: string[] = [];
  
  // Title validation
  if (seoTags.title.length > 60) {
    warnings.push(`Meta title is ${seoTags.title.length} characters (recommended: 50-60)`);
  }
  if (seoTags.title.length < 30) {
    warnings.push(`Meta title is ${seoTags.title.length} characters (recommended: 50-60)`);
  }
  
  // Description validation
  if (seoTags.description.length > 160) {
    warnings.push(`Meta description is ${seoTags.description.length} characters (recommended: 150-160)`);
  }
  if (seoTags.description.length < 120) {
    warnings.push(`Meta description is ${seoTags.description.length} characters (recommended: 150-160)`);
  }
  
  // Keywords validation
  const keywordCount = seoTags.keywords.split(',').length;
  if (keywordCount > 10) {
    warnings.push(`Too many keywords (${keywordCount}). Recommended: 5-10`);
  }
  
  // URL validation
  if (!seoTags.canonicalUrl.startsWith('https://')) {
    warnings.push('Canonical URL should use HTTPS');
  }
  
  // Open Graph validation
  if (seoTags.ogTitle.length > 60) {
    warnings.push(`OG title is ${seoTags.ogTitle.length} characters (recommended: 40-60)`);
  }
  
  return {
    valid: warnings.length === 0,
    warnings
  };
}

/**
 * Generate robots meta tag based on article status
 */
export function generateRobotsTag(article: Article, config: EnvironmentConfig): string {
  // Use explicit status field
  if (article.status !== 'published') {
    return 'noindex, nofollow';
  }

  if (config.stage !== 'prod') {
    return 'noindex, follow'; // Allow crawling links but don't index on non-prod
  }

  return 'index, follow';
}