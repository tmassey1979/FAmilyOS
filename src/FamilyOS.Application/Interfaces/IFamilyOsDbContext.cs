using FamilyOS.Domain.Approvals;
using FamilyOS.Domain.Billing;
using FamilyOS.Domain.Calendar;
using FamilyOS.Domain.Chat;
using FamilyOS.Domain.Conditions;
using FamilyOS.Domain.Execution;
using FamilyOS.Domain.Family;
using FamilyOS.Domain.Finance;
using FamilyOS.Domain.Meals;
using FamilyOS.Domain.Legal;
using FamilyOS.Domain.Notifications;
using FamilyOS.Domain.Procurement;
using FamilyOS.Domain.Requests;
using FamilyOS.Domain.Tasks;
using FamilyOS.Domain.TimeIntelligence;
using Microsoft.EntityFrameworkCore;

namespace FamilyOS.Application.Interfaces;

public interface IFamilyOsDbContext
{
    DbSet<User> Users { get; }
    DbSet<GooglePlayPurchaseRecord> GooglePlayPurchaseRecords { get; }
    DbSet<FamilyEntitlement> FamilyEntitlements { get; }
    DbSet<FamilyReferralRedemption> FamilyReferralRedemptions { get; }
    DbSet<LegalAgreementAcceptance> LegalAgreementAcceptances { get; }
    DbSet<Domain.Family.Family> Families { get; }
    DbSet<FamilyMember> FamilyMembers { get; }
    DbSet<DeclineReason> DeclineReasons { get; }
    DbSet<FamilyInvite> FamilyInvites { get; }
    DbSet<TaskItem> Tasks { get; }
    DbSet<TaskHistoryEntry> TaskHistory { get; }
    DbSet<TaskTimeSegment> TaskTimeSegments { get; }
    DbSet<RecurrenceDefinition> RecurrenceDefinitions { get; }
    DbSet<CalendarEvent> CalendarEvents { get; }
    DbSet<GoogleCalendarConnection> GoogleCalendarConnections { get; }
    DbSet<ChatChannel> ChatChannels { get; }
    DbSet<ChatMessage> ChatMessages { get; }
    DbSet<Request> Requests { get; }
    DbSet<RequestHistoryEntry> RequestHistory { get; }
    DbSet<RequestQuestionInstance> RequestQuestions { get; }
    DbSet<RequestTypeDefinition> RequestTypeDefinitions { get; }
    DbSet<Condition> Conditions { get; }
    DbSet<ApprovalPolicy> ApprovalPolicies { get; }
    DbSet<PolicyOverride> PolicyOverrides { get; }
    DbSet<ExecutionPlan> ExecutionPlans { get; }
    DbSet<ExecutionItem> ExecutionItems { get; }
    DbSet<ProcurementItem> ProcurementItems { get; }
    DbSet<ProcurementItemSource> ProcurementItemSources { get; }
    DbSet<Product> Products { get; }
    DbSet<Cart> Carts { get; }
    DbSet<Notification> Notifications { get; }
    DbSet<DeviceRegistration> DeviceRegistrations { get; }
    DbSet<TaskTimingRecord> TaskTimingRecords { get; }
    DbSet<MealPlan> MealPlans { get; }
    DbSet<MealEntry> MealEntries { get; }
    DbSet<Recipe> Recipes { get; }
    DbSet<IngredientCatalogItem> IngredientCatalog { get; }
    DbSet<RecipeIngredient> RecipeIngredients { get; }
    DbSet<RecipeTag> RecipeTags { get; }
    DbSet<RecipeTagLink> RecipeTagLinks { get; }
    DbSet<RecipeInstructionStep> RecipeInstructionSteps { get; }
    DbSet<RecipeMemberPreference> RecipeMemberPreferences { get; }
    DbSet<MealNomination> MealNominations { get; }
    DbSet<MealNominationVote> MealNominationVotes { get; }
    DbSet<BudgetEnvelope> BudgetEnvelopes { get; }
    DbSet<EnvelopeLedgerEntry> EnvelopeLedgerEntries { get; }
    DbSet<Allowance> Allowances { get; }
    DbSet<PhysicalAccount> PhysicalAccounts { get; }
    DbSet<Bill> Bills { get; }
    DbSet<SavingsGoal> SavingsGoals { get; }
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
}
