# 16Score Static Generator

A serverless static HTML generator for the 16Score gaming news platform. This Lambda function generates SEO-optimized static HTML pages from structured content stored in DynamoDB, featuring version control and editor-friendly content management.

[![TypeScript](https://img.shields.io/badge/TypeScript-007ACC?style=flat&logo=typescript&logoColor=white)](https://www.typescriptlang.org/)
[![AWS Lambda](https://img.shields.io/badge/AWS%20Lambda-FF9900?style=flat&logo=awslambda&logoColor=white)](https://aws.amazon.com/lambda/)
[![DynamoDB](https://img.shields.io/badge/DynamoDB-4053D6?style=flat&logo=amazondynamodb&logoColor=white)](https://aws.amazon.com/dynamodb/)

## 🏗️ Architecture Overview

```
.NET API (Content Management) → DynamoDB (Single Source of Truth) →
Lambda (HTML Generation) → S3 (Static Files) → CloudFront CDN → End Users
```

### System Components

- **.NET API**: Handles all CRUD operations, content management, and status updates
- **AWS Lambda**: Generates static HTML from structured content
- **DynamoDB**: Single source of truth with version tracking
- **S3**: Static site hosting with website configuration
- **CloudFront CDN**: Global content delivery and image optimization

## 🎯 Key Features

### ✨ Editor-Friendly Content Management
- **Structured Content**: No HTML knowledge required for editors
- **ContentBlock Arrays**: Text, images, headings, lists with semantic structure
- **Image Management**: .NET handles uploads, Lambda embeds CDN URLs
- **Version Tracking**: Content drift detection between drafts and published versions

### 🔄 Version Control System
- **Content Version**: Incremented by .NET when content changes
- **Generated Version**: Updated by Lambda when HTML is generated
- **Status Detection**: Explicit status fields (`draft`, `published`, `deleted`)
- **Admin Dashboard**: Shows which articles need republishing

### 🚀 SEO Optimization
- **Structured Data**: JSON-LD markup for search engines
- **Responsive Images**: Automatic srcset generation with lazy loading
- **Meta Tags**: Open Graph, Twitter Cards, and schema markup
- **Semantic HTML**: Proper heading hierarchy and accessibility

### ⚡ Performance & Scalability
- **Serverless Architecture**: Pay-per-execution with auto-scaling
- **Environment-Driven**: All configuration via `.env` file
- **CDN Integration**: Global content delivery with cache invalidation
- **Template Caching**: Handlebars templates optimized for performance

## 🚀 Quick Setup

### Prerequisites
- Node.js 18+
- AWS CLI configured
- Serverless Framework knowledge (optional)

### 1. Environment Configuration

Copy the environment template:
```bash
cp .env.example .env
```

Update `.env` with your values:
```bash
# Environment Configuration
STAGE=development
NODE_ENV=development
LOG_LEVEL=info

# AWS Configuration
AWS_REGION=us-east-1
LAMBDA_TIMEOUT=300
LAMBDA_MEMORY=1024

# DynamoDB Configuration
DYNAMO_TABLE=16score-articles
DYNAMO_REGION=us-east-1

# S3 Configuration
S3_BUCKET_STATIC=16score-static-html
S3_REGION=us-east-1

# CDN & Domain Configuration
CDN_DOMAIN=d1234567890abc.cloudfront.net
SITE_DOMAIN=www.16score.com
CLOUDFRONT_DISTRIBUTION_ID=E1234567890ABC

# Site Metadata
PROJECT_NAME=16Score
SITE_NAME=16Score
SITE_DESCRIPTION="Latest gaming news, reviews, and insights"
SITE_LOGO_URL=https://d1234567890abc.cloudfront.net/images/logo.png
TWITTER_HANDLE=@16score
DEFAULT_META_TITLE_SUFFIX=" | 16Score"
DEFAULT_KEYWORDS="gaming,news,reviews,esports,mobile gaming,pc gaming,console gaming"

# Local Development
OFFLINE_PORT=3000
OFFLINE_HOST=0.0.0.0
```

### 2. Install & Deploy

```bash
# Install dependencies
npm install

# Build TypeScript
npm run build

# Deploy to AWS
npm run deploy

# Test deployment
npm test
```

### 3. Local Development

```bash
# Start local server
npm run dev

# Test locally
curl -X POST http://localhost:3000/generate \
  -H "Content-Type: application/json" \
  -d '{"action": "get_version_info", "articleId": 123}'
```

## 📋 API Endpoints

### 1. HTML Generation
**POST `/generate`**

Generate static HTML from DynamoDB article:
```json
{
  "action": "generate_from_db",
  "articleId": 123,
  "triggerSource": "admin-panel",
  "adminUser": "editor@16score.com"
}
```

Response:
```json
{
  "success": true,
  "message": "Static HTML generated successfully",
  "url": "https://16score.com/mobile-gaming/123/test-article/",
  "generationTime": "2.45s",
  "versionInfo": {
    "articleId": 123,
    "contentVersion": 6,
    "generatedContentVersion": 6,
    "hasUngeneratedChanges": false,
    "status": "published"
  },
  "metadata": {
    "s3Key": "mobile-gaming/123/test-article/index.html",
    "htmlSize": 45678,
    "imagesFromCDN": 3
  }
}
```

### 2. Version Information
**GET `/version/{articleId}`**

Get version info for specific article:
```bash
GET /version/123
```

### 3. Version Check
**POST `/version/{articleId}/check`**

Check if article needs regeneration:
```json
{
  "expectedVersion": 5,
  "adminUser": "editor@16score.com"
}
```

## 📊 Data Model

### Article Structure
```typescript
interface Article {
  id: number;
  title: string;
  slug: string;
  category: string;
  excerpt?: string;

  // Editor-Friendly Structured Content
  content: StructuredContent;

  // Explicit Status Management
  status: 'draft' | 'published' | 'deleted';

  // Version Tracking
  contentVersion: number;              // Managed by .NET
  generatedContentVersion?: number;    // Managed by Lambda

  // Image Management (from .NET)
  images: ArticleImage[];
  featuredImage?: ArticleImage;

  // Timestamps
  createdAt: string;
  updatedAt: string;
  publishedAt?: string;

  // SEO & Metadata
  metaTitle?: string;
  metaDescription?: string;
  keywords?: string[];

  // Generation Metadata
  liveUrl?: string;
  lastGenerated?: string;
}

interface StructuredContent {
  blocks: ContentBlock[];
  imagePositions: { [blockIndex: number]: string }; // Maps block index to image ID
}

interface ContentBlock {
  type: 'paragraph' | 'heading' | 'list' | 'quote' | 'code';
  content: string;
  level?: number;     // For headings (1-6)
  listType?: 'bullet' | 'numbered'; // For lists
  language?: string;  // For code blocks
}

interface ArticleImage {
  id: string;
  originalUrl: string;
  optimizedUrl: string;
  thumbnailUrl: string;
  alt: string;
  width: number;
  height: number;
}
```

### DynamoDB Schema
```yaml
ArticlesTable:
  TableName: ${env:DYNAMO_TABLE}
  AttributeDefinitions:
    - AttributeName: id
      AttributeType: N
    - AttributeName: category
      AttributeType: S
    - AttributeName: updatedAt
      AttributeType: S
    - AttributeName: publishedAt
      AttributeType: S
  KeySchema:
    - AttributeName: id
      KeyType: HASH
  GlobalSecondaryIndexes:
    - IndexName: CategoryUpdatedIndex
      KeySchema:
        - AttributeName: category
          KeyType: HASH
        - AttributeName: updatedAt
          KeyType: RANGE
    - IndexName: PublishedAtIndex
      KeySchema:
        - AttributeName: category
          KeyType: HASH
        - AttributeName: publishedAt
          KeyType: RANGE
```

## 🔄 System Workflow

### 1. Content Creation (.NET API)
```csharp
// Editor creates/edits article with structured content
var article = new Article {
    Id = 123,
    Title = "Amazing Gaming News",
    Content = new StructuredContent {
        Blocks = [
            { Type = "heading", Content = "Breaking News", Level = 1 },
            { Type = "paragraph", Content = "Latest gaming update..." },
            { Type = "list", Content = "Feature 1\nFeature 2", ListType = "bullet" }
        ],
        ImagePositions = { { 1, "img-123" } } // Insert image after block 1
    },
    Status = "draft",
    ContentVersion = 1,
    Images = cdnImages // Managed by .NET
};

await dynamoService.SaveArticleAsync(article);
```

### 2. Publishing Workflow (.NET → Lambda)
```csharp
// .NET API publishes article
article.Status = "published";
article.PublishedAt = DateTime.UtcNow;
await dynamoService.SaveArticleAsync(article);

// Trigger Lambda for HTML generation
var lambdaPayload = new {
    action = "generate_from_db",
    articleId = article.Id,
    triggerSource = "admin-panel",
    adminUser = currentUser
};

await httpClient.PostAsync(lambdaEndpoint, JsonContent.Create(lambdaPayload));
```

### 3. HTML Generation (Lambda)
```typescript
// Lambda processes structured content
const article = await dynamoService.getArticle(articleId);

// Convert structured content to semantic HTML
const htmlContent = htmlGenerator.convertContentToHTML(
    article.content,
    article.images
);

// Generate SEO-optimized HTML page
const fullHtml = await htmlGenerator.generateArticleHTML(article, {
    siteUrl: config.siteDomain,
    cdnUrl: config.cdnDomain,
    metadata: seoUtils.generateMetadata(article)
});

// Upload to S3 and update version
await s3Service.uploadHtml(article.slug, fullHtml);
await dynamoService.updateGenerationMetadata(articleId, {
    generatedContentVersion: article.contentVersion,
    lastGenerated: new Date().toISOString(),
    liveUrl: generatedUrl
});
```

### 4. Admin Dashboard Integration
```typescript
// Frontend checks which articles need republishing
const needsRepublish = article.contentVersion > (article.generatedContentVersion || 0);

if (needsRepublish) {
    // Show notification: "Article has unpublished changes"
    showNotification(`Article "${article.title}" needs republishing`);
} else {
    // Show status: "Published content is current"
    showStatus("Current");
}
```

## 🎨 Template System

### Handlebars Templates
Located in `src/templates/`:
- `article.hbs` - Main article page template
- `homepage.hbs` - Homepage with article listings
- `category.hbs` - Category page template
- `partials/header.hbs` - Shared header with SEO meta tags
- `partials/footer.hbs` - Shared footer with structured data

### Template Features
- **Responsive Design**: Mobile-first CSS with breakpoints
- **SEO Optimization**: Structured data, Open Graph, Twitter Cards
- **Image Optimization**: Responsive images with srcset and lazy loading
- **Accessibility**: Proper ARIA labels and semantic HTML
- **Performance**: Minified CSS/JS, optimized loading

## 🔧 Environment Configuration

All configuration is environment-driven via `.env`:

### Required Variables (16 total)
```bash
# Core Environment
STAGE=                    # development/staging/production
NODE_ENV=                 # development/production
LOG_LEVEL=               # debug/info/warn/error

# AWS Configuration
AWS_REGION=              # us-east-1, eu-west-1, etc.
LAMBDA_TIMEOUT=          # 300 (seconds)
LAMBDA_MEMORY=           # 1024 (MB)

# Database
DYNAMO_TABLE=            # Table name
DYNAMO_REGION=           # DynamoDB region

# Storage
S3_BUCKET_STATIC=        # S3 bucket for HTML files
S3_REGION=               # S3 region

# CDN & Domains
CDN_DOMAIN=              # CloudFront domain (without https://)
SITE_DOMAIN=             # Your site domain (without https://)
CLOUDFRONT_DISTRIBUTION_ID=  # For cache invalidation (optional)

# Site Metadata
PROJECT_NAME=            # For resource tagging
SITE_NAME=               # Site display name
SITE_DESCRIPTION=        # SEO description (quoted)
SITE_LOGO_URL=           # Full URL to logo
TWITTER_HANDLE=          # @yourhandle
DEFAULT_META_TITLE_SUFFIX=   # " | SiteName"
DEFAULT_KEYWORDS=        # Comma-separated keywords

# Development
OFFLINE_PORT=            # 3000
OFFLINE_HOST=            # 0.0.0.0
```

## 🧪 Testing

### Test Commands
```bash
# Run all tests
npm test

# Build and test
npm run build && npm test

# View logs
npm run logs

# Local development
npm run dev
```

### Test Payloads
```bash
# Basic connectivity
curl -X POST https://api-url/generate \
  -H "Content-Type: application/json" \
  -d '{"action": "get_version_info", "articleId": 123}'

# HTML generation
curl -X POST https://api-url/generate \
  -H "Content-Type: application/json" \
  -d '{
    "action": "generate_from_db",
    "articleId": 123,
    "triggerSource": "test",
    "adminUser": "test@16score.com"
  }'

# Version check
curl -X GET https://api-url/version/123
```

## 🚀 Deployment

### Development
```bash
npm run deploy
```

### Production
```bash
# Update .env for production values
STAGE=production npm run deploy
```

### Deployment Checklist
- [ ] Environment variables configured
- [ ] AWS credentials set up
- [ ] DynamoDB table accessible
- [ ] S3 bucket created and configured
- [ ] CloudFront distribution configured (optional)
- [ ] Test data in DynamoDB
- [ ] All endpoints responding correctly

## 🔍 Monitoring & Troubleshooting

### CloudWatch Logs
```bash
# View real-time logs
npm run logs

# Or directly via AWS CLI
aws logs tail /aws/lambda/sixteenscore-static-generator-dev-staticGenerator --follow
```

### Common Issues

**1. Environment Variable Missing**
```
Error: Missing required environment variables: SITE_NAME
```
Solution: Ensure all 16 required variables are set in `.env`

**2. DynamoDB Access Denied**
Solution: Check IAM permissions for DynamoDB read/write access

**3. S3 Upload Failed**
Solution: Verify S3 bucket exists and Lambda has write permissions

**4. Template Compilation Error**
Solution: Check Handlebars syntax in template files

## 🎯 Integration with .NET API

### .NET Responsibilities
- ✅ All CRUD operations (Create, Read, Update, Delete)
- ✅ Content validation and sanitization
- ✅ Image upload and CDN URL management
- ✅ Status management (`draft`, `published`, `deleted`)
- ✅ Version increment on content changes
- ✅ Lambda triggering for HTML generation

### Lambda Responsibilities
- ✅ HTML generation from structured content
- ✅ SEO optimization and meta tag generation
- ✅ S3 upload and static site management
- ✅ Version tracking (`generatedContentVersion`)
- ✅ CloudFront cache invalidation

### Separation of Concerns
- **.NET**: Business logic, content management, editor interface
- **Lambda**: Presentation layer, static site generation, SEO
- **DynamoDB**: Single source of truth for all data
- **S3**: Static file hosting and delivery

## 📈 Performance Metrics

### Typical Performance
- **Cold Start**: ~800ms (including template compilation)
- **Warm Start**: ~200ms (simple operations)
- **HTML Generation**: 1-3 seconds (depending on content size)
- **Memory Usage**: ~150MB average
- **Version Check**: <100ms

### Optimization Features
- **Template Caching**: Handlebars templates compiled once
- **CDN Integration**: Images served from CloudFront
- **Lazy Loading**: Images load on demand
- **Minification**: CSS/JS optimized for size
- **Serverless**: Auto-scaling based on demand

---

**Built for the 16Score gaming community** | Powered by AWS Serverless Architecture

For support and issues, check CloudWatch logs and verify AWS resource configurations.