using FamilyOS.Domain.Common;

namespace FamilyOS.Domain.Requests;

/// <summary>
/// The only request choices exposed to members in the toddler experience.
/// These values are deliberately finite so toddler requests never accept
/// free-form titles or descriptions.
/// </summary>
public static class ToddlerRequestPresetPolicy
{
    private static readonly IReadOnlyDictionary<string, string> Titles =
        new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["help"] = "I need help",
            ["drink"] = "Can I have a drink?",
            ["snack"] = "Can I have a snack?",
            ["comfort"] = "I need a cuddle",
            ["bathroom"] = "I need the potty"
        };

    public static IReadOnlyCollection<string> Codes => Titles.Keys.ToArray();

    public static bool IsAllowed(
        RequestTypeCode type,
        string title,
        IReadOnlyDictionary<string, object?> answers)
    {
        if (type != RequestTypeCode.General || answers.Count != 1
            || !answers.TryGetValue("presetCode", out var value))
            return false;

        var code = value?.ToString();
        return code is not null
            && Titles.TryGetValue(code, out var expectedTitle)
            && string.Equals(title, expectedTitle, StringComparison.Ordinal);
    }
}
