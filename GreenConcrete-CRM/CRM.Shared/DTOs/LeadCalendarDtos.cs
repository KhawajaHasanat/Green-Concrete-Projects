namespace CRM.Shared.DTOs;

public record LeadCalendarDayDto(
    DateTime Date,
    int TotalCount,
    int SaudiCount,
    int UaeCount,
    int EgyptCount,
    int OtherCount
);
