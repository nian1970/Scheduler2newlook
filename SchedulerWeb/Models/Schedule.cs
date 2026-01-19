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
    }

    public class Tenant
    {
        public int TenantID { get; set; }
        public string TenantName { get; set; } = string.Empty;
        public string? TenantCode { get; set; }
        public bool IsActive { get; set; } = true;
        public DateTime CreatedDate { get; set; }

        public List<Schedule> Schedules { get; set; } = new();
    }

    public class OpeningHours
    {
        public int OpeningHoursID { get; set; }
        public int ScheduleID { get; set; }
        public int DayOfWeek { get; set; } // 0=Sunday, 1=Monday, etc.
        public TimeSpan? Period1_StartTime { get; set; }
        public TimeSpan? Period1_EndTime { get; set; }
        public TimeSpan? Period2_StartTime { get; set; }
        public TimeSpan? Period2_EndTime { get; set; }
        public bool IsClosed { get; set; }

        // Add these two properties
        public string? ClosedMessagePrompt { get; set; }
        public string? ClosedMessageAudioFile { get; set; }
        public string? RedirectToNumber { get; set; }  // Add this line

        public Schedule? Schedule { get; set; }

        public string DayName => ((DayOfWeek)DayOfWeek).ToString();
    }
    //public class OpeningHours
    //{
    //    public int OpeningHoursID { get; set; }
    //    public int ScheduleID { get; set; }
    //    public int DayOfWeek { get; set; } // 0=Sunday, 1=Monday, etc.
    //    public TimeSpan? Period1_StartTime { get; set; }
    //    public TimeSpan? Period1_EndTime { get; set; }
    //    public TimeSpan? Period2_StartTime { get; set; }
    //    public TimeSpan? Period2_EndTime { get; set; }
    //    public bool IsClosed { get; set; }

    //    public Schedule? Schedule { get; set; }

    //    public string DayName => ((DayOfWeek)DayOfWeek).ToString();
    //}

    public class ScheduleException
    {
        public int ExceptionID { get; set; }
        public int ScheduleID { get; set; }
        public string ExceptionName { get; set; } = string.Empty;
        public DateTime StartDateTime { get; set; }
        public DateTime EndDateTime { get; set; }
        public string ExceptionType { get; set; } = "Custom";
        public string Status { get; set; } = "Closed";
        public string? ClosedMessagePrompt { get; set; }
        public string? ClosedMessageAudioFile { get; set; }
        public string? RedirectToNumber { get; set; }
        public string? RedirectToQueue { get; set; }
        public bool IsRecurring { get; set; }
        public string? RecurrencePattern { get; set; }
        public DateTime? RecurrenceEndDate { get; set; }
        public Guid? RecurrenceGroupID { get; set; }  // Add this line
        public bool IsActive { get; set; } = true;
        public bool ClearCall { get; set; } = true;
        public DateTime CreatedDate { get; set; }
        public DateTime ModifiedDate { get; set; }
        public string? CreatedBy { get; set; }
        public string? ModifiedBy { get; set; }

        public Schedule? Schedule { get; set; }

        public string Title => ExceptionName;
        public string Start => StartDateTime.ToString("yyyy-MM-ddTHH:mm:ss");
        public string End => EndDateTime.ToString("yyyy-MM-ddTHH:mm:ss");
        public string Color => Status == "Open" ? "#28a745" : "#dc3545";
    }

    public class ScheduleGroup
    {
        public int GroupID { get; set; }
        public string GroupName { get; set; } = string.Empty;
        public string? Description { get; set; }
        public bool IsActive { get; set; } = true;
        public DateTime CreatedDate { get; set; }
        public string? CreatedBy { get; set; }

        public List<Schedule> Schedules { get; set; } = new();
        public int ScheduleCount { get; set; }
    }

    public class UserGroupAccess
    {
        public int AccessID { get; set; }
        public string Username { get; set; } = string.Empty;
        public int GroupID { get; set; }
        public string AccessLevel { get; set; } = "Read"; // Read, Edit, Admin
        public DateTime GrantedDate { get; set; }
        public string? GrantedBy { get; set; }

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
