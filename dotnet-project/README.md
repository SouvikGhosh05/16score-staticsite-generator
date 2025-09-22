# 16Score .NET API Demo Project

A complete .NET 8 Web API demonstration showing how to integrate with the 16Score serverless static HTML generator. This project implements content management with structured content, version control, and Lambda integration.

## 🎯 Project Purpose

This demo project provides .NET developers with:
- **Complete working example** of the 16Score integration
- **Best practices** for DynamoDB and Lambda integration
- **Production-ready code** that can be adapted for your needs
- **JWT-auth friendly design** with no conflicts to existing authentication
- **Knowledge Transfer materials** for team onboarding

---

# 📋 Knowledge Transfer Guide for .NET Developers

## 🗄️ DynamoDB Table Structure & Design Logic

### Table Schema Design

The `16score-articles` DynamoDB table is designed for **high performance** and **version control** with the following structure:

```json
{
  "id": 123,                           // Primary Key (Number)
  "title": "Gaming News Article",
  "slug": "gaming-news-article",
  "category": "mobile-gaming",         // GSI Hash Key
  "excerpt": "Brief description...",

  // STRUCTURED CONTENT (Editor-Friendly)
  "content": {
    "blocks": [
      {
        "type": "heading",
        "content": "Breaking Gaming News",
        "level": 1
      },
      {
        "type": "paragraph",
        "content": "The gaming industry sees major developments..."
      },
      {
        "type": "list",
        "content": "Feature 1\nFeature 2\nFeature 3",
        "listType": "ordered"
      }
    ],
    "imagePositions": [
      {
        "afterBlock": 1,               // Insert after block index 1
        "imageId": "img-001"           // References imageMetadata.images
      }
    ]
  },

  // EXPLICIT STATUS MANAGEMENT
  "status": "published",               // Explicit field (not computed)

  // VERSION CONTROL SYSTEM
  "contentVersion": 3,                 // Incremented by .NET on content changes
  "publishedContentVersion": 2,        // Which version was published
  "generatedContentVersion": 2,        // Which version Lambda generated (updated by Lambda)

  // TIMESTAMP AUDIT TRAIL
  "createdAt": "2024-01-15T10:00:00Z", // When created
  "updatedAt": "2024-01-15T14:30:00Z", // Last content change (GSI Range Key)
  "publishedAt": "2024-01-15T13:00:00Z",// When published (GSI Range Key)
  "deletedAt": null,                   // When deleted (null = not deleted)

  // OWNERSHIP TRACKING
  "createdBy": "editor@16score.com",
  "lastEditedBy": "senior-editor@16score.com",
  "publishedBy": "admin@16score.com",
  "deletedBy": null,

  // SEO & METADATA
  "metaTitle": "Custom SEO Title",
  "metaDescription": "SEO description...",
  "keywords": ["gaming", "mobile", "news"],
  "featuredImageId": "img-001",

  // IMAGE MANAGEMENT (Max 5 images)
  "imageMetadata": {
    "totalImages": 2,
    "images": [
      {
        "id": "img-001",
        "cdnUrl": "https://cdn.16score.com/images/article-123/hero.jpg",
        "alt": "Gaming screenshot",
        "caption": "New game release",
        "width": 1200,
        "height": 630,
        "s3Key": "images/article-123/hero.jpg",
        "uploadedAt": "2024-01-15T12:00:00Z",
        "uploadedBy": "editor@16score.com"
      }
    ]
  },

  // GENERATION METADATA (Updated by Lambda only)
  "liveUrl": "https://16score.com/mobile-gaming/123/gaming-news-article/",
  "lastGenerated": "2024-01-15T13:05:00Z",
}
```

### DynamoDB Indexes Strategy

**Primary Access Patterns:**

1. **Main Table (Hash Key: `id`)**
   - Get article by ID
   - Update article content
   - Version control operations

2. **CategoryUpdatedIndex (GSI)**
   - Hash Key: `category`
   - Range Key: `updatedAt`
   - **Use Case**: Admin dashboard showing recent articles by category
   ```csharp
   // Get recent articles in "mobile-gaming" category
   var recentGaming = await repository.GetByCategoryAsync("mobile-gaming", 10);
   ```

3. **PublishedAtIndex (GSI)**
   - Hash Key: `category`
   - Range Key: `publishedAt`
   - **Use Case**: Public website showing published articles
   ```csharp
   // Get published articles for homepage
   var published = await repository.GetPublishedByCategoryAsync("mobile-gaming", 20);
   ```

