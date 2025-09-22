namespace SixteenScore.Api.Configuration;

public class S3Config
{
    public const string SectionName = "AWS:S3";

    public string ImageBucket { get; set; } = string.Empty;
    public string StaticBucket { get; set; } = string.Empty;
    public string Region { get; set; } = "us-east-1";
}

public class CdnConfig
{
    public const string SectionName = "CDN";

    public string BaseUrl { get; set; } = string.Empty;
    public string DistributionId { get; set; } = string.Empty;
    public bool EnableImageOptimization { get; set; } = true;
    public int MaxImageWidth { get; set; } = 2048;
    public int MaxImageHeight { get; set; } = 2048;
}