using FamilyOS.Api.Configuration;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Http;
using Xunit;

namespace FamilyOS.Api.Tests.Configuration;

public sealed class SignalRJwtBearerEventsTests
{
    [Fact]
    public async Task Reads_access_token_from_query_only_for_chat_hub_requests()
    {
        var context = CreateContext("/hubs/chat", "?access_token=signalr-token");

        await SignalRJwtBearerEvents.HandleMessageReceived(context);

        Assert.Equal("signalr-token", context.Token);
    }

    [Fact]
    public async Task Does_not_read_access_token_from_query_for_api_requests()
    {
        var context = CreateContext("/api/chat/messages", "?access_token=should-not-be-used");

        await SignalRJwtBearerEvents.HandleMessageReceived(context);

        Assert.Null(context.Token);
    }

    [Fact]
    public async Task Does_not_override_an_existing_authorization_token()
    {
        var context = CreateContext("/hubs/chat", "?access_token=query-token");
        context.Token = "header-token";

        await SignalRJwtBearerEvents.HandleMessageReceived(context);

        Assert.Equal("header-token", context.Token);
    }

    private static MessageReceivedContext CreateContext(string path, string query)
    {
        var httpContext = new DefaultHttpContext();
        httpContext.Request.Path = path;
        httpContext.Request.QueryString = new QueryString(query);
        var scheme = new AuthenticationScheme(
            JwtBearerDefaults.AuthenticationScheme,
            JwtBearerDefaults.AuthenticationScheme,
            typeof(JwtBearerHandler));
        return new MessageReceivedContext(httpContext, scheme, new JwtBearerOptions());
    }
}