### Key Design Decisions

**Why Explicit Status Field?**
```csharp
// ❌ BAD: Computing status from timestamps (slow, inconsistent)
var status = article.DeletedAt != null ? "deleted"
           : article.PublishedAt != null ? "published"
           : "draft";

// ✅ GOOD: Explicit status field (fast, consistent)
var status = article.Status; // Already computed and stored
```

**Why Version Control System?**
```csharp
// Scenario: Editor makes changes after publication
article.ContentVersion = 3;           // Current content
article.PublishedContentVersion = 2;  // What's published
article.GeneratedContentVersion = 2;  // What Lambda generated

// Admin Dashboard shows:
var needsRegeneration = article.ContentVersion > article.GeneratedContentVersion;
// Result: true (version 3 content needs HTML regeneration)
```

**Why Structured Content?**
```json
// ❌ BAD: Raw HTML (editor must know HTML)
"content": "<h1>Title</h1><p>Content with <img src='...'></p>"

// ✅ GOOD: Structured blocks (editor-friendly)
"content": {
  "blocks": [
    {"type": "heading", "content": "Title", "level": 1},
    {"type": "paragraph", "content": "Content here"}
  ],
  "imagePositions": [{"afterBlock": 1, "imageId": "img-001"}]
}
```

## 🚀 Lambda Function Architecture & Logic

### Lambda Responsibilities (ONLY HTML Generation)

**What Lambda Does:**
1. ✅ **Read** article data from DynamoDB
2. ✅ **Generate** static HTML using templates
3. ✅ **Upload** HTML to S3 static site
4. ✅ **Update** generation metadata in DynamoDB
5. ✅ **Invalidate** CloudFront cache

**What Lambda Does NOT Do:**
- ❌ Create/Update/Delete article content
- ❌ Manage article status or versions
- ❌ Handle authentication or authorization
- ❌ Process or upload images
- ❌ Resolve version conflicts

### Lambda Function Flow

```typescript
// 1. HTTP Handler (staticGenerator.ts)
export const handler = async (event, context) => {
  // Only accepts POST requests to /generate
  const requestData = JSON.parse(event.body);

  switch (requestData.action) {
    case 'generate_static_html':
      return await generateStaticHTML(requestData);
    case 'delete_static_html':
      return await deleteStaticHTML(requestData);
  }
};

// 2. HTML Generation Process
async function generateStaticHTML(requestData) {
  const { articleId, adminUser } = requestData;

  // Read article from DynamoDB (never modify content)
  const article = await dynamoService.getArticle(articleId);

  // Generate HTML from structured content
  const html = await htmlGenerator.generateArticleHTML(article);

  // Upload to S3 static site
  const s3Key = `static-site/${article.category}/${article.id}/${article.slug}/index.html`;
  await s3Service.uploadHTML(s3Key, html);

  // Update ONLY generation metadata (not article content)
  await dynamoService.updateGenerationMetadata(articleId, {
    liveUrl: `https://16score.com/${article.category}/${article.id}/${article.slug}/`,
    lastGenerated: new Date().toISOString(),
    generatedContentVersion: article.contentVersion
  });

  return { success: true, url: liveUrl };
}
```

### Content Processing Logic

**Structured Content → HTML Conversion:**

```typescript
// Lambda processes structured content blocks
article.content.blocks.forEach(block => {
  switch (block.type) {
    case 'heading':
      html += `<h${block.level}>${block.content}</h${block.level}>`;
      break;
    case 'paragraph':
      html += `<p>${block.content}</p>`;
      break;
    case 'list':
      const tag = block.listType?.toLowerCase() === 'ordered' ? 'ol' : 'ul';
      const items = block.content.split('\n').map(item => `<li>${item}</li>`);
      html += `<${tag}>${items.join('')}</${tag}>`;
      break;
  }
});

