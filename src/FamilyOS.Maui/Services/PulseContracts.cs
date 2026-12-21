namespace FamilyOS.Maui.Services;

public sealed record PulseDto(
    string Greeting,
    string Role,
    string? RoleHint,
    PulseNextActionDto? NextAction,
    List<PulseAttentionItemDto> NeedsAttention,
    List<PulseAttentionItemDto> WaitingBlockers,
    List<PulseUpcomingItemDto> ComingUp,
    PulseHouseholdSummaryDto Household,
    PulseProcurementSummaryDto? Procurement,
    List<PulseConditionItemDto> Conditions,
    string? BirthdayGreeting = null);

public sealed record PulseNextActionDto(
    string Kind, Guid EntityId, string Title, string? Subtitle, string PrimaryAction, string? DueLabel);

public sealed record PulseAttentionItemDto(
    string Kind, Guid EntityId, string Title, string Reason, string ActionLabel);

public sealed record PulseUpcomingItemDto(
    string Kind, Guid EntityId, string Title, DateTime WhenUtc, string? Location);

public sealed record PulseHouseholdSummaryDto(
    int RequestsAwaitingApproval, int TasksDueToday, int TasksNeedingAcceptance, string? NextShoppingTrip);

public sealed record PulseProcurementSummaryDto(int ApprovedItems, int ReadyForStore, string? PrimaryStore);

public sealed record PulseConditionItemDto(Guid Id, string Name, string Status, string? RelatedTitle);
