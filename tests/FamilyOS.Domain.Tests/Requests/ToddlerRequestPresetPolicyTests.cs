using FamilyOS.Domain.Common;
using FamilyOS.Domain.Requests;

namespace FamilyOS.Domain.Tests.Requests;

public sealed class ToddlerRequestPresetPolicyTests
{
    [Theory]
    [InlineData("help", "I need help")]
    [InlineData("drink", "Can I have a drink?")]
    [InlineData("snack", "Can I have a snack?")]
    [InlineData("comfort", "I need a cuddle")]
    [InlineData("bathroom", "I need the potty")]
    public void Accepts_only_the_matching_general_request_preset(string code, string title)
    {
        var answers = new Dictionary<string, object?> { ["presetCode"] = code };

        Assert.True(ToddlerRequestPresetPolicy.IsAllowed(RequestTypeCode.General, title, answers));
    }

    [Fact]
    public void Rejects_free_form_titles_and_unknown_preset_codes()
    {
        Assert.False(ToddlerRequestPresetPolicy.IsAllowed(
            RequestTypeCode.General, "Buy me a toy",
            new Dictionary<string, object?> { ["presetCode"] = "help" }));
        Assert.False(ToddlerRequestPresetPolicy.IsAllowed(
            RequestTypeCode.General, "I need help",
            new Dictionary<string, object?> { ["presetCode"] = "custom" }));
    }

    [Fact]
    public void Rejects_non_general_request_types_and_additional_free_form_answers()
    {
        Assert.False(ToddlerRequestPresetPolicy.IsAllowed(
            RequestTypeCode.Money, "I need help",
            new Dictionary<string, object?> { ["presetCode"] = "help" }));
        Assert.False(ToddlerRequestPresetPolicy.IsAllowed(
            RequestTypeCode.General, "I need help",
            new Dictionary<string, object?> { ["presetCode"] = "help", ["details"] = "please" }));
    }
}
