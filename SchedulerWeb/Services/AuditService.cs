using Microsoft.EntityFrameworkCore;
using SchedulerWeb.Data;
using SchedulerWeb.Models;

public class AuditService : IAuditService
{
    private readonly ILogger<AuditService> _logger;
    //private readonly SchedulerDbContext _db;
    private readonly IDbContextFactory<SchedulerDbContext> _dbFactory;

    private static readonly string[] DayNames =
        { "Sunday", "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday" };


    public AuditService(ILogger<AuditService> logger, IDbContextFactory<SchedulerDbContext> dbFactory)
    {
        _logger = logger;
        _dbFactory = dbFactory;
    }
    //public AuditService(ILogger<AuditService> logger, SchedulerDbContext db)
    //{
    //    _logger = logger;
    //    _db = db;
    //}

    // ── Existing ──────────────────────────────────────────────────────────────

    public async Task LogLoginAsync(string username, bool success, string? reason = null)
    {
        _logger.LogInformation(
            "Login attempt: User={Username}, Success={Success}, Reason={Reason}",
            username, success, reason ?? "N/A");

        await WriteAsync(new AuditLog
        {
            Username = username,
            Action = success ? "LOGIN_SUCCESS" : "LOGIN_FAILED",
            AdditionalInfo = reason
        });
    }

    public async Task LogAccessDeniedAsync(string username, string resource, string action)
    {
        _logger.LogWarning(
            "Access denied: User={Username}, Resource={Resource}, Action={Action}",
            username, resource, action);

        await WriteAsync(new AuditLog
        {
            Username = username,
            Action = "ACCESS_DENIED",
            EntityType = resource,
            AdditionalInfo = action
        });
    }

    public async Task LogPasswordChangeAsync(string username, string changedBy)
    {
        _logger.LogInformation(
            "Password changed: User={Username}, ChangedBy={ChangedBy}",
            username, changedBy);

        await WriteAsync(new AuditLog
        {
            Username = username,
            Action = "PASSWORD_CHANGED",
            AdditionalInfo = $"ChangedBy={changedBy}"
        });
    }

    // ── Schedule audit ────────────────────────────────────────────────────────

    public async Task LogScheduleCreatedAsync(string username, Schedule schedule)
    {
        _logger.LogInformation(
            "[AUDIT] SCHEDULE_CREATED | User={User} | ScheduleID={ScheduleID} | Name={Name} | Tenant={Tenant}",
            username, schedule.ScheduleID, schedule.ScheduleName, schedule.TenantName);

        await WriteAsync(new AuditLog
        {
            Username = username,
            Action = "SCHEDULE_CREATED",
            EntityType = "Schedule",
            EntityID = schedule.ScheduleID,
            EntityName = schedule.ScheduleName,
            TenantID = schedule.TenantID,
            TenantName = schedule.TenantName
        });
    }

    public async Task LogScheduleEditedAsync(string username, Schedule before, Schedule after)
    {
        var changes = BuildScheduleDiff(before, after);

        if (changes.Count == 0)
        {
            _logger.LogInformation(
                "[AUDIT] SCHEDULE_EDITED | User={User} | ScheduleID={ScheduleID} | Name={Name} | NoChanges=true",
                username, after.ScheduleID, after.ScheduleName);
            return;
        }

        foreach (var c in changes)
        {
            _logger.LogInformation(
                "[AUDIT] SCHEDULE_EDITED | User={User} | ScheduleID={ScheduleID} | Name={Name} | " +
                "Field={Field} | OldValue={OldValue} | NewValue={NewValue}",
                username, after.ScheduleID, after.ScheduleName,
                c.Field, c.OldValue ?? "(empty)", c.NewValue ?? "(empty)");

            await WriteAsync(new AuditLog
            {
                Username = username,
                Action = "SCHEDULE_EDITED",
                EntityType = "Schedule",
                EntityID = after.ScheduleID,
                EntityName = after.ScheduleName,
                TenantID = after.TenantID,
                TenantName = after.TenantName,
                Field = c.Field,
                OldValue = c.OldValue,
                NewValue = c.NewValue
            });
        }
    }

