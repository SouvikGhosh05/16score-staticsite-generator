namespace SixteenScore.Api.Configuration;

public class LambdaConfig
{
    public const string SectionName = "Lambda";

    public string BaseUrl { get; set; } = string.Empty;
    public int TimeoutSeconds { get; set; } = 30;
    public int RetryAttempts { get; set; } = 3;
    public string? ApiKey { get; set; } // If Lambda is protected by API Gateway
}