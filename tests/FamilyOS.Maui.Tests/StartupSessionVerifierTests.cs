using System.Net;
using System.Net.Sockets;
using FamilyOS.Maui.Services;
using Xunit;

namespace FamilyOS.Maui.Tests;

/// <summary>
/// Cold-start session outcomes for #126: valid, expired, revoked and missing tokens,
/// sign-out intent, and API/identity-provider failures. None of these may open the
/// household shell without server-confirmed user, family and member IDs.
/// </summary>
public sealed class StartupSessionVerifierTests
{
    private static readonly Guid UserId = Guid.NewGuid();
    private static readonly Guid FamilyId = Guid.NewGuid();
    private static readonly Guid MemberId = Guid.NewGuid();

    private sealed class FakeStartup
    {
        public Func<string?> Token { get; init; } = () => "access-token";
        public Func<StartupAccountContext?> Account { get; init; } = () => FullHousehold;
        public int AccountCalls { get; private set; }
        public List<string> Checkpoints { get; } = new();

        public Task<StartupSessionOutcome> VerifyAsync(bool signOutRequired = false) =>
            StartupSessionVerifier.VerifyAsync(
                _ => Task.FromResult(Token()),
                _ =>
                {
                    AccountCalls++;
                    return Task.FromResult(Account());
                },
                signOutRequired,
                Checkpoints.Add);
    }

    private static StartupAccountContext FullHousehold =>
        new(UserId, FamilyId, MemberId, HasHousehold: true, HasCoreEntitlement: true);

    [Fact]
    public async Task Valid_token_with_confirmed_household_opens_shell_with_scope_identity()
    {
        var startup = new FakeStartup();

        var outcome = await startup.VerifyAsync();

        Assert.True(outcome.HasSession);
        Assert.True(outcome.HasHousehold);
        Assert.False(outcome.RequiresSubscription);
        Assert.Equal(StartupDestination.HouseholdShell, outcome.Destination);
        Assert.Equal(UserId, outcome.Account!.UserId);
        Assert.Equal(FamilyId, outcome.Account.FamilyId);
        Assert.Equal(1, startup.AccountCalls);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Missing_expired_or_revoked_token_routes_to_sign_in_without_calling_api(string? token)
    {
        // KeycloakAuthService returns null when no refresh token exists or when the
        // refresh grant is rejected (expired/revoked), after clearing local tokens.
        var startup = new FakeStartup { Token = () => token };

        var outcome = await startup.VerifyAsync();

        Assert.False(outcome.HasSession);
        Assert.False(outcome.HasHousehold);
        Assert.Null(outcome.Account);
        Assert.Equal(StartupDestination.SignIn, outcome.Destination);
        Assert.Equal(0, startup.AccountCalls);
    }

    [Fact]
    public async Task Valid_token_without_household_routes_to_onboarding()
    {
        var startup = new FakeStartup
        {
            Account = () => new StartupAccountContext(UserId, null, null, HasHousehold: false, HasCoreEntitlement: false)
        };

        var outcome = await startup.VerifyAsync();

        Assert.True(outcome.HasSession);
        Assert.False(outcome.HasHousehold);
        Assert.False(outcome.RequiresSubscription);
        Assert.Null(outcome.Account);
        Assert.Equal(StartupDestination.HouseholdOnboarding, outcome.Destination);
    }

    [Fact]
    public async Task Household_without_entitlement_requires_subscription_and_stays_out_of_shell()
    {
        // The API withholds family/member IDs when there is no verified core entitlement.
        var startup = new FakeStartup
        {
            Account = () => new StartupAccountContext(UserId, null, null, HasHousehold: true, HasCoreEntitlement: false)
        };

        var outcome = await startup.VerifyAsync();

        Assert.True(outcome.RequiresSubscription);
        Assert.False(outcome.HasHousehold);
        Assert.Equal(StartupDestination.HouseholdOnboarding, outcome.Destination);
    }

    [Theory]
    [InlineData(false, true, true)]
    [InlineData(true, false, true)]
    [InlineData(true, true, false)]
    public async Task Partial_household_identity_never_opens_shell(bool hasUser, bool hasFamily, bool hasMember)
    {
        var startup = new FakeStartup
        {
            Account = () => new StartupAccountContext(
                hasUser ? UserId : null,
                hasFamily ? FamilyId : null,
                hasMember ? MemberId : null,
                HasHousehold: true,
                HasCoreEntitlement: true)
        };

        var outcome = await startup.VerifyAsync();

        Assert.False(outcome.HasHousehold);
        Assert.Null(outcome.Account);
        Assert.NotEqual(StartupDestination.HouseholdShell, outcome.Destination);
    }

    [Fact]
    public async Task Null_account_response_does_not_open_shell()
    {
        var startup = new FakeStartup { Account = () => null };

        var outcome = await startup.VerifyAsync();

        Assert.True(outcome.HasSession);
        Assert.False(outcome.HasHousehold);
        Assert.Equal(StartupDestination.HouseholdOnboarding, outcome.Destination);
    }

    [Fact]
    public async Task Persisted_sign_out_intent_skips_household_context_while_tokens_remain()
    {
        var startup = new FakeStartup();

        var outcome = await startup.VerifyAsync(signOutRequired: true);

        Assert.True(outcome.HasSession);
        Assert.False(outcome.HasHousehold);
        Assert.False(outcome.SignOutIntentSatisfied);
        Assert.Null(outcome.Account);
        Assert.Equal(0, startup.AccountCalls);
        Assert.Contains("STARTUP sign-out intent restored; skipping household context", startup.Checkpoints);
    }

    [Fact]
    public async Task Sign_out_intent_is_satisfied_once_no_tokens_remain()
    {
        var startup = new FakeStartup { Token = () => null };

        var outcome = await startup.VerifyAsync(signOutRequired: true);

        Assert.True(outcome.SignOutIntentSatisfied);
        Assert.Equal(StartupDestination.SignIn, outcome.Destination);
    }

    [Fact]
    public async Task Api_failure_propagates_so_shell_is_never_opened()
    {
        var startup = new FakeStartup
        {
            Account = () => throw new FamilyApiException(HttpStatusCode.Unauthorized, "Your session has expired. Sign in again.")
        };

        var ex = await Assert.ThrowsAsync<FamilyApiException>(() => startup.VerifyAsync());

        Assert.Equal(StartupFailureKind.SessionRejected, StartupFailurePolicy.Classify(ex).Kind);
    }

    [Fact]
    public async Task Offline_token_refresh_propagates_as_connectivity_failure()
    {
        var startup = new FakeStartup
        {
            Token = () => throw new HttpRequestException("No route", new SocketException((int)SocketError.NetworkUnreachable))
        };

        var ex = await Assert.ThrowsAsync<HttpRequestException>(() => startup.VerifyAsync());

        Assert.Equal(0, startup.AccountCalls);
        Assert.Equal(StartupFailureKind.Offline, StartupFailurePolicy.Classify(ex).Kind);
    }
}

public sealed class StartupFailurePolicyTests
{
    [Fact]
    public void Api_401_returns_to_sign_in_without_retry()
    {
        var failure = StartupFailurePolicy.Classify(new FamilyApiException(HttpStatusCode.Unauthorized, "expired"));

        Assert.Equal(StartupFailureKind.SessionRejected, failure.Kind);
        Assert.False(failure.CanRetry);
        Assert.Equal(StartupFailurePolicy.SessionRejectedMessage, failure.Message);
    }