    public async Task LogScheduleDeletedAsync(string username, Schedule schedule)
    {
        _logger.LogInformation(
            "[AUDIT] SCHEDULE_DELETED | User={User} | ScheduleID={ScheduleID} | Name={Name} | Tenant={Tenant}",
            username, schedule.ScheduleID, schedule.ScheduleName, schedule.TenantName);

        await WriteAsync(new AuditLog
        {
            Username = username,
            Action = "SCHEDULE_DELETED",
            EntityType = "Schedule",
            EntityID = schedule.ScheduleID,
            EntityName = schedule.ScheduleName,
            TenantID = schedule.TenantID,
            TenantName = schedule.TenantName
        });
    }

    public async Task LogOpeningHoursSavedAsync(string username, int scheduleId, string scheduleName,
        List<OpeningHours> before, List<OpeningHours> after)
    {
        var changedDays = new List<string>();

        foreach (var newH in after)
        {
            var oldH = before.FirstOrDefault(h => h.DayOfWeek == newH.DayOfWeek);
            var diff = BuildOpeningHoursDiff(oldH, newH);
            if (diff.Count == 0) continue;

            var day = DayNames[newH.DayOfWeek % 7];
            changedDays.Add(day);

            foreach (var c in diff)
            {
                _logger.LogInformation(
                    "[AUDIT] OPENING_HOURS_CHANGED | User={User} | ScheduleID={ScheduleID} | " +
                    "Name={Name} | Day={Day} | Field={Field} | OldValue={OldValue} | NewValue={NewValue}",
                    username, scheduleId, scheduleName,
                    day, c.Field, c.OldValue ?? "(empty)", c.NewValue ?? "(empty)");

                await WriteAsync(new AuditLog
                {
                    Username = username,
                    Action = "OPENING_HOURS_CHANGED",
                    EntityType = "OpeningHours",
                    EntityID = scheduleId,
                    EntityName = scheduleName,
                    Field = c.Field,
                    OldValue = c.OldValue,
                    NewValue = c.NewValue,
                    AdditionalInfo = $"Day={day}"
                });
            }
        }

        var summary = changedDays.Count > 0 ? string.Join(", ", changedDays) : "none";

        _logger.LogInformation(
            "[AUDIT] OPENING_HOURS_SAVED | User={User} | ScheduleID={ScheduleID} | Name={Name} | ChangedDays={ChangedDays}",
            username, scheduleId, scheduleName, summary);

        await WriteAsync(new AuditLog
        {
            Username = username,
            Action = "OPENING_HOURS_SAVED",
            EntityType = "OpeningHours",
            EntityID = scheduleId,
            EntityName = scheduleName,
            AdditionalInfo = $"ChangedDays={summary}"
        });
    }

    // ── Private write helper ──────────────────────────────────────────────────

