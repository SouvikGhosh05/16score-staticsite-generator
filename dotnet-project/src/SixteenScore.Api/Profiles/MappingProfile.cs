using AutoMapper;
using SixteenScore.Api.DTOs;
using SixteenScore.Api.Models;

namespace SixteenScore.Api.Profiles;

public class MappingProfile : Profile
{
    public MappingProfile()
    {
        // Article mappings
        CreateMap<Article, ArticleResponseDto>();
        CreateMap<Article, ArticleListItemDto>();

        // Request to Model mappings
        CreateMap<CreateArticleRequest, Article>()
            .ForMember(dest => dest.Id, opt => opt.Ignore())
            .ForMember(dest => dest.Slug, opt => opt.Ignore())
            .ForMember(dest => dest.Status, opt => opt.Ignore())
            .ForMember(dest => dest.ContentVersion, opt => opt.Ignore())
            .ForMember(dest => dest.PublishedContentVersion, opt => opt.Ignore())
            .ForMember(dest => dest.GeneratedContentVersion, opt => opt.Ignore())
            .ForMember(dest => dest.CreatedAt, opt => opt.Ignore())
            .ForMember(dest => dest.UpdatedAt, opt => opt.Ignore())
            .ForMember(dest => dest.PublishedAt, opt => opt.Ignore())
            .ForMember(dest => dest.DeletedAt, opt => opt.Ignore())
            .ForMember(dest => dest.CreatedBy, opt => opt.Ignore())
            .ForMember(dest => dest.LastEditedBy, opt => opt.Ignore())
            .ForMember(dest => dest.PublishedBy, opt => opt.Ignore())
            .ForMember(dest => dest.DeletedBy, opt => opt.Ignore())
            .ForMember(dest => dest.LiveUrl, opt => opt.Ignore())
            .ForMember(dest => dest.LastGenerated, opt => opt.Ignore())
            .ForMember(dest => dest.HasUngeneratedChanges, opt => opt.Ignore())
            .ForMember(dest => dest.FeaturedImageId, opt => opt.Ignore())
            .ForMember(dest => dest.ImageMetadata, opt => opt.Ignore()); // Handle separately due to image uploads

        // Content mappings
        CreateMap<StructuredContent, StructuredContentDto>().ReverseMap();
        CreateMap<ContentBlock, ContentBlockDto>().ReverseMap();
        CreateMap<ImagePosition, ImagePositionDto>().ReverseMap();

        // Image mappings
        CreateMap<ArticleImageMetadata, ArticleImageMetadataDto>().ReverseMap();
        CreateMap<ArticleImage, ArticleImageDto>().ReverseMap();

        // Request DTOs mappings
        CreateMap<UploadImageMetadataDto, ArticleImage>()
            .ForMember(dest => dest.Id, opt => opt.Ignore())
            .ForMember(dest => dest.CdnUrl, opt => opt.Ignore())
            .ForMember(dest => dest.Width, opt => opt.Ignore())
            .ForMember(dest => dest.Height, opt => opt.Ignore())
            .ForMember(dest => dest.S3Key, opt => opt.Ignore())
            .ForMember(dest => dest.UploadedAt, opt => opt.Ignore())
            .ForMember(dest => dest.UploadedBy, opt => opt.Ignore())
            .ForMember(dest => dest.OriginalUrl, opt => opt.Ignore())
            .ForMember(dest => dest.OptimizedUrl, opt => opt.Ignore())
            .ForMember(dest => dest.ThumbnailUrl, opt => opt.Ignore());
    }
}