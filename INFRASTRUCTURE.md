# 16Score Infrastructure Documentation

## Architecture Overview

The 16Score static site generator uses a complete AWS infrastructure stack:

- **.NET API** → DynamoDB (article storage)
- **Lambda Functions** → Static HTML generation
- **S3** → Private static content storage
- **CloudFront** → Public CDN with URL rewriting

## CloudFront Configuration

**Distribution ID**: E1R234ABCD5678
**Domain**: d26g0metp4vi5c.cloudfront.net
**Status**: Deployed

### Cache Behaviors

1. **Default Behavior** (`/*`)
   - Target: S3 bucket origin with OAC security
   - Cache Policy: Caching Optimized
   - TTL: 86400 seconds (24 hours)

2. **Gaming Content** (`gaming/*`)
   - Target: S3 bucket origin
   - Cache Policy: Caching Optimized
   - TTL: 86400 seconds

3. **Esports Content** (`esports/*`)
   - Target: S3 bucket origin
   - Cache Policy: Caching Optimized
   - TTL: 86400 seconds

4. **Sports Content** (`sports/*`)
   - Target: S3 bucket origin
   - Cache Policy: Caching Optimized
   - TTL: 86400 seconds

### URL Rewriting (Lambda@Edge)

CloudFront uses Lambda@Edge functions to rewrite clean URLs:

- Public URL: `https://d26g0metp4vi5c.cloudfront.net/gaming/9003/article-title/`
- S3 Path: `static-site/gaming/9003/article-title/index.html`

## S3 Bucket Security

- **Private Bucket**: No public read access
- **Origin Access Control (OAC)**: CloudFront has exclusive access
- **Security**: Only CloudFront can access S3 content

## Valid Content Categories

Based on CloudFront cache behaviors, valid categories are:
- `gaming` - PC/Console/Mobile gaming content
- `esports` - Competitive gaming content
- `sports` - Traditional sports content

## Data Flow

1. **Article Creation**: .NET API → DynamoDB (Indian timezone)
2. **Static Generation**: Lambda → S3 (private)
3. **Public Access**: CloudFront → Clean URLs
4. **Cache Invalidation**: Lambda → CloudFront (multiple paths)

## End-to-End Testing Results

✅ **Test Article 9003**: Successfully created, processed, and served
- API Response: `201 Created` with Indian timezone (+05:30)
- Lambda Processing: Generated static HTML in 1.23s
- S3 Upload: `static-site/gaming/9003/e2e-test-gaming-category/index.html`
- CloudFront: Accessible at clean URL with proper content
- DynamoDB: Consistent data with populated createdBy field

## Fixed Issues

1. **Timezone Consistency**: All timestamps use Indian timezone (+05:30)
2. **Audit Trail**: createdBy field properly populated
3. **Data Cleanup**: Removed duplicate timestamp fields
4. **URL Structure**: Valid content categories only (no testing/demo paths)