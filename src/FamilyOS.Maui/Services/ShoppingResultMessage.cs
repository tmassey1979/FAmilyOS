namespace FamilyOS.Maui.Services;

/// <summary>
/// Wording after sending meals or recipes to shopping. The server merges repeat conversions into
/// existing lines (updating amounts) instead of adding duplicates, so zero new lines is a normal result.
/// </summary>
public static class ShoppingResultMessage
{
    public static string For(int added) => added switch
    {
        <= 0 => "Your shopping list already has these ingredients. Amounts were updated where needed.",
        1 => "Added 1 new item. Existing items were updated where needed.",
        _ => $"Added {added} new items. Existing items were updated where needed."
    };
}