// Insert images at specified positions
article.content.imagePositions?.forEach(pos => {
  const image = article.imageMetadata.images.find(img => img.id === pos.imageId);
  if (image) {
    // Use CDN URL (already processed by .NET)
    const imgHtml = `<img src="${image.cdnUrl}" alt="${image.alt}" width="${image.width}" height="${image.height}">`;
    // Insert after specified block
  }
});
```

### SEO Optimization & Template System

**Template Context:**
```typescript
const templateContext = {
  article: article,
  seo: {
    title: article.metaTitle || `${article.title} - 16Score`,
    description: article.metaDescription || article.excerpt,
    keywords: article.keywords.join(', '),
    canonicalUrl: `https://16score.com/${article.category}/${article.id}/${article.slug}/`,
    ogImage: article.imageMetadata?.images[0]?.cdnUrl,
    structuredData: JSON.stringify({
      "@context": "https://schema.org",
      "@type": "NewsArticle",
      "headline": article.title,
      "datePublished": article.publishedAt,
      "dateModified": article.updatedAt,
      "author": { "@type": "Person", "name": article.lastEditedBy }
    })
  },
  meta: {
    generatedAt: new Date().toISOString(),
    articleContentVersion: article.contentVersion,
    generator: 'lambda-static-html-generator'
  }
};
```

## 🔄 Integration Workflows

### 1. Article Creation & Publishing Flow

```csharp
// Step 1: .NET creates article (Draft status)
var createRequest = new CreateArticleRequest {
    Title = "Breaking Gaming News",
    Category = "mobile-gaming",
    Content = new StructuredContentDto {
        Blocks = [
            new() { Type = ContentBlockType.Heading, Content = "Major Update", Level = 1 },
            new() { Type = ContentBlockType.Paragraph, Content = "Industry news..." }
        ]
    }
};

var article = await articleService.CreateAsync(createRequest, "editor@16score.com");
// Result: ContentVersion = 1, Status = Draft, GeneratedContentVersion = null
```

```csharp
// Step 2: .NET publishes article → triggers Lambda
var publishRequest = new PublishArticleRequest { ExpectedVersion = 1 };
var published = await articleService.PublishAsync(article.Id, publishRequest, "admin@16score.com");

// .NET Operations:
// 1. Updates: Status = Published, PublishedAt = now, PublishedContentVersion = 1
// 2. Calls Lambda with: { action: "generate_static_html", articleId: 123 }
```

```typescript
// Step 3: Lambda generates HTML
async function generateStaticHTML(requestData) {
    // 1. Read article from DynamoDB
    const article = await dynamoService.getArticle(requestData.articleId);

    // 2. Convert structured content to HTML
    const html = await htmlGenerator.generateArticleHTML(article);

    // 3. Upload to S3 static site
    await s3Service.uploadHTML(`static-site/mobile-gaming/123/breaking-gaming-news/index.html`, html);

    // 4. Update generation metadata ONLY
    await dynamoService.updateGenerationMetadata(123, {
        liveUrl: "https://16score.com/mobile-gaming/123/breaking-gaming-news/",
        lastGenerated: "2024-01-15T13:05:00Z",
        generatedContentVersion: 1  // Now matches contentVersion
    });
}
```

### 2. Content Update & Regeneration Flow

```csharp
// Step 1: Editor updates published article
var updateRequest = new UpdateArticleRequest {
    Title = "Updated Gaming News",
    ExpectedVersion = 1,  // Optimistic locking
    Content = new StructuredContentDto {
        Blocks = [
            new() { Type = ContentBlockType.Heading, Content = "Updated: Major Update", Level = 1 },
            new() { Type = ContentBlockType.Paragraph, Content = "Updated industry news..." }
        ]
    }
};

var updated = await articleService.UpdateAsync(123, updateRequest, "senior-editor@16score.com");
// Result: ContentVersion = 2, GeneratedContentVersion = 1, HasUngeneratedChanges = true
```

```csharp
// Step 2: Admin sees article needs regeneration
var articlesNeedingUpdate = await articleService.GetArticlesNeedingRegenerationAsync();
// Returns articles where ContentVersion > GeneratedContentVersion

// Step 3: Admin triggers regeneration
var result = await articleService.RegenerateStaticHtmlAsync(123, "admin@16score.com");
// Lambda updates: GeneratedContentVersion = 2, new HTML generated
```

### 3. Bulk Operations Flow

```csharp
// Scenario: Major template update requires regenerating all articles
var allArticleIds = await articleService.GetAllPublishedArticleIdsAsync();
var results = await articleService.BulkRegenerateAsync(allArticleIds, "system-admin@16score.com");

