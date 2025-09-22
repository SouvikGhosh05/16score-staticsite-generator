using SixteenScore.Api.DTOs;

namespace SixteenScore.Api.Services;

public interface IImageUploadService
{
    Task<ArticleImageDto> UploadImageAsync(int articleId, IFormFile file, string userId);
    Task<ArticleImageDto> UploadImageFromUrlAsync(int articleId, string imageUrl, string alt, string userId);
    Task<bool> DeleteImageAsync(int articleId, string imageId, string userId);
    Task<string> GenerateCdnUrlAsync(string s3Key);
    Task<bool> ValidateImageAsync(IFormFile file);
}