    [Fact]
    public void Api_403_is_access_denied_with_retry()
    {
        var failure = StartupFailurePolicy.Classify(new FamilyApiException(HttpStatusCode.Forbidden, "server detail"));

        Assert.Equal(StartupFailureKind.AccessDenied, failure.Kind);
        Assert.True(failure.CanRetry);
        Assert.DoesNotContain("server detail", failure.Message);
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.BadGateway)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    [InlineData(HttpStatusCode.GatewayTimeout)]
    [InlineData(HttpStatusCode.TooManyRequests)]
    [InlineData(HttpStatusCode.RequestTimeout)]
    public void Api_server_errors_are_retryable_service_failures(HttpStatusCode status)
    {
        var failure = StartupFailurePolicy.Classify(new FamilyApiException(status, "boom"));

        Assert.Equal(StartupFailureKind.ServiceUnavailable, failure.Kind);
        Assert.True(failure.CanRetry);
    }

    [Fact]
    public void Identity_provider_5xx_during_refresh_is_a_service_failure()
    {
        var ex = new HttpRequestException("Keycloak token request failed with HTTP 503.", null, HttpStatusCode.ServiceUnavailable);

        Assert.Equal(StartupFailureKind.ServiceUnavailable, StartupFailurePolicy.Classify(ex).Kind);
    }

    [Fact]
    public void Shared_api_exception_status_is_classified()
    {
        var ex = new FamilyOS.Maui.Services.Api.FamilyApiException("denied", 403, "api/me");

        Assert.Equal(StartupFailureKind.AccessDenied, StartupFailurePolicy.Classify(ex).Kind);
    }

    public static TheoryData<Exception> ConnectivityFailures => new()
    {
        new HttpRequestException("DNS failure"),
        new HttpRequestException("socket", new SocketException((int)SocketError.HostNotFound)),
        new TaskCanceledException("timeout", new TimeoutException()),
        new TaskCanceledException(),
        new IOException("connection reset"),
    };

