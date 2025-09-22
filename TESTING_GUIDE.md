# 16Score Lambda Testing Guide

Complete testing infrastructure for the 16Score static generator Lambda function and .NET API integration.

## Architecture Overview

### System Components
- **.NET API**: Content management, image processing, status computation
- **Lambda Function**: Static HTML generation only
- **DynamoDB**: Single source of truth for articles
- **S3**: Static HTML files storage
- **CloudFront**: CDN for static content

### Data Flow
1. **.NET API** manages article content and computes status
2. **.NET API** calls **Lambda** for HTML generation
3. **Lambda** reads from **DynamoDB** and generates static HTML
4. **Lambda** uploads to **S3** and invalidates **CloudFront**
5. **Lambda** updates generation metadata in **DynamoDB**

## Testing Prerequisites

### 1. Environment Setup
```bash
# Copy environment template
cp .env.example .env

# Configure required variables
DYNAMO_TABLE=16score-articles-dev
DYNAMO_REGION=us-east-1
S3_BUCKET_STATIC=16score-static-dev
CDN_DOMAIN=cdn.16score.dev
SITE_DOMAIN=16score.dev
```

### 2. AWS Resources
Ensure the following AWS resources exist:
- DynamoDB table with proper indexes
- S3 bucket for static files
- CloudFront distribution (optional)
- Lambda function deployed

### 3. Dependencies
```bash
npm install
npm run build
```

## Test Data Creation

### Create Comprehensive Test Articles
```bash
# Create test articles in DynamoDB
node test-data/create-test-articles.js
```

**Test Articles Created:**
- **Article 100**: Published PC gaming review (needs regeneration)
- **Article 200**: Draft mobile game review (ready to publish)
- **Article 300**: Published with version conflicts (v5 content, v3 published)
- **Article 400**: Published with unpublished changes (v4 content, v2 published)
- **Article 500**: Deleted article (test static HTML deletion)
- **Article 600**: Clean published state (all versions in sync)
- **Article 700**: Industry analysis (test different category)

### Validate Schema Compatibility
```bash
# Ensure .NET and Lambda models are compatible
node test-data/validate-schema-compatibility.js
```

## Lambda Testing

### 1. Deploy Lambda Function
```bash
npm run deploy
```

### 2. Run Comprehensive Tests
```bash
# Full test suite including version control
npm run test
```

### 3. Individual Test Scenarios

#### Basic Connectivity
```bash
curl -X POST https://your-api-gateway-url/generate \
  -H "Content-Type: application/json" \
  -d '{"action": "invalid_test"}'
# Expected: 400 Bad Request (Lambda is responding)
```

#### HTML Generation for Published Article
```bash
curl -X POST https://your-api-gateway-url/generate \
  -H "Content-Type: application/json" \
  -d '{
    "action": "generate_static_html",
    "articleId": 100,
    "adminUser": "test@16score.com",
    "triggerSource": "manual-test"
  }'
# Expected: 200 with success response and live URL
```

#### Delete Static HTML
```bash
curl -X POST https://your-api-gateway-url/generate \
  -H "Content-Type: application/json" \
  -d '{
    "action": "delete_static_html",
    "articleId": 500,
    "adminUser": "test@16score.com"
  }'
# Expected: 200 with deletion confirmation
```

## .NET Integration Testing

### 1. Lambda Health Check
```csharp
// Test Lambda connectivity from .NET
var isHealthy = await lambdaService.IsLambdaHealthyAsync();
```

### 2. Article Publish Workflow
```csharp
// 1. Create draft article
var article = await articleService.CreateAsync(createRequest, userId);

// 2. Publish article (triggers Lambda)
var publishResult = await articleService.PublishAsync(article.Id, userId, article.ContentVersion);

// 3. Verify Lambda generation
var generationResult = await lambdaService.GenerateStaticHtmlAsync(article.Id, userId);
```

### 3. Version Control Testing
```csharp
// Test version conflict detection
var conflict = await articleRepository.HasVersionConflictAsync(articleId, expectedVersion);

// Test atomic publish operation
var result = await articleRepository.AtomicPublishAsync(articleId, userId, expectedVersion, liveUrl, generatedVersion);
```

## Test Scenarios by Status

### Draft Articles (Article 200)
- **Purpose**: Test publishing workflow
- **Test**: Generate static HTML from draft (should succeed and update status)
- **Validation**: Verify `publishedAt`, `publishedContentVersion` updated

### Published Articles (Article 100, 600)
- **Purpose**: Test regeneration
- **Test**: Generate static HTML for published article
- **Validation**: Verify HTML updated, metadata refreshed