// Processes 5 articles concurrently, logs results:
// Success: 45/50 articles regenerated
// Failed: 5 articles (Lambda timeout/errors)
```

### 4. Version Conflict Resolution Flow

```csharp
// Scenario: Two editors editing simultaneously
try {
    // Editor 1 updates (ContentVersion 1 → 2)
    await articleService.UpdateAsync(123, new UpdateArticleRequest {
        ExpectedVersion = 1,
        Title = "Editor 1 Changes"
    }, "editor1@16score.com");

    // Editor 2 tries to update (still thinks version is 1)
    await articleService.UpdateAsync(123, new UpdateArticleRequest {
        ExpectedVersion = 1,  // But article is now version 2
        Title = "Editor 2 Changes"
    }, "editor2@16score.com");
}
catch (InvalidOperationException ex) when (ex.Message.Contains("Version conflict")) {
    // Frontend shows conflict resolution UI:
    // "Expected version 1, but article is version 2"
    // "Last edited by editor1@16score.com at 2024-01-15 14:30:00"
    // Options: [Reload and Retry] [Force Override] [Cancel]
}
```

## 🔄 Version Control & Conflict Resolution

### Understanding the Version Control System

**Three Version Numbers Explained:**

1. **`contentVersion`** (Managed by .NET)
   - Incremented every time article content changes
   - Used for optimistic locking and conflict detection
   - Always incremented, never decremented

2. **`publishedContentVersion`** (Managed by .NET)
   - Records which `contentVersion` was published
   - Used to detect if published content is outdated
   - Set when `PublishAsync()` is called

3. **`generatedContentVersion`** (Managed by Lambda)
   - Records which `contentVersion` was converted to HTML
   - Used to detect if static HTML needs regeneration
   - Updated only by Lambda after successful HTML generation

### Conflict Detection Logic

```csharp
public class ArticleService {
    public async Task<Article> UpdateAsync(int id, UpdateArticleRequest request, string userId) {
        var existing = await _repository.GetByIdAsync(id);

        // Optimistic locking check
        if (existing.ContentVersion != request.ExpectedVersion) {
            throw new InvalidOperationException(
                $"Version conflict: Expected version {request.ExpectedVersion}, " +
                $"but article is currently version {existing.ContentVersion}. " +
                $"Last edited by {existing.LastEditedBy} at {existing.UpdatedAt}"
            );
        }

        // Safe to update
        existing.ContentVersion++;  // Increment version
        existing.UpdatedAt = DateTime.UtcNow;
        existing.LastEditedBy = userId;

        return await _repository.UpdateAsync(existing);
    }
}
```

### Change Detection for Admin Dashboard

```csharp
public class ArticleExtensions {
    public static bool HasUngeneratedChanges(this Article article) {
        return article.ContentVersion > (article.GeneratedContentVersion ?? 0);
    }

    public static bool HasUnpublishedChanges(this Article article) {
        return article.IsPublished &&
               article.ContentVersion > (article.PublishedContentVersion ?? 0);
    }

    public static string GetChangeStatus(this Article article) {
        if (!article.IsPublished) return "Draft";
        if (article.HasUnpublishedChanges()) return "Published (Outdated)";
        if (article.HasUngeneratedChanges()) return "Published (Needs Regeneration)";
        return "Published (Up to Date)";
    }
}
```

## 🛠️ Troubleshooting Guide

### Common Issues & Solutions

**1. Version Conflict Errors**
```
Error: "Version conflict: Expected version 1, but article is currently version 3"
```
**Cause:** Concurrent editing or stale client data
**Solution:**
- Frontend should reload article data and show merge UI
- Implement auto-save with version checking
- Add pessimistic locking for critical sections

**2. Lambda Generation Failures**
```
Error: "Failed to generate static HTML: Article with ID 123 not found"
```
**Cause:** DynamoDB consistency issues or deleted articles
**Solution:**
```csharp
// Add retry logic with exponential backoff
var retryPolicy = Policy
    .Handle<Exception>()
    .WaitAndRetryAsync(3, retryAttempt =>
        TimeSpan.FromSeconds(Math.Pow(2, retryAttempt)));

await retryPolicy.ExecuteAsync(() =>
    _lambdaService.GenerateStaticHtmlAsync(articleId, userId));
