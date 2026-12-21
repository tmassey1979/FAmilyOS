using FamilyOS.Application.Common;
using FamilyOS.Application.Interfaces;
using FamilyOS.Application.Requests;
using FamilyOS.Domain.Common;
using FamilyOS.Domain.Family;
using FamilyOS.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FamilyOS.Api.Tests.Requests;

public sealed class RequestRecipientHandlerTests
{
    private readonly FamilyOsDbContext _db = new(
        new DbContextOptionsBuilder<FamilyOsDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);
    private readonly Guid _familyId = Guid.NewGuid();
    private readonly FamilyMember _owner;
    private readonly FamilyMember _adult;
    private readonly FamilyMember _child;
    private readonly FamilyMember _teen;

    public RequestRecipientHandlerTests()
    {
        _owner = Add(FamilyRole.Owner, "Owner");
        _adult = Add(FamilyRole.Adult, "Adult");
        _child = Add(FamilyRole.Child, "Child");
        _teen = Add(FamilyRole.Teen, "Teen");
        _db.SaveChanges();
    }

    [Fact]
    public async Task Recipient_sees_submitted_request_in_incoming_with_identity_labels()
    {
        var created = await As(_child).Handle(Create("Help with homework", _teen.Id), default);
        Assert.Empty(await As(_teen).Handle(new GetIncomingRequestsQuery(), default));

        await As(_child).Handle(new SubmitRequestCommand(created.Id), default);

        var incoming = Assert.Single(await As(_teen).Handle(new GetIncomingRequestsQuery(), default));
        Assert.Equal(created.Id, incoming.Id);
        Assert.Equal("Child", incoming.RequesterName);
        Assert.Equal(_teen.Id, incoming.RecipientMemberId);
        Assert.Equal("Teen", incoming.RecipientName);
        Assert.Empty(await As(_teen).Handle(new GetMyRequestsQuery(), default));
        Assert.Empty(await As(_adult).Handle(new GetIncomingRequestsQuery(), default));
        Assert.Equal(created.Id, (await As(_teen).Handle(new GetRequestQuery(created.Id), default)).Id);
    }

    [Fact]
    public async Task Unrelated_youth_cannot_read_addressed_request()
    {
        var created = await As(_child).Handle(Create("Private", _teen.Id), default);
        await As(_child).Handle(new SubmitRequestCommand(created.Id), default);
        var otherChild = Add(FamilyRole.Child, "Other child");
        await _db.SaveChangesAsync();

        await Assert.ThrowsAsync<NotFoundException>(() => As(otherChild).Handle(new GetRequestQuery(created.Id), default));
    }

    [Fact]
    public async Task Recipient_from_another_family_or_inactive_is_rejected()
    {
        var stranger = FamilyMember.Create(Guid.NewGuid(), Guid.NewGuid(), FamilyRole.Teen, "Stranger");
        var inactive = Add(FamilyRole.Teen, "Former");
        inactive.Deactivate();
        _db.FamilyMembers.Add(stranger);
        await _db.SaveChangesAsync();

        await Assert.ThrowsAsync<ValidationException>(() => As(_child).Handle(Create("Cross", stranger.Id), default));
        await Assert.ThrowsAsync<ValidationException>(() => As(_child).Handle(Create("Inactive", inactive.Id), default));
        await Assert.ThrowsAsync<ValidationException>(() => As(_child).Handle(Create("Self", _child.Id), default));
    }

    [Fact]
    public async Task Approval_queue_excludes_reviewers_own_requests()
    {
        var own = await As(_owner).Handle(Create("Owner errand", null), default);
        await As(_owner).Handle(new SubmitRequestCommand(own.Id), default);
        var childRequest = await As(_child).Handle(Create("Snack", null), default);
        await As(_child).Handle(new SubmitRequestCommand(childRequest.Id), default);

        var ownerQueue = await As(_owner).Handle(new GetApprovalQueueQuery(), default);
        Assert.DoesNotContain(ownerQueue, r => r.Id == own.Id);
        Assert.Contains(ownerQueue, r => r.Id == childRequest.Id);
        Assert.Contains(await As(_adult).Handle(new GetApprovalQueueQuery(), default), r => r.Id == own.Id);
    }

    [Fact]
    public async Task Terminal_requests_leave_active_lists_and_stay_in_history()
    {
        var created = await As(_child).Handle(Create("Borrow a game", _teen.Id), default);
        await As(_child).Handle(new SubmitRequestCommand(created.Id), default);

        await As(_child).Handle(new CancelRequestCommand(created.Id, "Changed my mind"), default);

        Assert.Empty(await As(_child).Handle(new GetMyRequestsQuery(), default));
        Assert.Empty(await As(_teen).Handle(new GetIncomingRequestsQuery(), default));
        Assert.Contains(await As(_child).Handle(new GetRequestArchiveQuery(), default), r => r.Id == created.Id);
        Assert.Contains(await As(_teen).Handle(new GetRequestArchiveQuery(), default), r => r.Id == created.Id);
    }

    [Fact]
    public async Task Recipient_who_is_also_a_reviewer_gets_a_single_notification()
    {
        var created = await As(_child).Handle(Create("Ride to practice", _adult.Id), default);

        await As(_child).Handle(new SubmitRequestCommand(created.Id), default);

        var notifications = await _db.Notifications.Where(n => n.RelatedEntityId == created.Id).ToListAsync();
        var adultNotification = Assert.Single(notifications, n => n.RecipientMemberId == _adult.Id);
        Assert.Equal(NotificationType.RequestReceived, adultNotification.Type);
        Assert.Single(notifications, n => n.RecipientMemberId == _owner.Id && n.Type == NotificationType.RequestSubmitted);
        Assert.DoesNotContain(notifications, n => n.RecipientMemberId == _teen.Id || n.RecipientMemberId == _child.Id);
    }

    private FamilyMember Add(FamilyRole role, string name)
    {
        var member = FamilyMember.Create(_familyId, Guid.NewGuid(), role, name);
        _db.FamilyMembers.Add(member);
        return member;
    }

    private static CreateRequestCommand Create(string title, Guid? recipient)
        => new(RequestTypeCode.General, title, new Dictionary<string, object?>(), null, null, recipient);

    private RequestCommandHandlers As(FamilyMember member)
        => new(_db, new CurrentMember(_familyId, member));

    private sealed class CurrentMember(Guid familyId, FamilyMember member) : ICurrentUserService
    {
        public string? ExternalIdentityId => "test";
        public Guid? UserId => member.UserId;
        public Guid? FamilyId => familyId;
        public Guid? MemberId => member.Id;
        public FamilyRole? Role => member.Role;
        public bool IsAuthenticated => true;
        public Task EnsureLoadedAsync(CancellationToken ct = default) => Task.CompletedTask;
        public Task<(Guid FamilyId, Guid MemberId, FamilyRole Role)> RequireFamilyAsync(CancellationToken ct = default)
            => Task.FromResult((familyId, member.Id, member.Role));
    }
}
