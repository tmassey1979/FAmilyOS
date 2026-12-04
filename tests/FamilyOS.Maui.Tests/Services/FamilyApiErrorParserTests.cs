using System.Net;
using FamilyOS.Maui.Services.Api;
using Xunit;

namespace FamilyOS.Maui.Tests.Services;

public sealed class FamilyApiErrorParserTests
{
    [Fact]
    public void Prefers_problem_details_detail()
    {
        var message = FamilyApiErrorParser.GetMessage(
            HttpStatusCode.BadRequest,
            """{"type":"about:blank","title":"Bad Request","detail":"A task title is required."}""",
            "Request failed.");

        Assert.Equal("A task title is required.", message);
    }

    [Fact]
    public void Formats_validation_error_fields()
    {
        var message = FamilyApiErrorParser.GetMessage(
            HttpStatusCode.BadRequest,
            """{"errors":{"Title":["The Title field is required."],"DueDate":["Due date is invalid."]}}""",
            "Request failed.");

        Assert.Contains("Title: The Title field is required.", message);
        Assert.Contains("DueDate: Due date is invalid.", message);
    }

    [Fact]
    public void Reads_problem_details_properties_case_insensitively()
    {
        var message = FamilyApiErrorParser.GetMessage(
            HttpStatusCode.Conflict,
            """{"Detail":"This request changed before it could be saved."}""",
            "Request failed.");

        Assert.Equal("This request changed before it could be saved.", message);
    }

    [Fact]
    public void Uses_safe_status_fallback_for_html_error_pages()
    {
        var message = FamilyApiErrorParser.GetMessage(
            HttpStatusCode.InternalServerError,
            "<html>proxy error with internal details</html>",
            "Request failed.");

        Assert.Equal("FamilyOS is temporarily unavailable. Try again shortly.", message);
    }

    [Fact]
    public void Uses_bounded_plain_text_for_non_json_responses()
    {
        var message = FamilyApiErrorParser.GetMessage(
            HttpStatusCode.BadRequest,
            "The request body is invalid.",
            "Request failed.");

        Assert.Equal("The request body is invalid.", message);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, "Your session has expired. Sign in again.")]
    [InlineData(HttpStatusCode.Forbidden, "You do not have permission to perform this action.")]
    [InlineData(HttpStatusCode.TooManyRequests, "FamilyOS is receiving too many requests. Wait a moment and try again.")]
    [InlineData(HttpStatusCode.RequestTimeout, "The request timed out. Check your connection and try again.")]
    public void Provides_consistent_fallbacks_for_common_http_statuses(
        HttpStatusCode statusCode,
        string expected)
    {
        Assert.Equal(expected, FamilyApiErrorParser.GetMessage(statusCode, null, "Request failed."));
    }
}