```

**3. Images Not Displaying in Generated HTML**
```
Problem: <img src=""> tags with empty src attributes
```
**Cause:** Image CDN URLs not properly set
**Solution:**
```csharp
// Ensure images have CDN URLs before publishing
public async Task<Article> PublishAsync(int id, PublishArticleRequest request, string userId) {
    var article = await GetByIdAsync(id);

    // Validate images have CDN URLs
    if (article.ImageMetadata?.Images?.Any(img => string.IsNullOrEmpty(img.CdnUrl)) == true) {
        throw new InvalidOperationException("All images must have CDN URLs before publishing");
    }

    // Proceed with publish...
}
```

**4. DynamoDB Read/Write Conflicts**
```
Error: "ConditionalCheckFailedException"
```
**Cause:** Optimistic locking failure
**Solution:**
```csharp
public async Task<Article> UpdateWithRetryAsync(int id, UpdateArticleRequest request, string userId) {
    var maxRetries = 3;
    var retryCount = 0;

    while (retryCount < maxRetries) {
        try {
            var current = await GetByIdAsync(id);
            request.ExpectedVersion = current.ContentVersion;  // Use latest version
            return await UpdateAsync(id, request, userId);
        }
        catch (InvalidOperationException ex) when (ex.Message.Contains("Version conflict")) {
            retryCount++;
            if (retryCount >= maxRetries) throw;
            await Task.Delay(TimeSpan.FromMilliseconds(100 * retryCount));  // Exponential backoff
        }
    }
}
```

**5. Static HTML Not Updating**
```
Problem: Old content showing on website despite regeneration
```
**Cause:** CloudFront cache not invalidated
**Solution:**
- Check Lambda logs for cache invalidation errors
- Verify `CLOUDFRONT_DISTRIBUTION_ID` environment variable
- Manually invalidate cache paths in AWS Console

### Monitoring & Health Checks

**Application Health Endpoints:**
```csharp
[HttpGet("health")]
public async Task<IActionResult> GetHealth() {
    var health = new {
        Status = "Healthy",
        Timestamp = DateTime.UtcNow,
        Version = "1.0.0",
        Database = await _repository.IsHealthyAsync(),
        Lambda = await _lambdaService.IsLambdaHealthyAsync()
    };

    return Ok(health);
}
```

**Lambda Health Check:**
```csharp
public async Task<bool> IsLambdaHealthyAsync() {
    try {
        // Test with non-existent article (should return graceful error)
        var response = await _httpClient.PostAsJsonAsync($"{_config.BaseUrl}/generate",
            new { action = "generate_static_html", articleId = -1 });

        // Lambda is healthy if it responds (even with error)
        return response.IsSuccessStatusCode || response.StatusCode == HttpStatusCode.BadRequest;
    }
    catch {
        return false;
    }
}
```

### Performance Optimization Tips

**1. DynamoDB Query Optimization**
```csharp
// ✅ GOOD: Use GSI for category queries
public async Task<List<Article>> GetByCategoryAsync(string category, int limit) {
    return await _dynamoContext.QueryAsync<Article>(category)
        .Where(a => a.Status == ArticleStatus.Published)
        .Take(limit)
        .GetRemainingAsync();
}

// ❌ BAD: Scan entire table and filter
public async Task<List<Article>> GetByCategorySlowAsync(string category) {
    var allArticles = await _dynamoContext.ScanAsync<Article>().GetRemainingAsync();
    return allArticles.Where(a => a.Category == category).ToList();
}
```

**2. Bulk Operations Optimization**
```csharp
// Process in parallel with throttling
public async Task<List<LambdaGenerationResponse>> BulkRegenerateAsync(List<int> articleIds, string userId) {
    var semaphore = new SemaphoreSlim(5);  // Max 5 concurrent
    var tasks = articleIds.Select(async id => {
        await semaphore.WaitAsync();
        try {
            return await RegenerateStaticHtmlAsync(id, userId);
        }
        finally {
            semaphore.Release();
        }
    });

    return (await Task.WhenAll(tasks)).ToList();
}
```

## 🏗️ Architecture Overview

```
┌─────────────────┐    ┌─────────────────┐    ┌─────────────────┐
│   .NET API      │───▶│   DynamoDB      │◀───│   AWS Lambda    │
│ (This Project)  │    │ (Articles DB)   │    │ (HTML Generator)│
└─────────────────┘    └─────────────────┘    └─────────────────┘
         │                       │                       │
         ▼                       ▼                       ▼
┌─────────────────┐    ┌─────────────────┐    ┌─────────────────┐
│ Admin Dashboard │    │ Version Control │    │   S3 + CDN      │
│   (Frontend)    │    │   & Metadata    │    │ (Static Files)  │
└─────────────────┘    └─────────────────┘    └─────────────────┘
```

## 🚀 Quick Start

### Prerequisites
- .NET 8 SDK
- Docker (for DynamoDB Local)
- Node.js (for Lambda local development)
- AWS CLI configured

### 1. Clone and Setup
```bash
git clone <repository>
cd dotnet-project

# Install dependencies
cd src/SixteenScore.Api
dotnet restore
```

### 2. Start Local Services
```bash
# Terminal 1: DynamoDB Local
docker run -p 8000:8000 amazon/dynamodb-local

