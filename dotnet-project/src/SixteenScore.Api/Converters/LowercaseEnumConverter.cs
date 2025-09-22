using System.Text.Json;
using System.Text.Json.Serialization;

namespace SixteenScore.Api.Converters;

/// <summary>
/// Custom JSON converter that serializes enums as lowercase strings
/// to match Lambda/TypeScript expectations
/// </summary>
public class LowercaseEnumConverter<T> : JsonConverter<T> where T : struct, Enum
{
    public override T Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.String)
        {
            var stringValue = reader.GetString();
            if (!string.IsNullOrEmpty(stringValue))
            {
                // Try to parse case-insensitive
                if (Enum.TryParse<T>(stringValue, true, out var result))
                {
                    return result;
                }
            }
        }
        else if (reader.TokenType == JsonTokenType.Number)
        {
            // Handle numeric values for backward compatibility
            var intValue = reader.GetInt32();
            if (Enum.IsDefined(typeof(T), intValue))
            {
                return (T)Enum.ToObject(typeof(T), intValue);
            }
        }

        throw new JsonException($"Unable to convert \"{reader.GetString()}\" to enum type {typeof(T)}");
    }

    public override void Write(Utf8JsonWriter writer, T value, JsonSerializerOptions options)
    {
        // Write enum as lowercase string
        writer.WriteStringValue(value.ToString().ToLowerInvariant());
    }
}

/// <summary>
/// Specific converter for ContentBlockType enum
/// </summary>
public class ContentBlockTypeConverter : LowercaseEnumConverter<SixteenScore.Api.Models.ContentBlockType>
{
}

/// <summary>
/// Specific converter for ListType enum
/// </summary>
public class ListTypeConverter : LowercaseEnumConverter<SixteenScore.Api.Models.ListType>
{
}

/// <summary>
/// Specific converter for ArticleStatus enum
/// </summary>
public class ArticleStatusConverter : LowercaseEnumConverter<SixteenScore.Api.Models.ArticleStatus>
{
}