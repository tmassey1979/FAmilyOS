using System.Net;
using FamilyOS.Maui.Services.Offline;
using Xunit;

namespace FamilyOS.Maui.Tests;

public sealed class OfflineReplayResponsePolicyTests
{
    [Theory]
    [InlineData(HttpStatusCode.OK)]
    [InlineData(HttpStatusCode.Created)]
    [InlineData(HttpStatusCode.NoContent)]
    public void Successful_response_removes_mutation(HttpStatusCode statusCode)
    {
        Assert.Equal(OfflineReplayDisposition.Remove, OfflineReplayResponsePolicy.Resolve(statusCode));
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest)]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.NotFound)]
    [InlineData(HttpStatusCode.Conflict)]
    [InlineData(HttpStatusCode.UnprocessableEntity)]
    public void Permanent_client_error_requires_user_action_without_discarding_mutation(HttpStatusCode statusCode)
    {
        Assert.Equal(OfflineReplayDisposition.RequiresUserAction, OfflineReplayResponsePolicy.Resolve(statusCode));
    }

    [Theory]
    [InlineData(HttpStatusCode.RequestTimeout)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.BadGateway)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    public void Transient_failure_is_retained_for_retry(HttpStatusCode statusCode)
    {
        Assert.Equal(OfflineReplayDisposition.RetryLater, OfflineReplayResponsePolicy.Resolve(statusCode));
    }
    [Fact]
    public void Delete_already_applied_before_response_loss_is_treated_as_success()
    {
        Assert.Equal(OfflineReplayDisposition.Remove,
            OfflineReplayResponsePolicy.Resolve(HttpStatusCode.NotFound, "DELETE"));
    }

    [Fact]
    public void Put_not_found_still_requires_user_action()
    {
        Assert.Equal(OfflineReplayDisposition.RequiresUserAction,
            OfflineReplayResponsePolicy.Resolve(HttpStatusCode.NotFound, "PUT"));
    }

    [Fact]
    public void Mutation_marked_for_user_action_is_not_replayed_automatically()
    {
        Assert.False(OfflineReplayResponsePolicy.CanReplay(requiresUserAction: true));
        Assert.True(OfflineReplayResponsePolicy.CanReplay(requiresUserAction: false));
    }

}

