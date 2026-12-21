namespace FamilyOS.Maui.Services;

public sealed record CalendarEventDto(
    Guid Id, string Title, string? Description, DateTime StartUtc, DateTime? EndUtc,
    bool AllDay, string? Location, Guid? LinkedTaskId, Guid? LinkedRequestId, bool IsSystemGenerated = false);

public sealed record CalendarEventWriteDto(
    string Title, DateTime StartUtc, DateTime? EndUtc, bool AllDay, string? Location,
    string? Description = null, Guid? LinkedTaskId = null, Guid? LinkedRequestId = null);
