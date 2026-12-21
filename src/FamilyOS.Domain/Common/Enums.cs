namespace FamilyOS.Domain.Common;

public enum FamilyRole
{
    Owner = 0,
    Adult = 1,
    Teen = 2,
    Child = 3
}

public enum FamilyTaskStatus
{
    Created = 0,
    Assigned = 1,
    Accepted = 2,
    InProgress = 3,
    Completed = 4,
    Declined = 5,
    Deferred = 6,
    Reassigned = 7,
    Cancelled = 8,
    Skipped = 9,
    Paused = 10,
    AwaitingApproval = 11
}

public enum TaskPriority
{
    Low = 0,
    Normal = 1,
    High = 2,
    Urgent = 3
}

public enum QuestionType
{
    Text = 0,
    Number = 1,
    Boolean = 2,
    Choice = 3,
    DateTime = 4,
    Multiline = 5,
    PersonSelection = 6,
    Location = 7,
    YesNo = 8,
    MoneyAmount = 9,
    Date = 10
}

public enum ProcurementItemStatus
{
    Queued = 0,
    InCart = 1,
    Purchased = 2,
    Cancelled = 3,
    Held = 4,
    Deferred = 5,
    NoLongerNeeded = 6,
    Approved = 7
}

public enum CartStatus
{
    Active = 0,
    CheckedOut = 1,
    Abandoned = 2
}

public enum RecurrenceFrequency
{
    None = -1,
    Daily = 0,
    Weekly = 1,
    BiWeekly = 2,
    Monthly = 3,
    Yearly = 4
}

public enum DeclinePolicy
{
    NoChange = 0,
    OfferReassignment = 1,
    SkipInstance = 2,
    CancelSeries = 3
}

public enum ExecutionPlanStatus
{
    Draft = 0,
    Proposed = 1,
    Committed = 2,
    Completed = 3,
    Cancelled = 4
}

public enum ExecutionItemType
{
    Task = 0,
    CalendarEvent = 1,
    ProcurementItem = 2
}

public enum NotificationType
{
    Info = 0,
    TaskAssigned = 1,
    RequestSubmitted = 2,
    RequestApproved = 3,
    RequestDenied = 4,
    ConditionPending = 5,
    CalendarReminder = 6,
    ProcurementChanged = 7,
    TaskDeclined = 8,
    RequestQuestionAsked = 9,
    LocationArrived = 10,
    LocationDeparted = 11,
    EmergencySos = 12,
    CheckInRequested = 13,
    CheckInResponded = 14,
    RequestReceived = 15
}

public enum CalendarEventStatus
{
    Scheduled = 0,
    Cancelled = 1,
    Completed = 2
}

public enum ConditionState
{
    Pending = 0,
    Met = 1,
    Waived = 2
}

public enum PolicyDecisionKind
{
    Approve = 0,
    Deny = 1,
    DeferToAssign = 2,
    AskHouseholdAdult = 3
}

public enum ApprovalMode
{
    NeverRequire = 0,
    AlwaysRequire = 1,
    PolicyDetermined = 2
}
