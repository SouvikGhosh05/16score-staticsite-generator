using System.Text.RegularExpressions;

namespace SixteenScore.Api.Services;

public interface ISlugHelper
{
    string GenerateSlug(string text);
}

public class SlugHelper : ISlugHelper
{
    public string GenerateSlug(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return string.Empty;

        // Convert to lowercase and replace spaces/special chars with hyphens
        var slug = text.ToLowerInvariant();

        // Replace spaces and multiple consecutive spaces with single hyphen
        slug = Regex.Replace(slug, @"\s+", "-");

        // Remove special characters except hyphens and alphanumeric
        slug = Regex.Replace(slug, @"[^a-z0-9\-]", "");

        // Remove multiple consecutive hyphens
        slug = Regex.Replace(slug, @"-+", "-");

        // Remove leading/trailing hyphens
        slug = slug.Trim('-');

        return slug;
    }
}