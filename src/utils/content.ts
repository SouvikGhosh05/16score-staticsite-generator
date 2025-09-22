import { ReadingTimeResult, StructuredContent, ContentBlock } from '../types';

/**
 * Format date for display in Indian timezone
 */
export function formatDate(dateString: string, format: string = 'long'): string {
  // Import the formatIndianDate function from timezone utility
  const { formatIndianDate } = require('../utils/timezone');
  return formatIndianDate(dateString, format);
}

/**
 * Get relative time (e.g., "2 days ago") - now handled by timezone utility
 */
function getRelativeTime(date: Date): string {
  const { formatIndianDate } = require('../utils/timezone');
  return formatIndianDate(date.toISOString(), 'relative');
}

/**
 * Truncate text to specified length with ellipsis
 */
export function truncateText(text: string, maxLength: number): string {
  if (!text || text.length <= maxLength) {
    return text || '';
  }
  
  // Find the last space before maxLength to avoid cutting words
  const truncated = text.slice(0, maxLength);
  const lastSpaceIndex = truncated.lastIndexOf(' ');
  
  if (lastSpaceIndex > maxLength * 0.8) {
    return truncated.slice(0, lastSpaceIndex) + '...';
  }
  
  return truncated + '...';
}

/**
 * Calculate reading time from content
 */
export function readingTimeFromContent(content: string): ReadingTimeResult {
  if (!content) {
    return { minutes: 1, text: '1 min read' };
  }

  // Remove HTML tags and extra whitespace
  const plainText = content
    .replace(/<[^>]*>/g, ' ') // Remove HTML tags
    .replace(/\s+/g, ' ') // Collapse whitespace
    .trim();

  // Average reading speed: 200-250 words per minute (using 225)
  const wordsPerMinute = 225;
  const wordCount = plainText.split(' ').filter(word => word.length > 0).length;
  const minutes = Math.max(1, Math.ceil(wordCount / wordsPerMinute));

  return {
    minutes,
    text: `${minutes} min read`
  };
}

/**
 * Extract plain text from HTML content
 */
export function stripHtml(html: string): string {
  if (!html) return '';
  
  return html
    .replace(/<script\b[^<]*(?:(?!<\/script>)<[^<]*)*<\/script>/gi, '') // Remove scripts
    .replace(/<style\b[^<]*(?:(?!<\/style>)<[^<]*)*<\/style>/gi, '') // Remove styles
    .replace(/<[^>]*>/g, ' ') // Remove HTML tags
    .replace(/\s+/g, ' ') // Collapse whitespace
    .trim();
}

/**
 * Generate excerpt from content if not provided
 */
export function generateExcerpt(content: string, maxLength: number = 160): string {
  const plainText = stripHtml(content);
  return truncateText(plainText, maxLength);
}

/**
 * Clean and validate slug
 */
export function sanitizeSlug(slug: string): string {
  return slug
    .toLowerCase()
    .replace(/[^a-z0-9-]/g, '-') // Replace non-alphanumeric with dashes
    .replace(/-+/g, '-') // Collapse multiple dashes
    .replace(/^-|-$/g, ''); // Remove leading/trailing dashes
}

/**
 * Format category for display
 */
export function formatCategoryName(category: string): string {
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
  
  return categoryMap[category] || category
    .replace(/-/g, ' ')
    .replace(/\b\w/g, l => l.toUpperCase());
}

/**
 * Generate URL-friendly article path
 */
export function generateArticleUrl(category: string, id: number, slug: string): string {
  const cleanCategory = sanitizeSlug(category);
  const cleanSlug = sanitizeSlug(slug);
  return `/${cleanCategory}/${id}/${cleanSlug}/`;
}

/**
 * Validate article data
 */
export function validateArticleData(article: any): string[] {
  const errors: string[] = [];
  
  if (!article.id || typeof article.id !== 'number') {
    errors.push('Article ID is required and must be a number');
  }
  
  if (!article.title || typeof article.title !== 'string' || article.title.trim().length === 0) {
    errors.push('Article title is required');
  }
  
  if (!article.content || typeof article.content !== 'string' || article.content.trim().length === 0) {
    errors.push('Article content is required');
  }
  
  if (!article.slug || typeof article.slug !== 'string' || article.slug.trim().length === 0) {
    errors.push('Article slug is required');
  }
  
  if (!article.category || typeof article.category !== 'string' || article.category.trim().length === 0) {
    errors.push('Article category is required');
  }
  
  
  return errors;
}

/**
 * Generate meta description from content
 */
export function generateMetaDescription(content: string, excerpt?: string): string {
  if (excerpt && excerpt.length > 10) {
    return truncateText(excerpt, 155);
  }
  
  const plainText = stripHtml(content);
  return truncateText(plainText, 155);
}

/**
 * Extract plain text from structured content
 */
export function extractTextFromStructuredContent(structuredContent: StructuredContent): string {
  return structuredContent.blocks
    .map(block => block.content)
    .join(' ');
}

/**
 * Calculate reading time from structured content
 */
export function readingTimeFromStructuredContent(structuredContent: StructuredContent): ReadingTimeResult {
  const plainText = extractTextFromStructuredContent(structuredContent);

  // Average reading speed: 200-250 words per minute (using 225)
  const wordsPerMinute = 225;
  const wordCount = plainText.split(' ').filter(word => word.length > 0).length;
  const minutes = Math.max(1, Math.ceil(wordCount / wordsPerMinute));

  return {
    minutes,
    text: `${minutes} min read`
  };
}

/**
 * Extract keywords from content (simple implementation)
 */
export function extractKeywords(title: string, content: string, category: string): string[] {
  const commonWords = new Set([
    'the', 'a', 'an', 'and', 'or', 'but', 'in', 'on', 'at', 'to', 'for', 'of', 'with', 
    'by', 'is', 'are', 'was', 'were', 'be', 'been', 'have', 'has', 'had', 'will', 'would',
    'could', 'should', 'this', 'that', 'these', 'those', 'i', 'you', 'he', 'she', 'it',
    'we', 'they', 'me', 'him', 'her', 'us', 'them', 'my', 'your', 'his', 'her', 'its',
    'our', 'their', 'can', 'not', 'no', 'yes'
  ]);

  const text = `${title} ${stripHtml(content)}`.toLowerCase();
  const words = text.match(/\b[a-z]{3,}\b/g) || [];
  
  const wordCount = new Map<string, number>();
  words.forEach(word => {
    if (!commonWords.has(word)) {
      wordCount.set(word, (wordCount.get(word) || 0) + 1);
    }
  });

  const sortedWords = Array.from(wordCount.entries())
    .sort(([,a], [,b]) => b - a)
    .slice(0, 10)
    .map(([word]) => word);

  return [category.replace(/-/g, ' '), ...sortedWords];
}