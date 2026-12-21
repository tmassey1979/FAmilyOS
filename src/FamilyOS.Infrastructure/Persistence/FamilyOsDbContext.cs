using FamilyOS.Domain.Approvals;
using FamilyOS.Domain.Billing;
using FamilyOS.Domain.Calendar;
using FamilyOS.Domain.CheckIns;
using FamilyOS.Domain.Chat;
using FamilyOS.Domain.Conditions;
using FamilyOS.Domain.Execution;
using FamilyOS.Domain.Family;
using FamilyOS.Domain.Location;
using FamilyOS.Domain.Legal;
using FamilyOS.Domain.Notifications;
using FamilyOS.Domain.Procurement;
using FamilyOS.Domain.Requests;
using FamilyOS.Domain.Tasks;
using FamilyOS.Domain.TimeIntelligence;
using Microsoft.EntityFrameworkCore;

namespace FamilyOS.Infrastructure.Persistence;

public partial class FamilyOsDbContext : DbContext, FamilyOS.Application.Interfaces.IFamilyOsDbContext
{
    public FamilyOsDbContext(DbContextOptions<FamilyOsDbContext> options) : base(options) { }

    public DbSet<User> Users => Set<User>();
    public DbSet<GooglePlayPurchaseRecord> GooglePlayPurchaseRecords => Set<GooglePlayPurchaseRecord>();
    public DbSet<FamilyEntitlement> FamilyEntitlements => Set<FamilyEntitlement>();
    public DbSet<FamilyReferralRedemption> FamilyReferralRedemptions => Set<FamilyReferralRedemption>();
    public DbSet<LegalAgreementAcceptance> LegalAgreementAcceptances => Set<LegalAgreementAcceptance>();
    public DbSet<Domain.Family.Family> Families => Set<Domain.Family.Family>();
    public DbSet<FamilyMember> FamilyMembers => Set<FamilyMember>();
    public DbSet<MemberLocation> MemberLocations => Set<MemberLocation>();
    public DbSet<MemberLocationViewerGrant> MemberLocationViewerGrants => Set<MemberLocationViewerGrant>();
    public DbSet<SavedPlace> SavedPlaces => Set<SavedPlace>();
    public DbSet<MemberPlacePresence> MemberPlacePresences => Set<MemberPlacePresence>();
    public DbSet<MemberLocationHistory> MemberLocationHistory => Set<MemberLocationHistory>();
    public DbSet<CheckInRequest> CheckInRequests => Set<CheckInRequest>();
    public DbSet<PottyAttempt> PottyAttempts => Set<PottyAttempt>();
    public DbSet<DeclineReason> DeclineReasons => Set<DeclineReason>();
    public DbSet<TaskItem> Tasks => Set<TaskItem>();
    public DbSet<TaskHistoryEntry> TaskHistory => Set<TaskHistoryEntry>();
    public DbSet<TaskTimeSegment> TaskTimeSegments => Set<TaskTimeSegment>();
    public DbSet<RecurrenceDefinition> RecurrenceDefinitions => Set<RecurrenceDefinition>();
    public DbSet<CalendarEvent> CalendarEvents => Set<CalendarEvent>();
    public DbSet<GoogleCalendarConnection> GoogleCalendarConnections => Set<GoogleCalendarConnection>();
    public DbSet<ChatChannel> ChatChannels => Set<ChatChannel>();
    public DbSet<ChatMessage> ChatMessages => Set<ChatMessage>();
    public DbSet<Request> Requests => Set<Request>();
    public DbSet<RequestHistoryEntry> RequestHistory => Set<RequestHistoryEntry>();
    public DbSet<RequestQuestionInstance> RequestQuestions => Set<RequestQuestionInstance>();
    public DbSet<RequestTypeDefinition> RequestTypeDefinitions => Set<RequestTypeDefinition>();
    public DbSet<Condition> Conditions => Set<Condition>();
    public DbSet<ApprovalPolicy> ApprovalPolicies => Set<ApprovalPolicy>();
    public DbSet<PolicyOverride> PolicyOverrides => Set<PolicyOverride>();
    public DbSet<ExecutionPlan> ExecutionPlans => Set<ExecutionPlan>();
    public DbSet<ExecutionItem> ExecutionItems => Set<ExecutionItem>();
    public DbSet<ProcurementItem> ProcurementItems => Set<ProcurementItem>();
    public DbSet<ProcurementItemSource> ProcurementItemSources => Set<ProcurementItemSource>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<Cart> Carts => Set<Cart>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<DeviceRegistration> DeviceRegistrations => Set<DeviceRegistration>();
    public DbSet<TaskTimingRecord> TaskTimingRecords => Set<TaskTimingRecord>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema("familyos");


