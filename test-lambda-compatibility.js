#!/usr/bin/env node

/**
 * Test script to verify Lambda code compatibility with STRING format imageMetadata
 * Simulates the exact parsing logic used in DynamoService.getArticle()
 */

const { DynamoDBClient } = require('@aws-sdk/client-dynamodb');
const { DynamoDBDocumentClient, GetCommand } = require('@aws-sdk/lib-dynamodb');

// Load environment variables
require('dotenv').config();

/**
 * Simulate the exact parsing logic from DynamoService.getArticle()
 */
function simulateLambdaProcessing(article) {
    console.log('🔄 Simulating Lambda DynamoService.getArticle() processing...\n');

    // Parse content JSON string to StructuredContent object
    if (typeof article.content === 'string') {
        try {
            console.log('📝 Parsing content field (JSON string)...');
            article.content = JSON.parse(article.content);
            console.log('   ✅ Content parsed successfully');
        } catch (error) {
            console.error(`   ❌ Failed to parse content JSON for article ${article.id}:`, error);
            throw new Error(`Invalid content format in article ${article.id}`);
        }
    } else {
        console.log('📝 Content field is already an object, no parsing needed');
    }

    // Check imageMetadata parsing (this is what we're testing)
    console.log('\n🖼️  Processing imageMetadata field...');
    if (article.imageMetadata) {
        if (typeof article.imageMetadata === 'string') {
            try {
                console.log('   🔤 imageMetadata is a string, parsing JSON...');
                const parsed = JSON.parse(article.imageMetadata);
                article.imageMetadata = parsed;
                console.log('   ✅ imageMetadata parsed successfully');
                console.log(`   📊 Parsed structure: totalImages=${parsed.totalImages}, images.length=${parsed.images?.length || 0}`);
            } catch (error) {
                console.error('   ❌ Failed to parse imageMetadata JSON:', error);
                throw new Error(`Invalid imageMetadata format in article ${article.id}`);
            }
        } else {
            console.log('   🏗️  imageMetadata is already an object, no parsing needed');
        }
    } else {
        console.log('   ℹ️  No imageMetadata field present');
    }

    // Ensure keywords is an array (existing Lambda logic)
    if (article.keywords && typeof article.keywords === 'object' && !Array.isArray(article.keywords)) {
        console.log('\n🏷️  Processing keywords field...');
        const keywordsObj = article.keywords;
        if (keywordsObj instanceof Set) {
            article.keywords = Array.from(keywordsObj);
            console.log('   ✅ Converted Set to Array');
        } else if (keywordsObj.values) {
            article.keywords = Array.from(keywordsObj.values);
            console.log('   ✅ Converted DynamoDB DocumentClient format to Array');
        } else {
            article.keywords = Object.values(keywordsObj);
            console.log('   ✅ Converted object to Array (fallback)');
        }
    } else if (Array.isArray(article.keywords)) {
        console.log('\n🏷️  Keywords is already an array');
    } else {
        console.log('\n🏷️  No keywords field or keywords is primitive');
    }

    return article;
}

async function testLambdaCompatibility() {
    console.log('🧪 Testing Lambda Compatibility with STRING format imageMetadata...');
    console.log('=====================================================================\n');

    // Initialize DynamoDB client
    const dynamoClient = new DynamoDBClient({
        region: process.env.DYNAMO_REGION || 'ap-south-1'
    });

    const docClient = DynamoDBDocumentClient.from(dynamoClient);
    const tableName = process.env.DYNAMO_TABLE || '16score-articles';

    console.log(`📊 Reading from DynamoDB table: ${tableName}`);
    console.log(`🎯 Target article ID: 9999\n`);

    try {
        // Read article 9999
        const command = new GetCommand({
            TableName: tableName,
            Key: { id: 9999 }
        });

        const response = await docClient.send(command);

        if (!response.Item) {
            console.log('❌ Article 9999 not found in DynamoDB');
            return;
        }

        let article = response.Item;
        console.log('✅ Article 9999 retrieved from DynamoDB\n');

        console.log('📋 Raw article data types:');
        console.log(`   content: ${typeof article.content}`);
        console.log(`   imageMetadata: ${typeof article.imageMetadata}`);
        console.log(`   keywords: ${typeof article.keywords}`);

        // Test the Lambda processing logic
        try {
            article = simulateLambdaProcessing(article);

            console.log('\n🎉 SUCCESS: Lambda processing completed without errors!\n');

            console.log('📋 Final processed article data:');
            console.log(`   ID: ${article.id}`);
            console.log(`   Title: ${article.title}`);
            console.log(`   Status: ${article.status}`);
            console.log(`   Content type: ${typeof article.content}`);
            console.log(`   ImageMetadata type: ${typeof article.imageMetadata}`);

            if (article.imageMetadata) {
                console.log('\n🖼️  Final imageMetadata structure:');
                console.log(`   totalImages: ${article.imageMetadata.totalImages}`);
                console.log(`   images.length: ${article.imageMetadata.images?.length || 0}`);

                if (article.imageMetadata.images && article.imageMetadata.images.length > 0) {
                    console.log('   📸 First image:');
                    const img = article.imageMetadata.images[0];
                    console.log(`      id: ${img.id}`);
                    console.log(`      cdnUrl: ${img.cdnUrl}`);
                    console.log(`      alt: ${img.alt}`);
                    console.log(`      dimensions: ${img.width}x${img.height}`);
                }
            }

            // Log what the actual Lambda logging would show
            console.log('\n📊 Lambda-style logging output:');
            console.log(`Article retrieved from DynamoDB (with content & keywords parsing)`, {
                id: article.id,
                title: article.title,
                currentStatus: article.status,
                category: article.category,
                contentVersion: article.contentVersion,
                generatedContentVersion: article.generatedContentVersion,
                hasImageMetadata: !!article.imageMetadata,
                imageCount: article.imageMetadata?.totalImages || 0,
                lastEditedBy: article.lastEditedBy,
                hasUnpublishedChanges: article.publishedContentVersion !== article.contentVersion
            });

        } catch (processingError) {
            console.error('❌ Lambda processing simulation failed:', processingError);
            console.error('\nThis indicates the current Lambda code would fail with this data format.');
        }

    } catch (error) {
        console.error('❌ Error reading from DynamoDB:', error);
    }

    console.log('\n=====================================================================');
    console.log('✅ Lambda compatibility test completed');
}

// Run the test
if (require.main === module) {
    testLambdaCompatibility()
        .then(() => {
            console.log('🏁 Compatibility test finished successfully');
            process.exit(0);
        })
        .catch((error) => {
            console.error('💥 Compatibility test failed:', error);
            process.exit(1);
        });
}

module.exports = { testLambdaCompatibility };