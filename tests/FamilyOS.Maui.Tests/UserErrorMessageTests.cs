using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using System.Text.RegularExpressions;
using FamilyOS.Maui.Services;
using Xunit;

namespace FamilyOS.Maui.Tests;

public sealed class UserErrorMessageTests
{
    [Fact]
    public void Family_api_messages_pass_through()
    {
        var ex = new FamilyApiException(HttpStatusCode.Conflict, "That task was already completed.");

        Assert.Equal("That task was already completed.", UserErrorMessage.From(ex));
    }

    [Fact]
    public void Validation_messages_pass_through()
    {
        Assert.Equal("Enter a title.", UserErrorMessage.From(new InvalidOperationException("Enter a title.")));
        Assert.Equal("Enter a title.", UserErrorMessage.From(new ArgumentException("Enter a title.")));
    }

    public static TheoryData<Exception> ConnectionFailures => new()
    {
        new HttpRequestException("No such host is known. (api.familyos.example:443)"),
        new HttpRequestException("Connection refused (10.0.2.2:5000)", new SocketException((int)SocketError.ConnectionRefused)),
        new SocketException((int)SocketError.NetworkUnreachable),
        new IOException("Unable to read data from the transport connection: Connection reset by peer."),
    };

    [Theory]
    [MemberData(nameof(ConnectionFailures))]
    public void Connection_failures_hide_hosts_and_addresses(Exception exception)
    {
        var message = UserErrorMessage.From(exception);

        Assert.Equal(UserErrorMessage.Offline, message);
        Assert.DoesNotContain("10.0.2.2", message);
        Assert.DoesNotContain("familyos.example", message);
    }

    [Fact]
    public void Timeouts_use_a_fixed_message()
    {
        Assert.Equal(UserErrorMessage.TimedOut, UserErrorMessage.From(new TaskCanceledException("A task was canceled.")));
        Assert.Equal(UserErrorMessage.TimedOut, UserErrorMessage.From(
            new TaskCanceledException("The request was canceled due to the configured HttpClient.Timeout of 100 seconds elapsing.", new TimeoutException())));
        Assert.Equal(UserErrorMessage.TimedOut, UserErrorMessage.From(new TimeoutException("socket timeout")));
    }

    [Fact]
    public void Other_cancellation_uses_cancelled_message()
    {
        Assert.Equal(UserErrorMessage.Cancelled, UserErrorMessage.From(new OperationCanceledException()));
    }

    [Fact]
    public void Malformed_responses_hide_parser_detail()
    {
        var message = UserErrorMessage.From(new JsonException("'<' is an invalid start of a value. Path: $ | LineNumber: 0"));

        Assert.Equal(UserErrorMessage.UnexpectedResponse, message);
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError, "FamilyOS is temporarily unavailable. Try again shortly.")]
    [InlineData(HttpStatusCode.Forbidden, "You do not have permission to perform this action.")]
    [InlineData(HttpStatusCode.TooManyRequests, "FamilyOS is receiving too many requests. Wait a moment and try again.")]
    [InlineData(HttpStatusCode.Conflict, UserErrorMessage.Generic)]
    public void Status_failures_from_http_client_use_status_messages(HttpStatusCode status, string expected)
    {
        var ex = new HttpRequestException("Response status code does not indicate success: 500 (Internal Server Error).", null, status);

        Assert.Equal(expected, UserErrorMessage.From(ex));
    }

    [Fact]
    public void Single_aggregate_is_unwrapped()
    {
        var ex = new AggregateException(new HttpRequestException("No such host is known."));

        Assert.Equal(UserErrorMessage.Offline, UserErrorMessage.From(ex));
    }

    [Fact]
    public void Missing_or_blank_messages_fall_back_to_generic()
    {
        Assert.Equal(UserErrorMessage.Generic, UserErrorMessage.From(null));
        Assert.Equal(UserErrorMessage.Generic, UserErrorMessage.From(new InvalidOperationException(" ")));
    }

    [Fact]
    public void Pages_never_show_raw_exception_messages()
    {
        var pages = FindPagesDirectory();
        var offenders = Directory.EnumerateFiles(pages, "*.cs", SearchOption.AllDirectories)
            .SelectMany(file => File.ReadLines(file)
                .Select((line, index) => (file, line, index))
                .Where(x => Regex.IsMatch(x.line, @"\b(ex|exception|error|err|e)\.Message\b")))
            .Select(x => $"{Path.GetFileName(x.file)}:{x.index + 1}")
            .ToList();

        Assert.True(offenders.Count == 0,
            "Use UserErrorMessage.From(ex) instead of ex.Message in pages:\n" + string.Join("\n", offenders));
    }

    private static string FindPagesDirectory()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FamilyOS.sln")))
            dir = dir.Parent;

        return Path.Combine(
            dir?.FullName ?? throw new DirectoryNotFoundException("Repository root not found."),
            "src", "FamilyOS.Maui", "Pages");
    }
}
