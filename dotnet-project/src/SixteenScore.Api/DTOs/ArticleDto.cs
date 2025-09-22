using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using SixteenScore.Api.Models;
using SixteenScore.Api.Converters;

namespace SixteenScore.Api.DTOs;

// Request DTOs
public class CreateArticleRequest
{
    [Required]
    [StringLength(200, MinimumLength = 5)]
    public string Title { get; set; } = string.Empty;

    [Required]
    public string Category { get; set; } = string.Empty;

    [StringLength(500)]
    public string? Excerpt { get; set; }

    [Required]
    public StructuredContentDto Content { get; set; } = new();

    public List<string> Keywords { get; set; } = new();
    public string? MetaTitle { get; set; }
    public string? MetaDescription { get; set; }

    // Image files uploaded with the article
    public List<IFormFile>? Images { get; set; } = new();

    // Image metadata for uploaded images
    public List<UploadImageMetadataDto>? ImageMetadata { get; set; } = new();
}

public class UpdateArticleRequest
{
    [StringLength(200, MinimumLength = 5)]
    public string? Title { get; set; }

    public string? Category { get; set; }

    [StringLength(500)]
    public string? Excerpt { get; set; }

    public StructuredContentDto? Content { get; set; }

    public List<string>? Keywords { get; set; }
    public string? MetaTitle { get; set; }
    public string? MetaDescription { get; set; }

    // Expected version for optimistic locking
    public int ExpectedVersion { get; set; }

    // Image files uploaded with the article update
    public List<IFormFile>? Images { get; set; } = new();

    // Image metadata for uploaded images
    public List<UploadImageMetadataDto>? ImageMetadata { get; set; } = new();

    // Images to delete by ID
    public List<string>? ImagesToDelete { get; set; } = new();
}

public class PublishArticleRequest
{
    public int ExpectedVersion { get; set; }
    public bool ForcePublish { get; set; } = false;
}

public class DeleteArticleRequest
{
    public int ExpectedVersion { get; set; }
    public bool ArchiveImages { get; set; } = true; // Archive S3 images by renaming with '_deleted-content' suffix
    public string DeletionReason { get; set; } = string.Empty; // Optional reason for audit trail
}

// Response DTOs
public class ArticleResponseDto
{
    public int Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Slug { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public string? Excerpt { get; set; }
    public StructuredContentDto Content { get; set; } = new();
    [JsonConverter(typeof(ArticleStatusConverter))]
    public ArticleStatus Status { get; set; }
    public int ContentVersion { get; set; }
    public int? PublishedContentVersion { get; set; }
    public int? GeneratedContentVersion { get; set; }
    public ArticleImageMetadataDto? ImageMetadata { get; set; }
    public string? FeaturedImageId { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public DateTime? PublishedAt { get; set; }
    public DateTime? DeletedAt { get; set; }
    public string CreatedBy { get; set; } = string.Empty;
    public string LastEditedBy { get; set; } = string.Empty;
    public string? PublishedBy { get; set; }
    public string? DeletedBy { get; set; }
    public string? MetaTitle { get; set; }
    public string? MetaDescription { get; set; }
    public List<string> Keywords { get; set; } = new();
    public string? LiveUrl { get; set; }
    public DateTime? LastGenerated { get; set; }
    public bool HasUngeneratedChanges { get; set; }
}

public class ArticleListItemDto
{
    public int Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Slug { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public string? Excerpt { get; set; }
    [JsonConverter(typeof(ArticleStatusConverter))]
    public ArticleStatus Status { get; set; }
    public int ContentVersion { get; set; }
    public int? PublishedContentVersion { get; set; }
    public int? GeneratedContentVersion { get; set; }
    public string? FeaturedImageId { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public DateTime? PublishedAt { get; set; }
    public DateTime? DeletedAt { get; set; }
    public string CreatedBy { get; set; } = string.Empty;
    public string LastEditedBy { get; set; } = string.Empty;
    public string? PublishedBy { get; set; }
    public string? DeletedBy { get; set; }
    public bool HasUngeneratedChanges { get; set; }
    public string? LiveUrl { get; set; }
}

public class StructuredContentDto
{
    public List<ContentBlockDto> Blocks { get; set; } = new();
    public List<ImagePositionDto>? ImagePositions { get; set; } = new();
}

public class ImagePositionDto
{
    public int AfterBlock { get; set; }
    public string ImageId { get; set; } = string.Empty;
}

public class ContentBlockDto
{
    [Required]
    [JsonConverter(typeof(ContentBlockTypeConverter))]
    public ContentBlockType Type { get; set; }

    [Required]
    public string Content { get; set; } = string.Empty;

    public int? Level { get; set; }

    [JsonConverter(typeof(ListTypeConverter))]
    public ListType? ListType { get; set; }

    public string? Language { get; set; }
}

public class ArticleImageMetadataDto
{
    public int TotalImages { get; set; }
    public List<ArticleImageDto> Images { get; set; } = new();
}

public class ArticleImageDto
{
    public string Id { get; set; } = string.Empty;
    public string CdnUrl { get; set; } = string.Empty;
    public string Alt { get; set; } = string.Empty;
    public string? Caption { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }
    public string? S3Key { get; set; }
    public DateTime UploadedAt { get; set; }
    public string UploadedBy { get; set; } = string.Empty;

    // Optional additional URLs for .NET management
    public string? OriginalUrl { get; set; }
    public string? OptimizedUrl { get; set; }
    public string? ThumbnailUrl { get; set; }
}

// Lambda Integration DTOs - MUST match Lambda expected format
public class LambdaGenerationRequest
{
    public string Action { get; set; } = "generate_static_html"; // generate_static_html | delete_static_html
    public int ArticleId { get; set; }
    public string? TriggerSource { get; set; } = "admin-panel";
    public string? AdminUser { get; set; } = string.Empty;
}

// Lambda response matching exact TypeScript interface
public class LambdaGenerationResponse
{
    public bool Success { get; set; }
    public string Message { get; set; } = string.Empty;
    public string? Url { get; set; }
    public string? GenerationTime { get; set; }
    public LambdaMetadata? Metadata { get; set; }
}

// Metadata structure matching Lambda response
public class LambdaMetadata
{
    public string? S3Key { get; set; }
    public string? Category { get; set; }
    public string? Slug { get; set; }
    public string? Title { get; set; }
    public int? HtmlSize { get; set; }
    public List<string>? CachePaths { get; set; }
    public int? ImagesFromCDN { get; set; }
    public int? ContentVersion { get; set; }
    public string? CurrentStatus { get; set; }
    public string? Note { get; set; }
}

// Admin recovery request
public class SyncStatusRequest
{
    public string Reason { get; set; } = string.Empty;
}


// Set featured image request
public class SetFeaturedImageRequest
{
    public string ImageId { get; set; } = string.Empty;
}

// Upload image metadata for multipart forms
public class UploadImageMetadataDto
{
    public string? Alt { get; set; }
    public string? Caption { get; set; }
    public bool IsFeatured { get; set; } = false;
    public int? InsertAfterBlock { get; set; } // Block index to insert the image after
}

// Upload image from URL request
public class UploadImageFromUrlRequest
{
    [Required]
    public string ImageUrl { get; set; } = string.Empty;
    public string? Alt { get; set; }
    public string? Caption { get; set; }
    public bool IsFeatured { get; set; } = false;
    public int? InsertAfterBlock { get; set; }
}