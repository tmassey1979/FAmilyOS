using FamilyOS.Maui.Services;
using Xunit;

namespace FamilyOS.Maui.Tests;

public sealed class ShoppingResultMessageTests
{
    [Theory]
    [InlineData(0, "Your shopping list already has these ingredients. Amounts were updated where needed.")]
    [InlineData(1, "Added 1 new item. Existing items were updated where needed.")]
    [InlineData(5, "Added 5 new items. Existing items were updated where needed.")]
    public void Message_explains_merged_conversions(int added, string expected)
        => Assert.Equal(expected, ShoppingResultMessage.For(added));
}
