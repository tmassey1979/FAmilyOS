using FamilyOS.Domain.Common;
using FamilyOS.Domain.Requests;
using FluentAssertions;

namespace FamilyOS.Domain.Tests.Requests;

public class RequestRecipientTests
{
    [Fact]
    public void Requester_and_recipient_are_separate_identities()
    {
        var requester = Guid.NewGuid();
        var recipient = Guid.NewGuid();

        var request = Request.Create(Guid.NewGuid(), requester, RequestTypeCode.General, "Borrow a charger",
            recipientMemberId: recipient);

        request.RequesterMemberId.Should().Be(requester);
        request.RecipientMemberId.Should().Be(recipient);
        request.CurrentApproverMemberId.Should().BeNull();
    }

    [Fact]
    public void Recipient_is_optional()
    {
        var request = Request.Create(Guid.NewGuid(), Guid.NewGuid(), RequestTypeCode.General, "Family movie night");

        request.RecipientMemberId.Should().BeNull();
    }

    [Fact]
    public void Request_cannot_be_addressed_to_its_requester()
    {
        var requester = Guid.NewGuid();

        var act = () => Request.Create(Guid.NewGuid(), requester, RequestTypeCode.General, "Self", recipientMemberId: requester);

        act.Should().Throw<ArgumentException>();
    }

    [Fact]
    public void Empty_recipient_is_rejected()
    {
        var act = () => Request.Create(Guid.NewGuid(), Guid.NewGuid(), RequestTypeCode.General, "Nobody", recipientMemberId: Guid.Empty);

        act.Should().Throw<ArgumentException>();
    }

    [Theory]
    [InlineData(RequestStatus.Completed, true)]
    [InlineData(RequestStatus.Denied, true)]
    [InlineData(RequestStatus.Cancelled, true)]
    [InlineData(RequestStatus.Draft, false)]
    [InlineData(RequestStatus.Submitted, false)]
    [InlineData(RequestStatus.Approved, false)]
    [InlineData(RequestStatus.InExecution, false)]
    public void Terminal_statuses_leave_active_views(RequestStatus status, bool terminal)
        => Request.IsTerminalStatus(status).Should().Be(terminal);
}
