using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;
using SixteenScore.Api.Converters;

namespace SixteenScore.Api.Models;

public class Article
{
    public int Id { get; set; }

    [Required]
    [StringLength(200)]
    public string Title { get; set; } = string.Empty;

    public string Slug { get; set; } = string.Empty;

    [Required]
    public string Category { get; set; } = string.Empty;

    [StringLength(500)]
    public string? Excerpt { get; set; }

    // Editor-Friendly Structured Content
    public StructuredContent Content { get; set; } = new();

    // Explicit Status Management (handled by .NET)
    [JsonConverter(typeof(ArticleStatusConverter))]
    public ArticleStatus Status { get; set; } = ArticleStatus.Draft;

    // Version Tracking (matching Lambda expected format)
    public int ContentVersion { get; set; } = 1;
    public int? PublishedContentVersion { get; set; } // Which content version was published
    public int? GeneratedContentVersion { get; set; } // Updated by Lambda

    // Timestamps (matching Lambda expected format)
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? PublishedAt { get; set; }
    public DateTime? DeletedAt { get; set; } // When deleted (null if never deleted)

    // Ownership Tracking (matching Lambda expected format)
    public string CreatedBy { get; set; } = string.Empty;
    public string LastEditedBy { get; set; } = string.Empty;
    public string? PublishedBy { get; set; } // Who published it
    public string? DeletedBy { get; set; } // Who deleted it
    public string? DeletionReason { get; set; } // Reason for deletion (for audit)

    // SEO & Metadata
    public string? MetaTitle { get; set; }
    public string? MetaDescription { get; set; }
    public List<string> Keywords { get; set; } = new();

    // Featured image (matching Lambda expected format)
    public string? FeaturedImageId { get; set; } // References an image in imageMetadata.images

    // Image Management (matching Lambda expected format)
    public ArticleImageMetadata? ImageMetadata { get; set; }

    // Generation Metadata (updated by Lambda)
    public string? LiveUrl { get; set; }
    public DateTime? LastGenerated { get; set; }

    // Helper Properties
    public bool HasUngeneratedChanges => ContentVersion > (GeneratedContentVersion ?? 0);
    public bool IsPublished => Status == ArticleStatus.Published;
    public bool IsDraft => Status == ArticleStatus.Draft;
}

// Matching Lambda expected format for image metadata
public class ArticleImageMetadata
{
    public int TotalImages { get; set; } // Max 5
    public List<ArticleImage> Images { get; set; } = new();
}

public enum ArticleStatus
{
    Draft,
    Published,
    Deleted
}

public class StructuredContent
{
    [JsonPropertyName("blocks")]
    public List<ContentBlock> Blocks { get; set; } = new();

    // Image positions matching Lambda expected format
    [JsonPropertyName("imagePositions")]
    public List<ImagePosition>? ImagePositions { get; set; } = new();
}

public class ImagePosition
{
    [JsonPropertyName("afterBlock")]
    public int AfterBlock { get; set; } // Index of block after which image appears

    [JsonPropertyName("imageId")]
    public string ImageId { get; set; } = string.Empty; // References image in imageMetadata.images
}

public class ContentBlock
{
    [Required]
    [JsonPropertyName("type")]
    [JsonConverter(typeof(ContentBlockTypeConverter))]
    public ContentBlockType Type { get; set; }

    [Required]
    [JsonPropertyName("content")]
    public string Content { get; set; } = string.Empty;

    // For headings (1-6)
    [JsonPropertyName("level")]
    public int? Level { get; set; }

    // For lists (matching Lambda expected format)
    [JsonPropertyName("listType")]
    [JsonConverter(typeof(ListTypeConverter))]
    public ListType? ListType { get; set; }

    // For code blocks
    [JsonPropertyName("language")]
    public string? Language { get; set; }
}

public enum ContentBlockType
{
    Paragraph,
    Heading,
    List,
    Quote,
    Code
}

// Matching Lambda expected format
public enum ListType
{
    Ordered,    // Changed from 'Numbered'
    Unordered   // Changed from 'Bullet'
}

// Updated to match Lambda expected format
public class ArticleImage
{
    public string Id { get; set; } = string.Empty;
    public string CdnUrl { get; set; } = string.Empty;  // Primary URL used by Lambda
    public string Alt { get; set; } = string.Empty;
    public string? Caption { get; set; }
    public int Width { get; set; }
    public int Height { get; set; }
    public string? S3Key { get; set; } // S3 key for reference
    public DateTime UploadedAt { get; set; } = DateTime.UtcNow;
    public string UploadedBy { get; set; } = string.Empty;

    // Optional additional URLs for .NET management
    public string? OriginalUrl { get; set; }
    public string? OptimizedUrl { get; set; }
    public string? ThumbnailUrl { get; set; }
}