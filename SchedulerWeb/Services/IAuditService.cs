using SchedulerWeb.Models;

public interface IAuditService
{
    // Existing
    Task LogLoginAsync(string username, bool success, string? reason = null);
    Task LogAccessDeniedAsync(string username, string resource, string action);
    Task LogPasswordChangeAsync(string username, string changedBy);

    // Schedule audit
    Task LogScheduleCreatedAsync(string username, Schedule schedule);
    Task LogScheduleEditedAsync(string username, Schedule before, Schedule after);
    Task LogScheduleDeletedAsync(string username, Schedule schedule);
    Task LogOpeningHoursSavedAsync(string username, int scheduleId, string scheduleName,
        List<OpeningHours> before, List<OpeningHours> after);
}