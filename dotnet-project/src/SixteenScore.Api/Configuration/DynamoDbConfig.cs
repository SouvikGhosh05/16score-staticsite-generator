namespace SixteenScore.Api.Configuration;

public class DynamoDbConfig
{
    public const string SectionName = "DynamoDb";

    public string TableName { get; set; } = string.Empty;
    public string Region { get; set; } = string.Empty;
    public string? LocalEndpoint { get; set; } // For local development with DynamoDB Local
    public string? AccessKey { get; set; } // For local development
    public string? SecretKey { get; set; } // For local development
}