# Terminal 2: Lambda Function (from main project root)
cd ../..  # Back to main project
npm install
npm run dev

# Terminal 3: .NET API
cd dotnet-project/src/SixteenScore.Api
dotnet run
```

### 3. Test the Integration
```bash
# Create a test article
curl -X POST http://localhost:5000/api/articles \
  -H "Content-Type: application/json" \
  -d '{
    "title": "Test Gaming Article",
    "category": "mobile-gaming",
    "content": {
      "blocks": [
        {
          "type": "Heading",
          "content": "Breaking Gaming News",
          "level": 1
        },
        {
          "type": "Paragraph",
          "content": "This is a test article demonstrating the integration."
        }
      ]
    }
  }'

# Publish the article (triggers Lambda)
curl -X POST http://localhost:5000/api/articles/1/publish \
  -H "Content-Type: application/json" \
  -d '{
    "expectedVersion": 1,
    "forcePublish": false
  }'
```

## 📊 Project Structure

```
src/SixteenScore.Api/
├── Controllers/
│   └── ArticlesController.cs          # REST API endpoints
├── Services/
│   ├── ArticleService.cs              # Business logic
│   └── LambdaIntegrationService.cs    # Lambda HTTP client
├── Repositories/
│   └── DynamoDbArticleRepository.cs   # Data access layer
├── Models/
│   └── Article.cs                     # Domain models
├── DTOs/
│   └── ArticleDto.cs                  # API contracts
├── Configuration/
│   ├── DynamoDbConfig.cs             # Database config
│   └── LambdaConfig.cs               # Lambda config
└── Extensions/
    └── ServiceCollectionExtensions.cs # Dependency injection
```

## 🔄 Key Features Demonstrated

### ✨ Editor-Friendly Content Management
- **Structured Content**: No HTML knowledge required
- **ContentBlock Arrays**: Semantic content types (headings, paragraphs, lists)
- **Image Management**: CDN integration with position mapping

### 🔄 Version Control System
- **Content Version**: Incremented by .NET on changes
- **Generated Version**: Updated by Lambda when HTML is created
- **Conflict Detection**: Optimistic locking prevents data loss
- **Admin Dashboard Support**: Shows which articles need republishing

### 🚀 Lambda Integration
- **HTTP Communication**: RESTful API calls to Lambda
- **Error Handling**: Robust retry logic and fallbacks
- **Health Checks**: Monitor Lambda availability
- **Bulk Operations**: Efficient batch processing

## 📋 API Endpoints

### Article Management
```bash
# Get all published articles
GET /api/articles

# Get article by ID
GET /api/articles/{id}

# Create new article
POST /api/articles

# Update article
PUT /api/articles/{id}

# Publish article (triggers Lambda)
POST /api/articles/{id}/publish

# Delete article
DELETE /api/articles/{id}
```

### Admin Operations
```bash
# Get drafts
GET /api/articles/drafts

# Get articles needing regeneration
GET /api/articles/needs-regeneration

# Manually generate HTML
POST /api/articles/{id}/generate-html

# Bulk regenerate
POST /api/articles/bulk/regenerate-html
```

### Version Control
```bash
# Get version info
GET /api/articles/{id}/version

# Validate slug
GET /api/articles/validate-slug/{slug}
```

## 🧪 Example Usage Scenarios

### Scenario 1: Content Creation Workflow
```csharp
// 1. Create article (Draft)
var createRequest = new CreateArticleRequest
{
    Title = "Latest Mobile Gaming Trends",
    Category = "mobile-gaming",
    Content = new StructuredContentDto
    {
        Blocks = [
            new() { Type = ContentBlockType.Heading, Content = "2024 Gaming Trends", Level = 1 },
            new() { Type = ContentBlockType.Paragraph, Content = "Mobile gaming continues to evolve..." },
            new() { Type = ContentBlockType.List, Content = "Trend 1\nTrend 2\nTrend 3", ListType = ListType.Bullet }
        ]
    }
};

var article = await articleService.CreateAsync(createRequest, "editor@16score.com");
// Result: ContentVersion = 1, Status = Draft

