using Microsoft.AspNetCore.Authentication.JwtBearer;

namespace FamilyOS.Api.Configuration;

public static class SignalRJwtBearerEvents
{
    public static Task HandleMessageReceived(MessageReceivedContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (context.Token is null
            && context.HttpContext.Request.Path.StartsWithSegments("/hubs/chat"))
        {
            var accessToken = context.Request.Query["access_token"];
            if (!string.IsNullOrWhiteSpace(accessToken))
                context.Token = accessToken;
        }

        return Task.CompletedTask;
    }
}
