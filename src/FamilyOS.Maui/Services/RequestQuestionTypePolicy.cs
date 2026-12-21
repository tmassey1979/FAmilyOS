using System.Text.Json;

namespace FamilyOS.Maui.Services;

/// <summary>
/// Maps the server's request question types (FamilyOS.Domain.Common.QuestionType) to the
/// renderer. The numeric values mirror the server enum. A type this app version does not know
/// is reported as unsupported instead of being silently rendered as plain text.
/// </summary>
public static class RequestQuestionTypePolicy
{
    public const int Text = 0;
    public const int Number = 1;
    public const int Boolean = 2;
    public const int Choice = 3;
    public const int DateTime = 4;
    public const int Multiline = 5;
    public const int PersonSelection = 6;
    public const int Location = 7;
    public const int YesNo = 8;
    public const int MoneyAmount = 9;
    public const int Date = 10;

    public const string UnsupportedNotice =
        "This question needs a newer version of FamilyOS. You can answer it as text, or update the app.";

    private static readonly Dictionary<string, int> KnownTypes = new(StringComparer.Ordinal)
    {
        ["text"] = Text,
        ["number"] = Number,
        ["boolean"] = Boolean,
        ["choice"] = Choice,
        ["datetime"] = DateTime,
        ["multiline"] = Multiline,
        ["personselection"] = PersonSelection,
        ["location"] = Location,
        ["yesno"] = YesNo,
        ["moneyamount"] = MoneyAmount,
        ["date"] = Date,
    };

    public static IReadOnlyCollection<int> SupportedTypes => KnownTypes.Values;

    public readonly record struct ParsedQuestionType(int Type, bool IsSupported, string RawValue);

    /// <summary>
    /// Reads <paramref name="property"/> from a question definition. The API sends enum names
    /// ("MoneyAmount"); older payloads may send numbers. Missing type means plain text.
    /// </summary>
    public static ParsedQuestionType Parse(JsonElement question, string property = "type")
    {
        if (question.ValueKind != JsonValueKind.Object || !question.TryGetProperty(property, out var value)
            || value.ValueKind is JsonValueKind.Null or JsonValueKind.Undefined)
            return new(Text, true, string.Empty);

        if (value.ValueKind == JsonValueKind.Number)
        {
            return value.TryGetInt32(out var numeric) && KnownTypes.ContainsValue(numeric)
                ? new(numeric, true, numeric.ToString(System.Globalization.CultureInfo.InvariantCulture))
                : new(Text, false, value.GetRawText());
        }

        if (value.ValueKind != JsonValueKind.String)
            return new(Text, false, value.ValueKind.ToString());

        var raw = value.GetString() ?? string.Empty;
        var normalized = new string(raw.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();
        if (normalized.Length == 0)
            return new(Text, true, raw);

        return KnownTypes.TryGetValue(normalized, out var type)
            ? new(type, true, raw)
            : new(Text, false, raw);
    }
}