    [Theory]
    [MemberData(nameof(ConnectivityFailures))]
    public void Connectivity_failures_are_offline_and_retryable(Exception exception)
    {
        var failure = StartupFailurePolicy.Classify(exception);

        Assert.Equal(StartupFailureKind.Offline, failure.Kind);
        Assert.True(failure.CanRetry);
        Assert.Equal(StartupFailurePolicy.OfflineMessage, failure.Message);
    }

    [Fact]
    public void Unknown_failures_fail_closed_with_generic_message()
    {
        var failure = StartupFailurePolicy.Classify(new InvalidOperationException("token=secret-value"));

        Assert.Equal(StartupFailureKind.Unknown, failure.Kind);
        Assert.True(failure.CanRetry);
        Assert.DoesNotContain("secret", failure.Message);
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest, true)]
    [InlineData(HttpStatusCode.Unauthorized, true)]
    [InlineData(HttpStatusCode.Forbidden, false)]
    [InlineData(HttpStatusCode.InternalServerError, false)]
    [InlineData(HttpStatusCode.ServiceUnavailable, false)]
    [InlineData(null, false)]
    public void Only_rejected_refresh_grants_clear_the_session(HttpStatusCode? status, bool rejected)
    {
        Assert.Equal(rejected, TokenRefreshFailurePolicy.IsSessionRejected(status));
    }
}

public sealed class AuthCallbackValidatorTests
{
    private const string State = "expected-state-value-0123456789";

    private static Dictionary<string, string> Callback(params (string Key, string Value)[] values) =>
        values.ToDictionary(x => x.Key, x => x.Value);

    [Fact]
    public void Valid_callback_returns_authorization_code()
    {
        var code = AuthCallbackValidator.GetAuthorizationCode(Callback(("state", State), ("code", "auth-code")), State);

        Assert.Equal("auth-code", code);
    }

    [Fact]
    public void Missing_state_is_rejected()
    {
        var ex = Assert.Throws<InvalidOperationException>(() =>
            AuthCallbackValidator.GetAuthorizationCode(Callback(("code", "auth-code")), State));

        Assert.Equal(AuthCallbackValidator.InvalidStateMessage, ex.Message);
    }

    [Theory]
    [InlineData("expected-state-value-0123456780")]
    [InlineData("short")]
    [InlineData("")]
    public void Mismatched_state_is_rejected(string returned)
    {
        Assert.Throws<InvalidOperationException>(() =>
            AuthCallbackValidator.GetAuthorizationCode(Callback(("state", returned), ("code", "auth-code")), State));
    }

    [Fact]
    public void Provider_error_with_forged_state_is_treated_as_invalid_state()
    {
        Assert.Throws<InvalidOperationException>(() =>
            AuthCallbackValidator.GetAuthorizationCode(Callback(("state", "forged"), ("error", "access_denied")), State));
    }

    [Theory]
    [InlineData("access_denied", AuthCallbackValidator.CancelledMessage)]
    [InlineData("login_required", AuthCallbackValidator.InteractionRequiredMessage)]
    [InlineData("interaction_required", AuthCallbackValidator.InteractionRequiredMessage)]
    [InlineData("temporarily_unavailable", AuthCallbackValidator.ProviderUnavailableMessage)]
    [InlineData("server_error", AuthCallbackValidator.ProviderUnavailableMessage)]
    [InlineData("invalid_request", AuthCallbackValidator.ProviderRejectedMessage)]
    public void Provider_errors_map_to_safe_messages(string error, string expected)
    {
        var ex = Assert.Throws<AuthenticationFlowException>(() =>
            AuthCallbackValidator.GetAuthorizationCode(
                Callback(("state", State), ("error", error), ("error_description", "user jane@example.com locked")),
                State));

        Assert.Equal(expected, ex.Message);
        Assert.DoesNotContain("jane", ex.Message);
    }

    [Fact]
    public void Provider_error_wins_over_a_returned_code()
    {
        var ex = Assert.Throws<AuthenticationFlowException>(() =>
            AuthCallbackValidator.GetAuthorizationCode(
                Callback(("state", State), ("error", "access_denied"), ("code", "auth-code")),
                State));

        Assert.Equal(AuthCallbackValidator.CancelledMessage, ex.Message);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void Missing_code_is_rejected(string? code)
    {
        var callback = Callback(("state", State));
        if (code is not null)
            callback["code"] = code;

        var ex = Assert.Throws<AuthenticationFlowException>(() =>
            AuthCallbackValidator.GetAuthorizationCode(callback, State));

        Assert.Equal(AuthCallbackValidator.MissingCodeMessage, ex.Message);
    }
}
