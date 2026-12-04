using System.Net;
using System.Text.Json;

namespace FamilyOS.Maui.Services.Api;

/// <summary>Extracts safe, user-facing messages from ASP.NET ProblemDetails responses.</summary>
public static class FamilyApiErrorParser
{
    private const int MaximumPlainTextLength = 240;

    public static string GetMessage(HttpStatusCode statusCode, string? responseBody, string fallback)
    {
        if (!string.IsNullOrWhiteSpace(responseBody))
        {
            var parsed = TryReadProblemDetails(responseBody);
            if (!string.IsNullOrWhiteSpace(parsed))
                return parsed;

            var plainText = responseBody.Trim();
            if (plainText.Length > 0
                && plainText.Length <= MaximumPlainTextLength
                && !plainText.StartsWith("<", StringComparison.Ordinal))
                return plainText;
        }

        return statusCode switch
        {
            HttpStatusCode.Unauthorized => "Your session has expired. Sign in again.",
            HttpStatusCode.Forbidden => "You do not have permission to perform this action.",
            HttpStatusCode.TooManyRequests => "FamilyOS is receiving too many requests. Wait a moment and try again.",
            HttpStatusCode.RequestTimeout => "The request timed out. Check your connection and try again.",
            _ when (int)statusCode >= 500 => "FamilyOS is temporarily unavailable. Try again shortly.",
            _ => fallback
        };
    }

    private static string? TryReadProblemDetails(string body)
    {
        try
        {
            using var document = JsonDocument.Parse(body);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
                return null;

            foreach (var name in new[] { "detail", "error", "message", "title" })
            {
                var value = FindProperty(document.RootElement, name);
                if (value is { ValueKind: JsonValueKind.String })
                {
                    var message = value.Value.GetString();
                    if (!string.IsNullOrWhiteSpace(message))
                        return message.Trim();
                }
            }

            var errors = FindProperty(document.RootElement, "errors");
            if (errors is { ValueKind: JsonValueKind.Object })
            {
                var messages = new List<string>();
                foreach (var property in errors.Value.EnumerateObject())
                {
                    if (property.Value.ValueKind == JsonValueKind.String)
                    {
                        var value = property.Value.GetString();
                        if (!string.IsNullOrWhiteSpace(value))
                            messages.Add($"{property.Name}: {value.Trim()}");
                    }
                    else if (property.Value.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var item in property.Value.EnumerateArray())
                        {
                            if (item.ValueKind != JsonValueKind.String)
                                continue;
                            var value = item.GetString();
                            if (!string.IsNullOrWhiteSpace(value))
                                messages.Add($"{property.Name}: {value.Trim()}");
                            if (messages.Count == 3)
                                break;
                        }
                    }

                    if (messages.Count == 3)
                        break;
                }

                if (messages.Count > 0)
                    return string.Join(" ", messages);
            }
        }
        catch (JsonException)
        {
            // Non-JSON error responses are handled by the bounded plain-text fallback.
        }

        return null;
    }

    private static JsonElement? FindProperty(JsonElement element, string name)
    {
        foreach (var property in element.EnumerateObject())
            if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
                return property.Value;

        return null;
    }
}