        modelBuilder.Entity<GooglePlayPurchaseRecord>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.PurchaseTokenHash).IsUnique();
            e.HasIndex(x => new { x.FamilyId, x.PurchaseState });
            e.HasIndex(x => x.UserId);
            e.Property(x => x.PurchaseTokenHash).HasMaxLength(64).IsRequired();
            e.Property(x => x.EncryptedPurchaseToken).IsRequired();
            e.Property(x => x.ProductId).HasMaxLength(200).IsRequired();
            e.Property(x => x.BasePlanId).HasMaxLength(200);
            e.Property(x => x.OfferId).HasMaxLength(200);
            e.Property(x => x.OrderId).HasMaxLength(200);
            e.Property(x => x.PurchaseState).HasMaxLength(40).IsRequired();
            e.HasOne<Domain.Family.Family>().WithMany().HasForeignKey(x => x.FamilyId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<FamilyEntitlement>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.FamilyId, x.EntitlementKey }).IsUnique();
            e.HasIndex(x => x.SourcePurchaseId);
            e.Property(x => x.EntitlementKey).HasMaxLength(100).IsRequired();
            e.Property(x => x.Status).HasMaxLength(30).IsRequired();
            e.HasOne<Domain.Family.Family>().WithMany().HasForeignKey(x => x.FamilyId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<GooglePlayPurchaseRecord>().WithMany().HasForeignKey(x => x.SourcePurchaseId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<FamilyReferralRedemption>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.FamilyId, x.CodeHash }).IsUnique().HasDatabaseName("UX_FamilyReferralRedemptions_Family_CodeHash");
            e.HasIndex(x => new { x.UserId, x.RedeemedAtUtc });
            e.Property(x => x.CodeHash).HasMaxLength(64).IsRequired();
            e.Property(x => x.CodeName).HasMaxLength(50).IsRequired();
            e.HasOne<Family>().WithMany().HasForeignKey(x => x.FamilyId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<LegalAgreementAcceptance>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.UserId, x.TermsVersion, x.PrivacyPolicyVersion, x.EndUserLicenseAgreementVersion, x.SubscriptionBillingTermsVersion, x.AcceptableUsePolicyVersion }).IsUnique().HasDatabaseName("UX_LegalAcceptance_User_DocVersions");
            e.HasIndex(x => new { x.FamilyId, x.AcceptedAtUtc });
            e.Property(x => x.TermsVersion).HasMaxLength(64).IsRequired();
            e.Property(x => x.PrivacyPolicyVersion).HasMaxLength(64).IsRequired();
            e.Property(x => x.EndUserLicenseAgreementVersion).HasMaxLength(64).IsRequired();
            e.Property(x => x.SubscriptionBillingTermsVersion).HasMaxLength(64).IsRequired();
            e.Property(x => x.AcceptableUsePolicyVersion).HasMaxLength(64).IsRequired();
            e.Property(x => x.AppVersion).HasMaxLength(40).IsRequired();
            e.Property(x => x.AcceptanceMethod).HasMaxLength(40).IsRequired();
            e.HasOne<User>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<Domain.Family.Family>().WithMany().HasForeignKey(x => x.FamilyId).OnDelete(DeleteBehavior.Restrict);
        });
        modelBuilder.Entity<User>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.ExternalIdentityId).IsUnique();
            e.HasIndex(x => x.Email);
            e.Property(x => x.ExternalIdentityId).HasMaxLength(128).IsRequired();
            e.Property(x => x.Email).HasMaxLength(256).IsRequired();
            e.Property(x => x.FirstName).HasMaxLength(100);
            e.Property(x => x.LastName).HasMaxLength(100);
            e.HasQueryFilter(x => !x.IsDeleted);
        });

        modelBuilder.Entity<Domain.Family.Family>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Name).HasMaxLength(200).IsRequired();
            e.Property(x => x.StarValueInUsd).HasPrecision(10, 6).HasDefaultValue(0.01m);
            e.HasMany(x => x.Members).WithOne().HasForeignKey(m => m.FamilyId);
            e.HasMany(x => x.DeclineReasons).WithOne().HasForeignKey(d => d.FamilyId);
            e.Navigation(x => x.Members).HasField("_members");
            e.Navigation(x => x.DeclineReasons).HasField("_declineReasons");
            e.HasQueryFilter(x => !x.IsDeleted);
        });

        modelBuilder.Entity<FamilyMember>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.FamilyId, x.UserId }).IsUnique();
            e.Property(x => x.DisplayName).HasMaxLength(200).IsRequired();
            e.Property(x => x.DateOfBirth).HasColumnType("date");
            e.Property(x => x.ShareBirthday).HasDefaultValue(false);
            e.Property(x => x.Role).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.QuietHoursEnabled).HasDefaultValue(false);
            e.HasQueryFilter(x => !x.IsDeleted);
        });

        modelBuilder.Entity<MemberLocation>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.MemberId).IsUnique();
            e.HasIndex(x => new { x.FamilyId, x.SharingEnabled });
        });

        modelBuilder.Entity<MemberLocationViewerGrant>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.SharingMemberId, x.ViewerMemberId }).IsUnique();
            e.HasIndex(x => new { x.FamilyId, x.ViewerMemberId });
        });

        modelBuilder.Entity<SavedPlace>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.FamilyId, x.IsActive });
            e.Property(x => x.Name).HasMaxLength(120).IsRequired();
        });

        modelBuilder.Entity<MemberPlacePresence>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.MemberId, x.PlaceId }).IsUnique();
            e.HasIndex(x => new { x.FamilyId, x.PlaceId });
        });

        modelBuilder.Entity<CheckInRequest>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.FamilyId, x.TargetMemberId, x.Status, x.DueAtUtc });
            e.HasIndex(x => new { x.FamilyId, x.RequesterMemberId, x.CreatedAtUtc });
            e.Property(x => x.Status).HasMaxLength(20).IsRequired();
            e.Property(x => x.ResponseMessage).HasMaxLength(500);
        });

        modelBuilder.Entity<PottyAttempt>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.FamilyId, x.MemberId, x.RecordedAtUtc });
            e.Property(x => x.Kind).HasConversion<string>().HasMaxLength(20).IsRequired();
        });

        modelBuilder.Entity<MemberLocationHistory>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.MemberId, x.RecordedAtUtc });
            e.HasIndex(x => new { x.FamilyId, x.MemberId, x.RecordedAtUtc });
        });

        modelBuilder.Entity<DeclineReason>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Text).HasMaxLength(200).IsRequired();
            e.HasQueryFilter(x => !x.IsDeleted);
        });

        modelBuilder.Entity<TaskItem>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.FamilyId);
            e.HasIndex(x => new { x.FamilyId, x.AssigneeMemberId, x.Status });
            e.Property(x => x.AssigneeMemberId).HasColumnName("AssignedToMemberId");
            e.Property(x => x.Title).HasMaxLength(300).IsRequired();
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(30);
            e.Property(x => x.Priority).HasConversion<string>().HasMaxLength(20);
            e.HasMany(x => x.History).WithOne().HasForeignKey(h => h.TaskId);
            e.HasMany(x => x.TimeSegments).WithOne().HasForeignKey(s => s.TaskId);
            e.Navigation(x => x.History).HasField("_history");
            e.Navigation(x => x.TimeSegments).HasField("_timeSegments");
            e.HasQueryFilter(x => !x.IsDeleted);
        });

        // History rows and time segments are appended to a tracked task's private collections
        // with client-generated IDs. Without ValueGeneratedNever, EF treats a new child with a
        // non-default key as existing and issues an UPDATE, so cancel/skip/defer failed with a
        // concurrency conflict. With it, children discovered through the task are inserted.
        modelBuilder.Entity<TaskHistoryEntry>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).ValueGeneratedNever();
            e.HasIndex(x => x.TaskId);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(30);
            e.Property(x => x.Detail).HasMaxLength(1000);
        });

        modelBuilder.Entity<TaskTimeSegment>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).ValueGeneratedNever();
            e.HasIndex(x => x.TaskId);
        });

        modelBuilder.Entity<RecurrenceDefinition>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.FamilyId);
            e.Property(x => x.Title).HasMaxLength(300).IsRequired();
            e.Property(x => x.Frequency).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.DeclinePolicy).HasConversion<string>().HasMaxLength(30);
            e.Property(x => x.PreferredTime).HasColumnType("time without time zone");
            e.HasQueryFilter(x => !x.IsDeleted);
        });

        modelBuilder.Entity<CalendarEvent>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.FamilyId, x.StartUtc });
            e.HasIndex(x => new { x.FamilyId, x.ExternalProvider, x.ExternalEventId });
            e.HasIndex(x => new { x.FamilyId, x.GeneratedEventKey }).IsUnique();
            e.Property(x => x.Title).HasMaxLength(300).IsRequired();
            e.Property(x => x.ExternalProvider).HasMaxLength(40);
            e.Property(x => x.ExternalEventId).HasMaxLength(256);
            e.Property(x => x.ExternalCalendarId).HasMaxLength(256);
            e.Property(x => x.GeneratedEventKey).HasMaxLength(180);
            e.HasQueryFilter(x => !x.IsDeleted);
        });

        modelBuilder.Entity<GoogleCalendarConnection>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.MemberId).IsUnique();
            e.HasIndex(x => new { x.FamilyId, x.IsActive });
            e.Property(x => x.GoogleAccountEmail).HasMaxLength(320);
            e.Property(x => x.AccessToken).HasMaxLength(4000).IsRequired();
            e.Property(x => x.RefreshToken).HasMaxLength(4000).IsRequired();
            e.Property(x => x.CalendarId).HasMaxLength(256).IsRequired();
            e.Property(x => x.SyncToken).HasMaxLength(1024);
            e.HasQueryFilter(x => !x.IsDeleted);
        });

        modelBuilder.Entity<ChatChannel>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.FamilyId, x.Kind });
            e.Property(x => x.Name).HasMaxLength(120).IsRequired();
            e.Property(x => x.Kind).HasConversion<string>().HasMaxLength(20);
            e.HasQueryFilter(x => !x.IsDeleted);
        });

        modelBuilder.Entity<ChatMessage>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.ChannelId, x.SentAtUtc });
            e.HasIndex(x => x.FamilyId);
            e.Property(x => x.Body).HasMaxLength(4000).IsRequired();
            e.HasIndex(x => new { x.SenderMemberId, x.ClientMessageId })
                .IsUnique()
                .HasDatabaseName("UX_ChatMessages_Sender_ClientMessageId")
                .HasFilter("\"ClientMessageId\" IS NOT NULL");
            e.HasQueryFilter(x => !x.IsDeleted);
        });

        modelBuilder.Entity<Request>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.FamilyId);
            e.HasIndex(x => new { x.FamilyId, x.Status });
            e.HasIndex(x => new { x.FamilyId, x.RecipientMemberId });
            e.Property(x => x.Title).HasMaxLength(300).IsRequired();
            e.Property(x => x.Type).HasConversion<string>().HasMaxLength(30);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(30);
            e.Property(x => x.Amount).HasPrecision(18, 2);
            e.HasMany(x => x.History).WithOne().HasForeignKey(h => h.RequestId);
            e.HasMany(x => x.PendingQuestions).WithOne().HasForeignKey(q => q.RequestId);
            e.Navigation(x => x.History).HasField("_history");
            e.Navigation(x => x.PendingQuestions).HasField("_pendingQuestions");
            e.HasQueryFilter(x => !x.IsDeleted);
        });

        modelBuilder.Entity<RequestHistoryEntry>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.RequestId);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(30);
        });

        modelBuilder.Entity<RequestQuestionInstance>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.RequestId);
            e.Property(x => x.QuestionText).HasMaxLength(1000).IsRequired();
            e.Property(x => x.AnswerText).HasMaxLength(2000);
        });

        modelBuilder.Entity<RequestTypeDefinition>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Code).HasConversion<string>().HasMaxLength(30);
            e.Property(x => x.Name).HasMaxLength(100).IsRequired();
            e.HasQueryFilter(x => !x.IsDeleted);
        });

        modelBuilder.Entity<Condition>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.FamilyId);
            e.HasIndex(x => x.RequestId);
            e.Property(x => x.Name).HasMaxLength(200).IsRequired();
            e.Property(x => x.Type).HasConversion<string>().HasMaxLength(30);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20);
            e.Property(x => x.LogicGroup).HasConversion<string>().HasMaxLength(10);
            e.HasQueryFilter(x => !x.IsDeleted);
        });

        modelBuilder.Entity<ApprovalPolicy>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.FamilyId);
            e.Property(x => x.Name).HasMaxLength(200).IsRequired();
            e.Property(x => x.Mode).HasConversion<string>().HasMaxLength(30);
            e.Property(x => x.AppliesToType).HasConversion<string>().HasMaxLength(30);
            e.Property(x => x.MaxAmountForAdult).HasPrecision(18, 2);
            e.Property(x => x.MaxAmountForTeen).HasPrecision(18, 2);
            e.HasQueryFilter(x => !x.IsDeleted);
        });

        modelBuilder.Entity<PolicyOverride>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.RequestId);
            e.HasQueryFilter(x => !x.IsDeleted);
        });

        modelBuilder.Entity<ExecutionPlan>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.RequestId).IsUnique();
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(20)
                // Concurrent commits race on Proposed -> Committed; the loser gets a 409 and its
                // whole SaveChanges (tasks, events) rolls back.
                .IsConcurrencyToken();
            e.HasMany(x => x.Items).WithOne().HasForeignKey(i => i.ExecutionPlanId);
            e.Navigation(x => x.Items).HasField("_items");
            e.HasQueryFilter(x => !x.IsDeleted);
        });

        modelBuilder.Entity<ExecutionItem>(e =>
        {
            e.HasKey(x => x.Id);
            e.Property(x => x.Type).HasConversion<string>().HasMaxLength(30);
            e.Property(x => x.Title).HasMaxLength(300).IsRequired();
        });

        modelBuilder.Entity<ProcurementItem>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.FamilyId);
            e.HasIndex(x => new { x.FamilyId, x.Status });
            e.Property(x => x.Name).HasMaxLength(300).IsRequired();
            // Concurrency token: a double-submitted purchase records the purchase once.
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(30).IsConcurrencyToken();
            e.Property(x => x.PurchasedStore).HasMaxLength(120);
            e.HasIndex(x => new { x.FamilyId, x.PurchasedAtUtc });
            e.Property(x => x.EstimatedPrice).HasPrecision(18, 2);
            e.Property(x => x.ActualPrice).HasPrecision(18, 2);
            e.HasQueryFilter(x => !x.IsDeleted);
        });

        modelBuilder.Entity<ProcurementItemSource>(e =>
        {
            e.ToTable("ProcurementItemSources");
            e.HasKey(x => x.Id);
            e.Property(x => x.Id).ValueGeneratedNever();
            e.Property(x => x.SourceKey).HasMaxLength(80).IsRequired();
            e.Property(x => x.IngredientKey).HasMaxLength(300).IsRequired();
            e.Property(x => x.BaseUnit).HasMaxLength(20).IsRequired();
            e.Property(x => x.BaseQuantity).HasPrecision(18, 4);
            e.HasIndex(x => new { x.FamilyId, x.SourceKey, x.IngredientKey }).IsUnique();
            e.HasIndex(x => x.ProcurementItemId);
        });

        modelBuilder.Entity<Product>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.FamilyId);
            e.Property(x => x.Name).HasMaxLength(300).IsRequired();
            e.Property(x => x.TypicalPrice).HasPrecision(18, 2);
            e.HasQueryFilter(x => !x.IsDeleted);
        });

        modelBuilder.Entity<Cart>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.FamilyId);
            e.Property(x => x.StoreName).HasMaxLength(200).IsRequired();
            e.Ignore(x => x.ItemIds);
            e.HasQueryFilter(x => !x.IsDeleted);
        });

        modelBuilder.Entity<Notification>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.RecipientMemberId, x.IsRead });
            e.Property(x => x.Type).HasConversion<string>().HasMaxLength(40);
            e.Property(x => x.Title).HasMaxLength(300).IsRequired();
            e.Property(x => x.Body).HasMaxLength(2000);
            e.HasQueryFilter(x => !x.IsDeleted);
        });

        modelBuilder.Entity<TaskTimingRecord>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => new { x.FamilyId, x.TaskCategory });
            e.Property(x => x.TaskCategory).HasMaxLength(100).IsRequired();
        });

        modelBuilder.Entity<DeviceRegistration>(e =>
        {
            e.HasKey(x => x.Id);
            e.HasIndex(x => x.Token).IsUnique();
            e.HasIndex(x => new { x.MemberId, x.IsActive });
            e.Property(x => x.Token).HasMaxLength(512).IsRequired();
            e.Property(x => x.Platform).HasMaxLength(40).IsRequired();
            e.Property(x => x.DeviceName).HasMaxLength(120);
            e.HasQueryFilter(x => !x.IsDeleted);
        });

        ConfigureMeals(modelBuilder);
        ConfigureInvites(modelBuilder);
        ConfigureFinance(modelBuilder);
    }
}