// 2. Publish article (triggers Lambda)
var publishRequest = new PublishArticleRequest { ExpectedVersion = 1 };
var published = await articleService.PublishAsync(article.Id, publishRequest, "editor@16score.com");
// Result: Status = Published, Lambda generates HTML, GeneratedContentVersion = 1
```

### Scenario 2: Version Conflict Handling
```csharp
// Concurrent edit scenario
try
{
    var updateRequest = new UpdateArticleRequest
    {
        Title = "Updated Title",
        ExpectedVersion = 2  // But article is already at version 4
    };

    await articleService.UpdateAsync(articleId, updateRequest, "editor1@16score.com");
}
catch (InvalidOperationException ex) when (ex.Message.Contains("Version conflict"))
{
    // Handle conflict - show merge UI to user
    var currentArticle = await articleService.GetByIdAsync(articleId);
    // Show: Expected v2, Current v4, Last edited by editor2@16score.com
}
```

### Scenario 3: Admin Dashboard Integration
```csharp
// Get articles needing republishing
var articlesNeedingUpdate = await articleService.GetArticlesNeedingRegenerationAsync();

foreach (var article in articlesNeedingUpdate)
{
    // article.HasUngeneratedChanges = true
    // ContentVersion > GeneratedContentVersion
    Console.WriteLine($"Article '{article.Title}' has unpublished changes");
}

// Bulk regenerate
var articleIds = articlesNeedingUpdate.Select(a => a.Id).ToList();
var results = await articleService.BulkRegenerateAsync(articleIds, "admin@16score.com");
```

## ⚙️ Configuration

### appsettings.json
```json
{
  "DynamoDb": {
    "TableName": "16score-articles",
    "Region": "us-east-1"
  },
  "Lambda": {
    "BaseUrl": "https://your-api-gateway-url.amazonaws.com/dev",
    "TimeoutSeconds": 30,
    "RetryAttempts": 3
  }
}
```

### Development Configuration
```json
{
  "DynamoDb": {
    "TableName": "16score-articles-dev",
    "Region": "us-east-1",
    "LocalEndpoint": "http://localhost:8000"
  },
  "Lambda": {
    "BaseUrl": "http://localhost:3000",
    "TimeoutSeconds": 60
  }
}
```

## 🧪 Testing

### Unit Tests
```bash
cd tests/SixteenScore.Api.Tests
dotnet test
```

### Integration Tests
```bash
# Start local services first
docker run -p 8000:8000 amazon/dynamodb-local
cd ../../ && npm run dev

# Run integration tests
cd dotnet-project/tests/SixteenScore.Api.Tests
dotnet test --filter Category=Integration
```

### Manual Testing with Swagger
```bash
# Start the API
dotnet run

# Open Swagger UI
open http://localhost:5000/swagger
```

## 📈 Performance Considerations

### DynamoDB Optimization
- **GSI Usage**: Efficient category and date-based queries
- **Batch Operations**: Reduce API calls with bulk operations
- **Connection Pooling**: Reuse DynamoDB connections

### Lambda Integration
- **Async Operations**: Non-blocking HTTP calls
- **Retry Logic**: Exponential backoff for transient failures
- **Circuit Breaker**: Prevent cascade failures

### Caching Strategy
```csharp
// Add memory caching for frequently accessed data
services.AddMemoryCache();

// Cache article metadata
var cacheKey = $"article-version-{articleId}";
if (!_cache.TryGetValue(cacheKey, out ArticleVersionInfo versionInfo))
{
    versionInfo = await _repository.GetVersionInfoAsync(articleId);
    _cache.Set(cacheKey, versionInfo, TimeSpan.FromMinutes(5));
}
```

## 🚀 Production Deployment

### AWS Configuration
1. **DynamoDB Table**: Create with proper indexes
2. **Lambda Function**: Deploy from main project
3. **API Gateway**: Configure endpoints and CORS
4. **IAM Roles**: Minimal required permissions

### .NET API Deployment
```bash
# Build for production
dotnet publish -c Release -o ./publish

# Deploy to Azure App Service / AWS ECS / Kubernetes
# Update connection strings and configuration
```

### Environment Variables
```bash
export ASPNETCORE_ENVIRONMENT=Production
export DynamoDb__TableName=16score-articles-prod
export DynamoDb__Region=us-east-1
export Lambda__BaseUrl=https://prod-api-gateway-url.amazonaws.com/prod
```

## 🔍 Monitoring & Troubleshooting

### Health Checks
```bash
# API health
curl http://localhost:5000/health

