#!/bin/bash

# End-to-End Test for 16Score: Draft -> Image Upload -> Publish Flow
# Tests .NET API -> DynamoDB -> Lambda -> S3 -> CloudFront integration

set -e

# Configuration
API_URL="http://localhost:5000"
AWS_REGION="ap-south-1"
DYNAMO_TABLE="16score-articles"
S3_BUCKET="16score-static-html"
CLOUDFRONT_URL="https://d26g0metp4vi5c.cloudfront.net"

# Colors for output
RED='\033[0;31m'
GREEN='\033[0;32m'
YELLOW='\033[1;33m'
BLUE='\033[0;34m'
NC='\033[0m' # No Color

# Test data
TEST_USER="test-editor"
TIMESTAMP=$(date +%s)
ARTICLE_TITLE="Gaming News Test $TIMESTAMP"

log_info() {
    echo -e "${BLUE}[INFO]${NC} $1"
}

log_success() {
    echo -e "${GREEN}[✓]${NC} $1"
}

log_error() {
    echo -e "${RED}[✗]${NC} $1"
}

log_section() {
    echo ""
    echo -e "${YELLOW}━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━${NC}"
    echo -e "${YELLOW}$1${NC}"
    echo -e "${YELLOW}━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━━${NC}"
}

# Check API health
check_api_health() {
    log_section "Checking API Health"

    HEALTH=$(curl -s "$API_URL/health" | jq -r '.status')
    if [ "$HEALTH" = "Healthy" ]; then
        log_success ".NET API is healthy"
    else
        log_error ".NET API is not healthy"
        exit 1
    fi
}

# Step 1: Create a draft article (Should NOT trigger Lambda)
create_draft_article() {
    log_section "STEP 1: Create Draft Article (No Lambda Trigger Expected)"

    ARTICLE_JSON=$(cat <<EOF
{
    "title": "$ARTICLE_TITLE",
    "category": "gaming",
    "excerpt": "Testing the complete workflow with images",
    "content": {
        "blocks": [
            {
                "type": "heading",
                "content": "Introduction",
                "level": 2
            },
            {
                "type": "paragraph",
                "content": "This article tests the complete workflow from draft to published with images."
            },
            {
                "type": "list",
                "content": "First test point|Second test point|Third test point",
                "listType": "unordered"
            },
            {
                "type": "paragraph",
                "content": "After the image, we continue with more content to ensure proper rendering."
            }
        ],
        "imagePositions": [
            {
                "afterBlock": 1,
                "imageId": "test-image-1"
            }
        ]
    },
    "metaTitle": "Gaming Test Article",
    "metaDescription": "Testing the complete publishing workflow",
    "keywords": ["gaming", "test", "workflow"]
}
EOF
)

    log_info "Creating draft article via .NET API..."

    RESPONSE=$(curl -s -X POST "$API_URL/api/articles" \
        -H "Content-Type: application/json" \
        -H "X-User-Id: $TEST_USER" \
        -d "$ARTICLE_JSON")

    ARTICLE_ID=$(echo "$RESPONSE" | jq -r '.id')

    if [ "$ARTICLE_ID" != "null" ] && [ -n "$ARTICLE_ID" ]; then
        log_success "Draft article created with ID: $ARTICLE_ID"
        echo "$ARTICLE_ID" > /tmp/test_article_id.txt

        # Verify in DynamoDB
        log_info "Verifying draft in DynamoDB..."
        DYNAMO_STATUS=$(aws dynamodb get-item \
            --table-name "$DYNAMO_TABLE" \
            --key "{\"id\": {\"N\": \"$ARTICLE_ID\"}}" \
            --region "$AWS_REGION" \
            --query 'Item.status.S' \
            --output text 2>/dev/null || echo "error")

        if [ "$DYNAMO_STATUS" = "draft" ]; then
            log_success "Article saved as draft in DynamoDB (status: $DYNAMO_STATUS)"
        else
            log_error "Failed to verify draft status in DynamoDB (status: $DYNAMO_STATUS)"
        fi

        # Check Lambda was NOT triggered (no HTML should exist)
        S3_KEY="static-site/gaming/$ARTICLE_ID/*/index.html"
        if aws s3 ls "s3://$S3_BUCKET/$S3_KEY" --region "$AWS_REGION" 2>/dev/null; then
            log_error "Unexpected: HTML was generated for draft (Lambda should not trigger)"
        else
            log_success "Confirmed: No HTML generated for draft (Lambda not triggered)"
        fi
    else
        log_error "Failed to create draft article"
        echo "Response: $RESPONSE"
        exit 1
    fi
}

