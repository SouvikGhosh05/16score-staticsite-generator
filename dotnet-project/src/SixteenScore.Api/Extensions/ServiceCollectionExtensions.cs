using AutoMapper;
using SixteenScore.Api.DTOs;
using SixteenScore.Api.Models;

namespace SixteenScore.Api.Extensions;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddAutoMapper(this IServiceCollection services)
    {
        services.AddAutoMapper(typeof(ArticleMappingProfile));
        return services;
    }
}

public class ArticleMappingProfile : Profile
{
    public ArticleMappingProfile()
    {
        // Article mappings
        CreateMap<Article, ArticleResponseDto>()
            .ForMember(dest => dest.HasUngeneratedChanges, opt => opt.MapFrom(src => src.HasUngeneratedChanges));

        CreateMap<Article, ArticleListItemDto>()
            .ForMember(dest => dest.HasUngeneratedChanges, opt => opt.MapFrom(src => src.HasUngeneratedChanges));

        CreateMap<CreateArticleRequest, Article>()
            .ForMember(dest => dest.Id, opt => opt.Ignore())
            .ForMember(dest => dest.Slug, opt => opt.Ignore())
            .ForMember(dest => dest.Status, opt => opt.Ignore())
            .ForMember(dest => dest.ContentVersion, opt => opt.Ignore())
            .ForMember(dest => dest.GeneratedContentVersion, opt => opt.Ignore())
            .ForMember(dest => dest.ImageMetadata, opt => opt.Ignore())
            .ForMember(dest => dest.FeaturedImageId, opt => opt.Ignore())
            .ForMember(dest => dest.CreatedAt, opt => opt.Ignore())
            .ForMember(dest => dest.UpdatedAt, opt => opt.Ignore())
            .ForMember(dest => dest.PublishedAt, opt => opt.Ignore())
            .ForMember(dest => dest.LiveUrl, opt => opt.Ignore())
            .ForMember(dest => dest.LastGenerated, opt => opt.Ignore())
            .ForMember(dest => dest.LastEditedBy, opt => opt.Ignore());

        // Content mappings
        CreateMap<StructuredContent, StructuredContentDto>().ReverseMap();
        CreateMap<ContentBlock, ContentBlockDto>().ReverseMap();
        CreateMap<ArticleImage, ArticleImageDto>().ReverseMap();
        CreateMap<ImagePosition, ImagePositionDto>().ReverseMap();
    }
}