### Version Conflicts (Article 300)
- **Purpose**: Test version control
- **Test**: Attempt generation with mismatched versions
- **Validation**: Verify proper conflict handling

### Deleted Articles (Article 500)
- **Purpose**: Test deletion workflow
- **Test**: Delete static HTML for deleted article
- **Validation**: Verify S3 cleanup, metadata cleared

## Performance Testing

### Load Testing
```bash
# Test concurrent Lambda invocations
for i in {1..10}; do
  curl -X POST https://your-api-gateway-url/generate \
    -H "Content-Type: application/json" \
    -d '{"action":"generate_static_html","articleId":100,"adminUser":"load-test"}' &
done
wait
```

### Memory and Timeout
- Monitor CloudWatch metrics
- Verify Lambda doesn't timeout (300s limit)
- Check memory usage patterns

## Error Scenarios

### 1. Invalid Article ID
```json
{
  "action": "generate_static_html",
  "articleId": 99999,
  "adminUser": "test@16score.com"
}
```
**Expected**: 200 with `success: false` and "Article not found" message

### 2. Missing Required Fields
```json
{
  "action": "generate_static_html"
}
```
**Expected**: 400 with validation error

### 3. Deleted Article Generation
```json
{
  "action": "generate_static_html",
  "articleId": 500,
  "adminUser": "test@16score.com"
}
```
**Expected**: 200 with `success: false` and safety check error

## Monitoring and Debugging

### CloudWatch Logs
```bash
# View Lambda logs
npm run logs

# Or use AWS CLI
aws logs tail /aws/lambda/sixteenscore-static-generator-dev-staticGenerator --follow
```

### DynamoDB Monitoring
```bash
# Check article state
aws dynamodb get-item \
  --table-name $DYNAMO_TABLE \
  --key '{"id":{"N":"100"}}'

# List recent articles
aws dynamodb scan \
  --table-name $DYNAMO_TABLE \
  --limit 5 \
  --projection-expression "id,title,#status,contentVersion,publishedContentVersion,generatedContentVersion" \
  --expression-attribute-names '{"#status":"status"}'
```

### S3 Verification
```bash
# Check static HTML files
aws s3 ls s3://$S3_BUCKET_STATIC/static-site/ --recursive

# Download generated HTML
aws s3 cp s3://$S3_BUCKET_STATIC/static-site/pc-gaming/100/baldurs-gate-3-complete-review-masterpiece-rpg-gaming/index.html ./test-output.html
```

## Integration Checklist

### Pre-Integration
- [ ] Schema validation passes
- [ ] Test data created successfully
- [ ] Lambda deploys without errors
- [ ] Basic connectivity tests pass

### During Integration
- [ ] .NET can call Lambda endpoints
- [ ] Version control works end-to-end
- [ ] Image metadata flows correctly
- [ ] Status transitions work properly
- [ ] Error handling is robust

### Post-Integration
- [ ] Performance meets requirements
- [ ] Monitoring is functional
- [ ] Error rates are acceptable
- [ ] Static sites load correctly

## Troubleshooting

### Common Issues

**Lambda Timeout**
- Check CloudWatch logs for bottlenecks
- Verify DynamoDB and S3 permissions
- Consider increasing memory allocation

**Version Conflicts**
- Verify .NET increments `contentVersion` properly
- Check Lambda reads current version correctly
- Ensure atomic operations work

**Image Issues**
- Verify CDN URLs are accessible
- Check S3 permissions for image access
- Validate image metadata format

**DynamoDB Errors**
- Check table exists and has correct schema
- Verify AWS credentials and permissions
- Monitor read/write capacity

### Debug Commands
```bash
# Test Lambda locally
npm run dev

# Check serverless configuration
npx serverless print

# Validate DynamoDB schema
aws dynamodb describe-table --table-name $DYNAMO_TABLE

# Test S3 access
aws s3 ls s3://$S3_BUCKET_STATIC/
```

## Success Criteria

### Functional Requirements
- [ ] Lambda generates HTML for published articles
- [ ] Lambda deletes HTML for deleted articles
- [ ] Version control prevents conflicts
- [ ] Image metadata renders correctly
- [ ] Error handling is comprehensive

### Performance Requirements
- [ ] HTML generation < 30 seconds
- [ ] 99% success rate under normal load
- [ ] Proper CloudWatch monitoring
- [ ] Acceptable memory usage

### Security Requirements
- [ ] Proper IAM permissions
- [ ] No sensitive data in logs
- [ ] CORS configured correctly
- [ ] Input validation working

---

This testing guide ensures comprehensive validation of the Lambda function before production deployment and provides a clear path for troubleshooting integration issues.