    private async Task WriteAsync(AuditLog entry)
    {
        try
        {
            entry.LogDate = DateTime.Now;
            await using var db = await _dbFactory.CreateDbContextAsync();
            await db.AuditLogs.AddAsync(entry);
            await db.SaveChangesAsync();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to write audit log entry: Action={Action}, User={User}",
                entry.Action, entry.Username);
        }
    }

    //private async Task WriteAsync(AuditLog entry)
    //{
    //    try
    //    {
    //        entry.LogDate = DateTime.Now;
    //        await _db.AuditLogs.AddAsync(entry);
    //        await _db.SaveChangesAsync();
    //    }
    //    catch (Exception ex)
    //    {
    //        // Never let audit failures crash the application
    //        _logger.LogError(ex, "Failed to write audit log entry: Action={Action}, User={User}",
    //            entry.Action, entry.Username);
    //    }
    //}

    // ── Diff helpers ──────────────────────────────────────────────────────────

    private record FieldChange(string Field, string? OldValue, string? NewValue);

    private static List<FieldChange> BuildScheduleDiff(Schedule before, Schedule after)
    {
        var c = new List<FieldChange>();
        Chk(c, "ScheduleName", before.ScheduleName, after.ScheduleName);
        Chk(c, "Description", before.Description, after.Description);
        Chk(c, "TimeZone", before.TimeZone, after.TimeZone);
        Chk(c, "IsActive", before.IsActive.ToString(), after.IsActive.ToString());
        return c;
    }

    private static List<FieldChange> BuildOpeningHoursDiff(OpeningHours? before, OpeningHours after)
    {
        var c = new List<FieldChange>();
        if (before == null)
        {
            c.Add(new FieldChange("Row", "(new)", FormatDaySummary(after)));
            return c;
        }
        Chk(c, "IsClosed", before.IsClosed.ToString(), after.IsClosed.ToString());
        ChkT(c, "P1_Start", before.Period1_StartTime, after.Period1_StartTime);
        ChkT(c, "P1_End", before.Period1_EndTime, after.Period1_EndTime);
        ChkT(c, "P2_Start", before.Period2_StartTime, after.Period2_StartTime);
        ChkT(c, "P2_End", before.Period2_EndTime, after.Period2_EndTime);
        ChkT(c, "P3_Start", before.Period3_StartTime, after.Period3_StartTime);
        ChkT(c, "P3_End", before.Period3_EndTime, after.Period3_EndTime);
        ChkT(c, "P4_Start", before.Period4_StartTime, after.Period4_StartTime);
        ChkT(c, "P4_End", before.Period4_EndTime, after.Period4_EndTime);
        Chk(c, "ClosedAudio", before.ClosedMessageAudioFile, after.ClosedMessageAudioFile);
        Chk(c, "ClosedRedir", before.RedirectToNumber, after.RedirectToNumber);
        Chk(c, "ClearCall", before.ClearCall.ToString(), after.ClearCall.ToString());
        Chk(c, "Gap1_Audio", before.Closed1_MessageAudioFile, after.Closed1_MessageAudioFile);
        Chk(c, "Gap1_Redir", before.Closed1_RedirectToNumber, after.Closed1_RedirectToNumber);
        Chk(c, "Gap1_Clear", before.Closed1_ClearCall?.ToString(), after.Closed1_ClearCall?.ToString());
        Chk(c, "Gap2_Audio", before.Closed2_MessageAudioFile, after.Closed2_MessageAudioFile);
        Chk(c, "Gap2_Redir", before.Closed2_RedirectToNumber, after.Closed2_RedirectToNumber);
        Chk(c, "Gap2_Clear", before.Closed2_ClearCall?.ToString(), after.Closed2_ClearCall?.ToString());
        Chk(c, "Gap3_Audio", before.Closed3_MessageAudioFile, after.Closed3_MessageAudioFile);
        Chk(c, "Gap3_Redir", before.Closed3_RedirectToNumber, after.Closed3_RedirectToNumber);
        Chk(c, "Gap3_Clear", before.Closed3_ClearCall?.ToString(), after.Closed3_ClearCall?.ToString());
        return c;
    }

    private static void Chk(List<FieldChange> list, string field, string? before, string? after)
    {
        if (!string.Equals(before ?? "", after ?? "", StringComparison.Ordinal))
            list.Add(new FieldChange(field, before, after));
    }

    private static void ChkT(List<FieldChange> list, string field, TimeSpan? before, TimeSpan? after)
        => Chk(list, field,
            before.HasValue ? before.Value.ToString(@"hh\:mm") : null,
            after.HasValue ? after.Value.ToString(@"hh\:mm") : null);

    private static string FormatDaySummary(OpeningHours h)
    {
        if (h.IsClosed) return "Closed";
        var p = new List<string>();
        if (h.Period1_StartTime.HasValue) p.Add($"{h.Period1_StartTime:hh\\:mm}-{h.Period1_EndTime:hh\\:mm}");
        if (h.Period2_StartTime.HasValue) p.Add($"{h.Period2_StartTime:hh\\:mm}-{h.Period2_EndTime:hh\\:mm}");
        if (h.Period3_StartTime.HasValue) p.Add($"{h.Period3_StartTime:hh\\:mm}-{h.Period3_EndTime:hh\\:mm}");
        if (h.Period4_StartTime.HasValue) p.Add($"{h.Period4_StartTime:hh\\:mm}-{h.Period4_EndTime:hh\\:mm}");
        return p.Any() ? string.Join(", ", p) : "Open";
    }
}