# Step 2: Add image to the article
add_image_to_article() {
    log_section "STEP 2: Add Image to Article"

    ARTICLE_ID=$(cat /tmp/test_article_id.txt)

    IMAGE_JSON=$(cat <<EOF
{
    "id": "test-image-1",
    "cdnUrl": "https://img.freepik.com/free-photo/gaming-setup-illuminated-by-neon-lights_23-2150924577.jpg",
    "alt": "Gaming setup with RGB lighting",
    "caption": "Modern gaming setup",
    "width": 1920,
    "height": 1080,
    "s3Key": "images/gaming/test-image-1.jpg"
}
EOF
)

    log_info "Adding image to article $ARTICLE_ID..."

    # Note: This assumes there's an endpoint to add images. If not, we update the whole article
    RESPONSE=$(curl -s -X PUT "$API_URL/api/articles/$ARTICLE_ID" \
        -H "Content-Type: application/json" \
        -H "X-User-Id: $TEST_USER" \
        -d "{
            \"imageMetadata\": {
                \"totalImages\": 1,
                \"images\": [$IMAGE_JSON]
            }
        }")

    if echo "$RESPONSE" | grep -q "\"id\":$ARTICLE_ID"; then
        log_success "Image added to article"

        # Verify in DynamoDB
        IMAGE_COUNT=$(aws dynamodb get-item \
            --table-name "$DYNAMO_TABLE" \
            --key "{\"id\": {\"N\": \"$ARTICLE_ID\"}}" \
            --region "$AWS_REGION" \
            --query 'Item.imageMetadata.M.totalImages.N' \
            --output text 2>/dev/null || echo "0")

        if [ "$IMAGE_COUNT" = "1" ]; then
            log_success "Image metadata saved in DynamoDB (count: $IMAGE_COUNT)"
        else
            log_error "Failed to verify image in DynamoDB"
        fi
    else
        log_error "Failed to add image to article"
    fi
}

# Step 3: Save draft again (Should still NOT trigger Lambda)
save_draft_again() {
    log_section "STEP 3: Save Draft Again (Still No Lambda Trigger)"

    ARTICLE_ID=$(cat /tmp/test_article_id.txt)

    log_info "Updating draft article $ARTICLE_ID..."

    UPDATE_JSON=$(cat <<EOF
{
    "title": "$ARTICLE_TITLE - Updated",
    "excerpt": "Updated excerpt for testing"
}
EOF
)

    RESPONSE=$(curl -s -X PUT "$API_URL/api/articles/$ARTICLE_ID" \
        -H "Content-Type: application/json" \
        -H "X-User-Id: $TEST_USER" \
        -d "$UPDATE_JSON")

    if echo "$RESPONSE" | grep -q "Updated"; then
        log_success "Draft updated successfully"

        # Verify version incremented
        VERSION=$(aws dynamodb get-item \
            --table-name "$DYNAMO_TABLE" \
            --key "{\"id\": {\"N\": \"$ARTICLE_ID\"}}" \
            --region "$AWS_REGION" \
            --query 'Item.contentVersion.N' \
            --output text)

        log_success "Content version: $VERSION"

        # Confirm still no HTML
        S3_KEY="static-site/gaming/$ARTICLE_ID/*/index.html"
        if aws s3 ls "s3://$S3_BUCKET/$S3_KEY" --region "$AWS_REGION" 2>/dev/null; then
            log_error "Unexpected: HTML generated for draft update"
        else
            log_success "Confirmed: No HTML for draft update (Lambda not triggered)"
        fi
    else
        log_error "Failed to update draft"
    fi
}

