using FamilyOS.Api.Observability;
using Xunit;

namespace FamilyOS.Api.Tests.Security;

public sealed class TelemetryRedactorTests
{
    [Theory]
    [InlineData("/api/invites/ABCD2345EFGH6789", "/api/invites/{code}")]
    [InlineData("/api/invites/abcdefghjkmnpqrs/accept", "/api/invites/{code}/accept")]
    [InlineData("/api/invites/3f2504e0-4f89-11d3-9a0c-0305e82c3301/revoke", "/api/invites/{id}/revoke")]
    [InlineData("/api/tasks/3f2504e0-4f89-11d3-9a0c-0305e82c3301/complete", "/api/tasks/{id}/complete")]
    [InlineData("/avatars/3f2504e0-4f89-11d3-9a0c-0305e82c3301.jpg", "/avatars/{value}")]
    [InlineData("/api/notifications/read-all", "/api/notifications/read-all")]
    [InlineData("/api/family/Jane%20Doe", "/api/family/{value}")]
    [InlineData("/health/ready", "/health/ready")]
    [InlineData("", "")]
    [InlineData(null, "")]
    public void Paths_keep_only_route_literals(string? path, string expected)
    {
        Assert.Equal(expected, TelemetryRedactor.RedactPath(path));
    }

    [Fact]
    public void Pseudonymous_id_is_stable_and_does_not_contain_the_subject()
    {
        var id = TelemetryRedactor.PseudonymousId("keycloak-subject-123");
        Assert.Equal(id, TelemetryRedactor.PseudonymousId("keycloak-subject-123"));
        Assert.NotEqual(id, TelemetryRedactor.PseudonymousId("keycloak-subject-124"));
        Assert.DoesNotContain("keycloak-subject", id);
        Assert.StartsWith("u_", id);
        Assert.Equal(18, id.Length);
    }

    [Fact]
    public void Exception_summaries_carry_types_and_frames_but_never_messages()
    {
        Exception captured;
        try
        {
            try { throw new InvalidOperationException("duplicate key (email)=(jane@example.com)"); }
            catch (Exception inner) { throw new ApplicationException("member Jane Doe at 41.88,-87.63", inner); }
        }
        catch (Exception ex) { captured = ex; }

        var types = TelemetryRedactor.ExceptionTypes(captured);
        var frames = TelemetryRedactor.StackTraces(captured);

        Assert.Equal("System.ApplicationException -> System.InvalidOperationException", types);
        Assert.Contains(nameof(Exception_summaries_carry_types_and_frames_but_never_messages), frames);
        foreach (var secret in new[] { "jane@example.com", "Jane Doe", "41.88" })
        {
            Assert.DoesNotContain(secret, types);
            Assert.DoesNotContain(secret, frames);
        }
    }
}
