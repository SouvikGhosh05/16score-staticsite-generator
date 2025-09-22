using System.Text.Json;
using System.Text.Json.Serialization;

namespace SixteenScore.Api.Converters;

/// <summary>
/// Custom JSON converter to ensure all DateTime values are serialized as Indian timezone (IST)
/// This ensures consistency between API responses and DynamoDB storage with Indian timezone
/// </summary>
public class IndianTimeZoneConverter : JsonConverter<DateTime>
{
    private static readonly TimeZoneInfo IndianTimeZone = GetIndianTimeZone();

    private static TimeZoneInfo GetIndianTimeZone()
    {
        try
        {
            // Try Linux/Unix timezone first
            return TimeZoneInfo.FindSystemTimeZoneById("Asia/Kolkata");
        }
        catch (TimeZoneNotFoundException)
        {
            try
            {
                // Fallback to Windows timezone
                return TimeZoneInfo.FindSystemTimeZoneById("India Standard Time");
            }
            catch (TimeZoneNotFoundException)
            {
                // Final fallback: create custom timezone
                return TimeZoneInfo.CreateCustomTimeZone(
                    "IST",
                    TimeSpan.FromHours(5.5),
                    "India Standard Time",
                    "IST"
                );
            }
        }
    }

    public override DateTime Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        var dateTimeString = reader.GetString();
        if (DateTime.TryParse(dateTimeString, out var dateTime))
        {
            // If no timezone info, assume it's already in Indian timezone
            if (dateTime.Kind == DateTimeKind.Unspecified)
            {
                return DateTime.SpecifyKind(dateTime, DateTimeKind.Local);
            }

            // Convert to Indian timezone
            return TimeZoneInfo.ConvertTime(dateTime, IndianTimeZone);
        }
        throw new JsonException($"Unable to parse DateTime: {dateTimeString}");
    }

    public override void Write(Utf8JsonWriter writer, DateTime value, JsonSerializerOptions options)
    {
        // Convert to Indian timezone and serialize with +05:30 offset
        DateTime indianTime;

        if (value.Kind == DateTimeKind.Unspecified)
        {
            // Assume it's already in Indian timezone
            indianTime = DateTime.SpecifyKind(value, DateTimeKind.Local);
        }
        else
        {
            // Convert to Indian timezone
            indianTime = TimeZoneInfo.ConvertTime(value, IndianTimeZone);
        }

        // Format with Indian timezone offset (+05:30)
        var offset = IndianTimeZone.GetUtcOffset(indianTime);
        var offsetString = $"{offset.Hours:D2}:{offset.Minutes:D2}";
        var sign = offset >= TimeSpan.Zero ? "+" : "-";

        writer.WriteStringValue($"{indianTime:yyyy-MM-ddTHH:mm:ss.ffffff}{sign}{offsetString}");
    }
}

/// <summary>
/// Custom JSON converter for nullable DateTime values
/// </summary>
public class IndianNullableTimeZoneConverter : JsonConverter<DateTime?>
{
    private static readonly TimeZoneInfo IndianTimeZone = GetIndianTimeZone();

    private static TimeZoneInfo GetIndianTimeZone()
    {
        try
        {
            // Try Linux/Unix timezone first
            return TimeZoneInfo.FindSystemTimeZoneById("Asia/Kolkata");
        }
        catch (TimeZoneNotFoundException)
        {
            try
            {
                // Fallback to Windows timezone
                return TimeZoneInfo.FindSystemTimeZoneById("India Standard Time");
            }
            catch (TimeZoneNotFoundException)
            {
                // Final fallback: create custom timezone
                return TimeZoneInfo.CreateCustomTimeZone(
                    "IST",
                    TimeSpan.FromHours(5.5),
                    "India Standard Time",
                    "IST"
                );
            }
        }
    }

    public override DateTime? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType == JsonTokenType.Null)
            return null;

        var dateTimeString = reader.GetString();
        if (DateTime.TryParse(dateTimeString, out var dateTime))
        {
            // If no timezone info, assume it's already in Indian timezone
            if (dateTime.Kind == DateTimeKind.Unspecified)
            {
                return DateTime.SpecifyKind(dateTime, DateTimeKind.Local);
            }

            // Convert to Indian timezone
            return TimeZoneInfo.ConvertTime(dateTime, IndianTimeZone);
        }
        throw new JsonException($"Unable to parse DateTime: {dateTimeString}");
    }

    public override void Write(Utf8JsonWriter writer, DateTime? value, JsonSerializerOptions options)
    {
        if (value == null)
        {
            writer.WriteNullValue();
            return;
        }

        // Convert to Indian timezone and serialize with +05:30 offset
        DateTime indianTime;

        if (value.Value.Kind == DateTimeKind.Unspecified)
        {
            // Assume it's already in Indian timezone
            indianTime = DateTime.SpecifyKind(value.Value, DateTimeKind.Local);
        }
        else
        {
            // Convert to Indian timezone
            indianTime = TimeZoneInfo.ConvertTime(value.Value, IndianTimeZone);
        }

        // Format with Indian timezone offset (+05:30)
        var offset = IndianTimeZone.GetUtcOffset(indianTime);
        var offsetString = $"{offset.Hours:D2}:{offset.Minutes:D2}";
        var sign = offset >= TimeSpan.Zero ? "+" : "-";

        writer.WriteStringValue($"{indianTime:yyyy-MM-ddTHH:mm:ss.ffffff}{sign}{offsetString}");
    }
}