# Step 4: Publish the article (SHOULD trigger Lambda)
publish_article() {
    log_section "STEP 4: Publish Article (Lambda Trigger Expected)"

    ARTICLE_ID=$(cat /tmp/test_article_id.txt)

    log_info "Publishing article $ARTICLE_ID via .NET API..."

    RESPONSE=$(curl -s -X POST "$API_URL/api/articles/$ARTICLE_ID/publish" \
        -H "X-User-Id: $TEST_USER")

    if echo "$RESPONSE" | grep -q "success\|published"; then
        log_success "Article published successfully"

        # Verify status in DynamoDB
        DYNAMO_STATUS=$(aws dynamodb get-item \
            --table-name "$DYNAMO_TABLE" \
            --key "{\"id\": {\"N\": \"$ARTICLE_ID\"}}" \
            --region "$AWS_REGION" \
            --query 'Item.status.S' \
            --output text)

        if [ "$DYNAMO_STATUS" = "published" ]; then
            log_success "Status updated in DynamoDB: $DYNAMO_STATUS"
        else
            log_error "Status not updated correctly in DynamoDB: $DYNAMO_STATUS"
        fi

        # Extract article slug for URL construction
        SLUG=$(aws dynamodb get-item \
            --table-name "$DYNAMO_TABLE" \
            --key "{\"id\": {\"N\": \"$ARTICLE_ID\"}}" \
            --region "$AWS_REGION" \
            --query 'Item.slug.S' \
            --output text)

        log_info "Article slug: $SLUG"

        # Wait for Lambda to process
        log_info "Waiting for Lambda to generate HTML..."
        sleep 5

        # Check if HTML was generated in S3
        S3_KEY="static-site/gaming/$ARTICLE_ID/$SLUG/index.html"
        if aws s3 ls "s3://$S3_BUCKET/$S3_KEY" --region "$AWS_REGION" 2>/dev/null; then
            log_success "HTML generated and stored in S3"

            # Get file size
            FILE_SIZE=$(aws s3 ls "s3://$S3_BUCKET/$S3_KEY" --region "$AWS_REGION" | awk '{print $3}')
            log_info "HTML file size: $FILE_SIZE bytes"
        else
            log_error "HTML not found in S3 (Lambda may have failed)"
        fi

        # Check CloudFront
        CLOUDFRONT_URL_FULL="$CLOUDFRONT_URL/gaming/$ARTICLE_ID/$SLUG/"
        log_info "Checking CloudFront: $CLOUDFRONT_URL_FULL"

        HTTP_STATUS=$(curl -s -o /dev/null -w "%{http_code}" "$CLOUDFRONT_URL_FULL")
        if [ "$HTTP_STATUS" = "200" ]; then
            log_success "Article accessible via CloudFront (HTTP $HTTP_STATUS)"

            # Check if title is in HTML
            if curl -s "$CLOUDFRONT_URL_FULL" | grep -q "$ARTICLE_TITLE"; then
                log_success "Article content verified in CloudFront response"
            fi
        else
            log_error "Article not accessible via CloudFront (HTTP $HTTP_STATUS)"
        fi

    else
        log_error "Failed to publish article"
        echo "Response: $RESPONSE"
    fi
}

