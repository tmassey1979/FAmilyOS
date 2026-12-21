using FamilyOS.Api.Controllers;
using FamilyOS.Application.Interfaces;
using FamilyOS.Domain.Common;
using FamilyOS.Domain.Family;
using FamilyOS.Infrastructure.Email;
using FamilyOS.Infrastructure.Persistence;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace FamilyOS.Api.Tests.Email;

public sealed class EmailDiagnosticsControllerTests
{
    [Fact]
    public async Task Accepted_test_sends_only_to_owner_account_and_hides_the_address()
    {
        var (controller, sender) = Create(new RecordingSender());

        var result = await controller.SendTest(CancellationToken.None);

        var body = Assert.IsType<EmailDiagnosticResult>(Assert.IsType<OkObjectResult>(result.Result).Value);
        Assert.True(body.Accepted);
        Assert.Equal("accepted", body.Outcome);
        Assert.Equal("Resend", body.Provider);
        Assert.Equal(["owner@example.test"], Assert.Single(sender.Sent).To);
        Assert.DoesNotContain("owner@example.test", body.ToString());
    }

    [Theory]
    [InlineData(EmailDeliveryOutcome.NotConfigured, "not_configured")]
    [InlineData(EmailDeliveryOutcome.Unauthorized, "provider_unauthorized")]
    [InlineData(EmailDeliveryOutcome.Rejected, "rejected")]
    [InlineData(EmailDeliveryOutcome.RateLimited, "rate_limited")]
    [InlineData(EmailDeliveryOutcome.ProviderUnavailable, "provider_unavailable")]
    public async Task Failed_test_reports_outcome_not_success(EmailDeliveryOutcome outcome, string code)
    {
        var (controller, _) = Create(new RecordingSender(new EmailDeliveryException(outcome, "provider said no")));

        var result = await controller.SendTest(CancellationToken.None);

        var body = Assert.IsType<EmailDiagnosticResult>(Assert.IsType<OkObjectResult>(result.Result).Value);
        Assert.False(body.Accepted);
        Assert.Equal(code, body.Outcome);
    }

    private static (EmailDiagnosticsController, RecordingSender) Create(RecordingSender sender)
    {
        var db = new FamilyOsDbContext(new DbContextOptionsBuilder<FamilyOsDbContext>()
            .UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
        var user = User.Create("owner", "owner@example.test", "Owner", "Test");
        db.Users.Add(user);
        db.SaveChanges();
        var controller = new EmailDiagnosticsController(
            sender, db, new Owner(user.Id),
            Options.Create(new EmailOptions { Provider = "Resend" }),
            NullLogger<EmailDiagnosticsController>.Instance);
        return (controller, sender);
    }

    private sealed class RecordingSender(Exception? failure = null) : IEmailSender
    {
        public List<EmailMessage> Sent { get; } = new();

        public Task SendAsync(EmailMessage message, CancellationToken ct = default)
        {
            Sent.Add(message);
            return failure is null ? Task.CompletedTask : Task.FromException(failure);
        }
    }

    private sealed class Owner(Guid userId) : ICurrentUserService
    {
        public string? ExternalIdentityId => "owner";
        public Guid? UserId => userId;
        public Guid? FamilyId => Guid.NewGuid();
        public Guid? MemberId => Guid.NewGuid();
        public FamilyRole? Role => FamilyRole.Owner;
        public bool IsAuthenticated => true;
        public Task EnsureLoadedAsync(CancellationToken ct = default) => Task.CompletedTask;
        public Task<(Guid FamilyId, Guid MemberId, FamilyRole Role)> RequireFamilyAsync(CancellationToken ct = default)
            => throw new NotSupportedException();
    }
}
