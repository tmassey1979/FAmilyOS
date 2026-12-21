using System.Text.Json;
using FamilyOS.Maui.Services;
using ServerQuestionType = FamilyOS.Domain.Common.QuestionType;
using Xunit;

namespace FamilyOS.Maui.Tests;

/// <summary>
/// Contract between the server's QuestionType enum (linked from FamilyOS.Domain) and the
/// MAUI request form renderer (#35). Adding a server type without renderer support fails here.
/// </summary>
public sealed class RequestQuestionTypePolicyTests
{
    private static JsonElement Question(string typeJson)
        => JsonDocument.Parse($"{{\"key\":\"k\",\"label\":\"L\",\"type\":{typeJson}}}").RootElement.Clone();

    public static TheoryData<ServerQuestionType> ServerTypes()
    {
        var data = new TheoryData<ServerQuestionType>();
        foreach (var type in Enum.GetValues<ServerQuestionType>())
            data.Add(type);
        return data;
    }

    [Theory]
    [MemberData(nameof(ServerTypes))]
    public void Every_server_question_type_name_is_supported_with_the_same_value(ServerQuestionType type)
    {
        var parsed = RequestQuestionTypePolicy.Parse(Question($"\"{type}\""));

        Assert.True(parsed.IsSupported, $"MAUI request renderer does not support server question type {type}.");
        Assert.Equal((int)type, parsed.Type);
    }

    [Theory]
    [MemberData(nameof(ServerTypes))]
    public void Every_server_question_type_number_is_supported(ServerQuestionType type)
    {
        var parsed = RequestQuestionTypePolicy.Parse(Question(((int)type).ToString()));

        Assert.True(parsed.IsSupported);
        Assert.Equal((int)type, parsed.Type);
    }

    [Fact]
    public void Renderer_supports_no_types_the_server_does_not_define()
    {
        var serverValues = Enum.GetValues<ServerQuestionType>().Select(x => (int)x).ToHashSet();

        Assert.All(RequestQuestionTypePolicy.SupportedTypes, value => Assert.Contains(value, serverValues));
    }

    [Theory]
    [InlineData("\"Signature\"", "Signature")]
    [InlineData("\"photo_upload\"", "photo_upload")]
    [InlineData("42", "42")]
    [InlineData("true", "True")]
    public void Unknown_types_are_reported_and_fall_back_to_text(string typeJson, string raw)
    {
        var parsed = RequestQuestionTypePolicy.Parse(Question(typeJson));

        Assert.False(parsed.IsSupported);
        Assert.Equal(RequestQuestionTypePolicy.Text, parsed.Type);
        Assert.Equal(raw, parsed.RawValue);
    }

    [Theory]
    [InlineData("\"money-amount\"", RequestQuestionTypePolicy.MoneyAmount)]
    [InlineData("\"Person Selection\"", RequestQuestionTypePolicy.PersonSelection)]
    [InlineData("\"YESNO\"", RequestQuestionTypePolicy.YesNo)]
    public void Type_names_are_normalized(string typeJson, int expected)
    {
        var parsed = RequestQuestionTypePolicy.Parse(Question(typeJson));

        Assert.True(parsed.IsSupported);
        Assert.Equal(expected, parsed.Type);
    }

    [Fact]
    public void Missing_or_null_type_is_plain_text()
    {
        Assert.Equal(new RequestQuestionTypePolicy.ParsedQuestionType(RequestQuestionTypePolicy.Text, true, string.Empty),
            RequestQuestionTypePolicy.Parse(JsonDocument.Parse("{\"key\":\"k\"}").RootElement));
        Assert.True(RequestQuestionTypePolicy.Parse(Question("null")).IsSupported);
    }
}