# Step 5: Update published article (SHOULD trigger Lambda regeneration)
update_published_article() {
    log_section "STEP 5: Update Published Article (Lambda Regeneration Expected)"

    ARTICLE_ID=$(cat /tmp/test_article_id.txt)

    log_info "Updating published article $ARTICLE_ID..."

    UPDATE_JSON=$(cat <<EOF
{
    "title": "$ARTICLE_TITLE - Final Update",
    "content": {
        "blocks": [
            {
                "type": "heading",
                "content": "Updated Introduction",
                "level": 2
            },
            {
                "type": "paragraph",
                "content": "This content has been updated after publishing to test regeneration."
            },
            {
                "type": "quote",
                "content": "Testing the regeneration workflow"
            }
        ]
    }
}
EOF
)

    RESPONSE=$(curl -s -X PUT "$API_URL/api/articles/$ARTICLE_ID" \
        -H "Content-Type: application/json" \
        -H "X-User-Id: $TEST_USER" \
        -d "$UPDATE_JSON")

    if echo "$RESPONSE" | grep -q "Final Update"; then
        log_success "Published article updated"

        # Re-publish to trigger regeneration
        log_info "Re-publishing to trigger Lambda regeneration..."

        RESPONSE=$(curl -s -X POST "$API_URL/api/articles/$ARTICLE_ID/publish" \
            -H "X-User-Id: $TEST_USER")

        if echo "$RESPONSE" | grep -q "success"; then
            log_success "Article re-published for regeneration"

            # Wait for Lambda
            sleep 5

            # Verify new content in CloudFront
            SLUG=$(aws dynamodb get-item \
                --table-name "$DYNAMO_TABLE" \
                --key "{\"id\": {\"N\": \"$ARTICLE_ID\"}}" \
                --region "$AWS_REGION" \
                --query 'Item.slug.S' \
                --output text)

            CLOUDFRONT_URL_FULL="$CLOUDFRONT_URL/gaming/$ARTICLE_ID/$SLUG/"

            if curl -s "$CLOUDFRONT_URL_FULL" | grep -q "Updated Introduction"; then
                log_success "Updated content verified in CloudFront"
            else
                log_error "Updated content not found in CloudFront (may be cached)"
            fi
        fi
    else
        log_error "Failed to update published article"
    fi
}

# Main execution
main() {
    echo ""
    echo "╔══════════════════════════════════════════════════════════╗"
    echo "║        16Score End-to-End Integration Test              ║"
    echo "║    Draft → Image Upload → Publish → Regeneration        ║"
    echo "╚══════════════════════════════════════════════════════════╝"
    echo ""

    check_api_health
    create_draft_article
    add_image_to_article
    save_draft_again
    publish_article
    update_published_article

    log_section "Test Summary"

    ARTICLE_ID=$(cat /tmp/test_article_id.txt 2>/dev/null || echo "unknown")
    log_info "Test Article ID: $ARTICLE_ID"

    # Final verification
    if [ -f /tmp/test_article_id.txt ]; then
        FINAL_STATUS=$(aws dynamodb get-item \
            --table-name "$DYNAMO_TABLE" \
            --key "{\"id\": {\"N\": \"$ARTICLE_ID\"}}" \
            --region "$AWS_REGION" \
            --query 'Item.status.S' \
            --output text)

        CONTENT_VERSION=$(aws dynamodb get-item \
            --table-name "$DYNAMO_TABLE" \
            --key "{\"id\": {\"N\": \"$ARTICLE_ID\"}}" \
            --region "$AWS_REGION" \
            --query 'Item.contentVersion.N' \
            --output text)

        GENERATED_VERSION=$(aws dynamodb get-item \
            --table-name "$DYNAMO_TABLE" \
            --key "{\"id\": {\"N\": \"$ARTICLE_ID\"}}" \
            --region "$AWS_REGION" \
            --query 'Item.generatedContentVersion.N' \
            --output text 2>/dev/null || echo "N/A")

        echo ""
        echo "Final State:"
        echo "  Status: $FINAL_STATUS"
        echo "  Content Version: $CONTENT_VERSION"
        echo "  Generated Version: $GENERATED_VERSION"

        if [ "$FINAL_STATUS" = "published" ] && [ "$GENERATED_VERSION" != "N/A" ]; then
            echo ""
            log_success "✅ END-TO-END TEST COMPLETED SUCCESSFULLY!"
        else
            echo ""
            log_error "⚠️ TEST COMPLETED WITH ISSUES"
        fi
    fi

    # Cleanup
    rm -f /tmp/test_article_id.txt
}

# Run the test
main