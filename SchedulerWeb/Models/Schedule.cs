namespace SchedulerWeb.Models

{
    public class Schedule
    {
        public int ScheduleID { get; set; }
        public int TenantID { get; set; }
        public string ScheduleName { get; set; } = string.Empty;
        public string? Description { get; set; }
        public string TimeZone { get; set; } = "W. Europe Standard Time";
        public bool IsActive { get; set; } = true;
        public DateTime CreatedDate { get; set; }
        public DateTime ModifiedDate { get; set; }
        public string? CreatedBy { get; set; }
        public string? ModifiedBy { get; set; }

        // Navigation properties
        public Tenant? Tenant { get; set; }
        public List<OpeningHours> OpeningHours { get; set; } = new();
        public List<ScheduleException> Exceptions { get; set; } = new();

        // Computed property for display
        public string TenantName => Tenant?.TenantName ?? "Unknown";

        public int? ExceptionTypeID { get; set; }
        public ExceptionType? ExceptionType { get; set; }
    }

    public class Tenant
    {
        public int ID { get; set; }
        public int TenantID { get; set; }
        public string TenantName { get; set; } = string.Empty;
        public string? TenantCode { get; set; }
        public bool IsActive { get; set; } = true;
        public DateTime CreatedDate { get; set; }

        public List<Schedule> Schedules { get; set; } = new();
    }

    public class PlayMessage
    {
        public int PlayMessageId { get; set; }
        public string MessageName { get; set; } = string.Empty;
        public string PlayMessageNum { get; set; } = string.Empty;
        public string? AudioFiles { get; set; }

        public string DisplayText => $"{MessageName} ({PlayMessageNum})";
    }



    public class OpeningHours
    {
        public int OpeningHoursID { get; set; }
        public int ScheduleID { get; set; }
        public int DayOfWeek { get; set; }

        // 4 Opening Periods
        public TimeSpan? Period1_StartTime { get; set; }
        public TimeSpan? Period1_EndTime { get; set; }
        public TimeSpan? Period2_StartTime { get; set; }
        public TimeSpan? Period2_EndTime { get; set; }
        public TimeSpan? Period3_StartTime { get; set; }
        public TimeSpan? Period3_EndTime { get; set; }
        public TimeSpan? Period4_StartTime { get; set; }
        public TimeSpan? Period4_EndTime { get; set; }
        public string? Period1_RedirectToNumber { get; set; }
        public string? Period2_RedirectToNumber { get; set; }
        public string? Period3_RedirectToNumber { get; set; }
        public string? Period4_RedirectToNumber { get; set; }


        public bool IsClosed { get; set; }

        public string? ClosedMessagePrompt { get; set; }
        public string? ClosedMessageAudioFile { get; set; }
        public string? RedirectToNumber { get; set; }
        public bool ClearCall { get; set; } = true;

        public string? Closed1_MessageAudioFile { get; set; }
        public string? Closed1_RedirectToNumber { get; set; }
        public bool? Closed1_ClearCall { get; set; }

        public string? Closed2_MessageAudioFile { get; set; }
        public string? Closed2_RedirectToNumber { get; set; }
        public bool? Closed2_ClearCall { get; set; }

        public string? Closed3_MessageAudioFile { get; set; }
        public string? Closed3_RedirectToNumber { get; set; }
        public bool? Closed3_ClearCall { get; set; }

        public Schedule? Schedule { get; set; }

        public string DayName => ((DayOfWeek)DayOfWeek).ToString();
    }

    public class ScheduleException
    {
        public int ExceptionID { get; set; }
        public int ScheduleID { get; set; }
        public string ExceptionName { get; set; } = string.Empty;
        public DateTime StartDateTime { get; set; }
        public DateTime EndDateTime { get; set; }
        public string ExceptionType { get; set; } = "Custom";

        // ✅ FOREIGN KEY: Must come BEFORE navigation property
        public int? ExceptionTypeID { get; set; }

        // ✅ Add this NEW property for display name
        public string? ExceptionTypeName { get; set; }

        public string Status { get; set; } = "Closed";
        public string? ClosedMessagePrompt { get; set; }
        public string? ClosedMessageAudioFile { get; set; }
        public string? RedirectToNumber { get; set; }
        public string? RedirectToQueue { get; set; }
        public bool IsRecurring { get; set; }
        public string? RecurrencePattern { get; set; }
        public DateTime? RecurrenceEndDate { get; set; }
        public Guid? RecurrenceGroupID { get; set; }
        public bool IsActive { get; set; } = true;
        public bool ClearCall { get; set; } = true;
        public bool IsAvalanche { get; set; } = false;
        public DateTime CreatedDate { get; set; }
        public DateTime ModifiedDate { get; set; }
        public string? CreatedBy { get; set; }
        public string? ModifiedBy { get; set; }

        public Schedule? Schedule { get; set; }

        public string Title => ExceptionName;
        public string Start => StartDateTime.ToString("yyyy-MM-ddTHH:mm:ss");
        public string End => EndDateTime.ToString("yyyy-MM-ddTHH:mm:ss");
        public string Color => IsAvalanche ? "#fd7e14" : (Status == "Open" ? "#28a745" : "#dc3545");
    }

    public class ScheduleGroup
    {
        public int GroupID { get; set; }
        public int TenantID { get; set; }
        public string GroupName { get; set; } = string.Empty;
        public string? Description { get; set; }
        public bool IsActive { get; set; } = true;
        public DateTime CreatedDate { get; set; }
        public string? CreatedBy { get; set; }

        public List<Schedule> Schedules { get; set; } = new();
        public int ScheduleCount { get; set; }

        // Navigation
        public Tenant? Tenant { get; set; }
        public string TenantName => Tenant?.TenantName ?? string.Empty;
    }

    /// <summary>
    /// PHASE 2 UPDATE: Added UserID property for proper referential integrity
    /// Username is kept temporarily for backward compatibility
    /// </summary>
    public class UserGroupAccess
    {
        public int AccessID { get; set; }
        public int UserID { get; set; }  // ← NEW: Foreign key to Users table
        public string Username { get; set; } = string.Empty;  // ← KEEP for now (remove in Phase 4)
        public int GroupID { get; set; }
        public string AccessLevel { get; set; } = "Edit";  // ← CHANGED default from "Read" to "Edit"
        public DateTime GrantedDate { get; set; }
        public string? GrantedBy { get; set; }

        // Navigation properties
        public AppUser? User { get; set; }  // ← NEW
        public ScheduleGroup? Group { get; set; }
    }

    public class AudioMessage
    {
        public int MessageID { get; set; }
        public int TenantID { get; set; }
        public string MessageName { get; set; } = string.Empty;
        public string? MessageText { get; set; }
        public string? AudioFilePath { get; set; }
        public string MessageType { get; set; } = "Closed";
        public bool IsActive { get; set; } = true;
        public DateTime CreatedDate { get; set; }
    }
}