# Lambda integration health
curl http://localhost:5000/health/lambda
```

### Logging
- **Structured Logging**: Serilog with JSON output
- **Correlation IDs**: Track requests across services
- **Error Tracking**: Detailed exception information

### Common Issues
1. **DynamoDB Connection**: Check AWS credentials and region
2. **Lambda Timeout**: Increase timeout or optimize content
3. **Version Conflicts**: Implement proper conflict resolution UI

## 🔐 JWT Authentication Integration - Zero Conflicts

This demo project is designed to **seamlessly integrate** with your existing JWT authentication setup without any conflicts.

### Zero Conflicts Design
- ✅ **All auth code commented out** - No interference with your setup
- ✅ **Multiple JWT claim patterns** - Choose what matches your implementation
- ✅ **Role-based examples** - Admin, Editor, Public access patterns
- ✅ **Ownership validation** - Audit trails and user-based permissions

### Quick Integration Steps

**Step 1: Uncomment JWT Dependencies**
```csharp
// In ArticlesController.cs - Uncomment these:
using Microsoft.AspNetCore.Authorization;
using System.Security.Claims;
using System.IdentityModel.Tokens.Jwt;

[Authorize] // ← Uncomment this line
public class ArticlesController : ControllerBase
```

**Step 2: Update User ID Extraction**
```csharp
private string GetCurrentUserId()
{
    // Choose the pattern that matches your JWT setup:

    // Option 1: Standard sub claim
    return User?.FindFirst(JwtRegisteredClaimNames.Sub)?.Value ?? "system";

    // Option 2: NameIdentifier claim
    return User?.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? "system";

    // Option 3: Email claim
    return User?.FindFirst(ClaimTypes.Email)?.Value ?? "system";

    // Option 4: Custom claim (replace with your claim name)
    return User?.FindFirst("user_id")?.Value ?? "system";
}
```

**Step 3: Enable Role-Based Access**
```csharp
[HttpGet("drafts")]
[Authorize(Roles = "Admin,Editor")] // ← Uncomment for role-based access

[HttpGet("needs-regeneration")]
[Authorize(Roles = "Admin")] // ← Uncomment for admin-only access

[HttpPost("bulk/regenerate-html")]
[Authorize(Roles = "Admin")] // ← Uncomment for admin-only access
```

### Safety Guarantees
- ❌ **No JWT middleware registration** (uses your existing setup)
- ❌ **No authentication configuration** (all commented out)
- ❌ **No claim type assumptions** (multiple options provided)
- ❌ **No hardcoded roles** (all examples are commented)
- ✅ **Ready-to-use patterns** (easily uncommented)
- ✅ **Flexible integration** (works with any JWT setup)

## ✅ Compliance with Serverless Project

The .NET demo project has been fully updated to ensure **100% compliance** with the serverless Lambda project:

### Critical Fixes Applied
- **✅ Lambda Actions**: Fixed `action: 'generate_from_db'` → `action: 'generate_static_html'`
- **✅ Data Models**: Image positions now use `{afterBlock, imageId}` array format
- **✅ List Types**: Changed from `Bullet/Numbered` → `Ordered/Unordered`
- **✅ Image Structure**: Images use `CdnUrl` as primary field (matching Lambda)
- **✅ Version Fields**: Added `PublishedContentVersion`, ownership tracking
- **✅ Image Metadata**: Changed to `ArticleImageMetadata` with `TotalImages` limit

### Perfect Integration
```csharp
// ✅ COMPLIANT: Lambda integration
var request = new LambdaGenerationRequest {
    Action = "generate_static_html",  // Matches Lambda handler exactly
    ArticleId = articleId,
    TriggerSource = "admin-panel",
    AdminUser = userId
};

// ✅ COMPLIANT: Data model matches Lambda TypeScript interfaces
public class StructuredContent {
    public List<ContentBlock> Blocks { get; set; }
    public List<ImagePosition>? ImagePositions { get; set; }  // afterBlock/imageId array
}
```

## 📚 Knowledge Transfer & Next Steps

### Training Materials
- [Complete KT Session Guide](docs/KNOWLEDGE_TRANSFER.md) - 2-3 hour session plan
- Architecture deep dive with live coding scenarios
- Production deployment checklist and monitoring

### Implementation Steps
1. **Run the demo locally** to see the integration in action
2. **Integrate with your JWT authentication** (all auth code is safely commented out)
3. **Customize the models** to match your content requirements
4. **Deploy to staging** and test end-to-end workflow
5. **Implement your frontend** using the provided API endpoints

## 🤝 Support

For questions and support:
1. **Check the logs** - Structured logging provides detailed information
2. **Review the KT docs** - Comprehensive scenarios and solutions
3. **Test locally** - Use DynamoDB Local and Serverless Offline
4. **Monitor health checks** - API and Lambda integration status

---

**This demo project provides everything you need to understand and implement the 16Score static generator integration in your .NET applications.**