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

        // 4 Opening Periods
        public TimeSpan? Period1_StartTime { get; set; }
        public TimeSpan? Period1_EndTime { get; set; }
        public TimeSpan? Period2_StartTime { get; set; }
        public TimeSpan? Period2_EndTime { get; set; }
        public TimeSpan? Period3_StartTime { get; set; }
        public TimeSpan? Period3_EndTime { get; set; }
        public TimeSpan? Period4_StartTime { get; set; }
        public TimeSpan? Period4_EndTime { get; set; }

        public bool IsClosed { get; set; }

        // Default closed settings (before first / after last period, or all-day closed)
        public string? ClosedMessagePrompt { get; set; }
        public string? ClosedMessageAudioFile { get; set; }
        public string? RedirectToNumber { get; set; }
        public bool ClearCall { get; set; } = true;  // NEW: Clear call by default

        // Gap-specific settings (between periods)
        public string? Closed1_MessageAudioFile { get; set; }  // After Period 1
        public string? Closed1_RedirectToNumber { get; set; }
        public bool? Closed1_ClearCall { get; set; }  // NEW

        public string? Closed2_MessageAudioFile { get; set; }  // After Period 2
        public string? Closed2_RedirectToNumber { get; set; }
        public bool? Closed2_ClearCall { get; set; }  // NEW

        public string? Closed3_MessageAudioFile { get; set; }  // After Period 3
        public string? Closed3_RedirectToNumber { get; set; }
        public bool? Closed3_ClearCall { get; set; }  // NEW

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
        public bool ClearCall { get; set; } = true;  // Already exists ✓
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

//namespace SchedulerWeb.Models
//{
//    public class Schedule
//    {
//        public int ScheduleID { get; set; }
//        public int TenantID { get; set; }
//        public string ScheduleName { get; set; } = string.Empty;
//        public string? Description { get; set; }
//        public string TimeZone { get; set; } = "W. Europe Standard Time";
//        public bool IsActive { get; set; } = true;
//        public DateTime CreatedDate { get; set; }
//        public DateTime ModifiedDate { get; set; }
//        public string? CreatedBy { get; set; }
//        public string? ModifiedBy { get; set; }

//        // Navigation properties
//        public Tenant? Tenant { get; set; }
//        public List<OpeningHours> OpeningHours { get; set; } = new();
//        public List<ScheduleException> Exceptions { get; set; } = new();
//        // Computed property for display
//        public string TenantName => Tenant?.TenantName ?? "Unknown";
//    }

//    public class Tenant
//    {
//        public int TenantID { get; set; }
//        public string TenantName { get; set; } = string.Empty;
//        public string? TenantCode { get; set; }
//        public bool IsActive { get; set; } = true;
//        public DateTime CreatedDate { get; set; }

//        public List<Schedule> Schedules { get; set; } = new();
//    }

//    public class OpeningHours
//    {
//        public int OpeningHoursID { get; set; }
//        public int ScheduleID { get; set; }
//        public int DayOfWeek { get; set; } // 0=Sunday, 1=Monday, etc.

//        // Period 1
//        public TimeSpan? Period1_StartTime { get; set; }
//        public TimeSpan? Period1_EndTime { get; set; }

//        // Period 2
//        public TimeSpan? Period2_StartTime { get; set; }
//        public TimeSpan? Period2_EndTime { get; set; }

//        // Period 3 (NEW - for 4-period support)
//        public TimeSpan? Period3_StartTime { get; set; }
//        public TimeSpan? Period3_EndTime { get; set; }

//        // Period 4 (NEW - for 4-period support)
//        public TimeSpan? Period4_StartTime { get; set; }
//        public TimeSpan? Period4_EndTime { get; set; }

//        public bool IsClosed { get; set; }

//        // Default closed settings (used before Period 1 and after last period)
//        public string? ClosedMessagePrompt { get; set; }
//        public string? ClosedMessageAudioFile { get; set; }
//        public string? RedirectToNumber { get; set; }

//        // Closed settings for gap between Period 1 and Period 2 (NEW)
//        public string? Closed1_MessageAudioFile { get; set; }
//        public string? Closed1_RedirectToNumber { get; set; }

//        // Closed settings for gap between Period 2 and Period 3 (NEW)
//        public string? Closed2_MessageAudioFile { get; set; }
//        public string? Closed2_RedirectToNumber { get; set; }

//        // Closed settings for gap between Period 3 and Period 4 (NEW)
//        public string? Closed3_MessageAudioFile { get; set; }
//        public string? Closed3_RedirectToNumber { get; set; }

//        public Schedule? Schedule { get; set; }

//        public string DayName => ((DayOfWeek)DayOfWeek).ToString();
//    }
//    //public class OpeningHours
//    //{
//    //    public int OpeningHoursID { get; set; }
//    //    public int ScheduleID { get; set; }
//    //    public int DayOfWeek { get; set; } // 0=Sunday, 1=Monday, etc.
//    //    public TimeSpan? Period1_StartTime { get; set; }
//    //    public TimeSpan? Period1_EndTime { get; set; }
//    //    public TimeSpan? Period2_StartTime { get; set; }
//    //    public TimeSpan? Period2_EndTime { get; set; }
//    //    public bool IsClosed { get; set; }

//    //    public Schedule? Schedule { get; set; }

//    //    public string DayName => ((DayOfWeek)DayOfWeek).ToString();
//    //}

//    public class ScheduleException
//    {
//        public int ExceptionID { get; set; }
//        public int ScheduleID { get; set; }
//        public string ExceptionName { get; set; } = string.Empty;
//        public DateTime StartDateTime { get; set; }
//        public DateTime EndDateTime { get; set; }
//        public string ExceptionType { get; set; } = "Custom";
//        public string Status { get; set; } = "Closed";
//        public string? ClosedMessagePrompt { get; set; }
//        public string? ClosedMessageAudioFile { get; set; }
//        public string? RedirectToNumber { get; set; }
//        public string? RedirectToQueue { get; set; }
//        public bool IsRecurring { get; set; }
//        public string? RecurrencePattern { get; set; }
//        public DateTime? RecurrenceEndDate { get; set; }
//        public Guid? RecurrenceGroupID { get; set; }  // Add this line
//        public bool IsActive { get; set; } = true;
//        public bool ClearCall { get; set; } = true;
//        public DateTime CreatedDate { get; set; }
//        public DateTime ModifiedDate { get; set; }
//        public string? CreatedBy { get; set; }
//        public string? ModifiedBy { get; set; }

//        public Schedule? Schedule { get; set; }

//        public string Title => ExceptionName;
//        public string Start => StartDateTime.ToString("yyyy-MM-ddTHH:mm:ss");
//        public string End => EndDateTime.ToString("yyyy-MM-ddTHH:mm:ss");
//        public string Color => Status == "Open" ? "#28a745" : "#dc3545";
//    }

//    public class ScheduleGroup
//    {
//        public int GroupID { get; set; }
//        public string GroupName { get; set; } = string.Empty;
//        public string? Description { get; set; }
//        public bool IsActive { get; set; } = true;
//        public DateTime CreatedDate { get; set; }
//        public string? CreatedBy { get; set; }

//        public List<Schedule> Schedules { get; set; } = new();
//        public int ScheduleCount { get; set; }
//    }

//    public class UserGroupAccess
//    {
//        public int AccessID { get; set; }
//        public string Username { get; set; } = string.Empty;
//        public int GroupID { get; set; }
//        public string AccessLevel { get; set; } = "Read"; // Read, Edit, Admin
//        public DateTime GrantedDate { get; set; }
//        public string? GrantedBy { get; set; }

//        public ScheduleGroup? Group { get; set; }
//    }

//    public class AudioMessage
//    {
//        public int MessageID { get; set; }
//        public int TenantID { get; set; }
//        public string MessageName { get; set; } = string.Empty;
//        public string? MessageText { get; set; }
//        public string? AudioFilePath { get; set; }
//        public string MessageType { get; set; } = "Closed";
//        public bool IsActive { get; set; } = true;
//        public DateTime CreatedDate { get; set; }
//    }
//}

////namespace SchedulerWeb.Models
////{
////    public class Schedule
////    {
////        public int ScheduleID { get; set; }
////        public int TenantID { get; set; }
////        public string ScheduleName { get; set; } = string.Empty;
////        public string? Description { get; set; }
////        public string TimeZone { get; set; } = "W. Europe Standard Time";
////        public bool IsActive { get; set; } = true;
////        public DateTime CreatedDate { get; set; }
////        public DateTime ModifiedDate { get; set; }
////        public string? CreatedBy { get; set; }
////        public string? ModifiedBy { get; set; }

////        // Navigation properties
////        public Tenant? Tenant { get; set; }
////        public List<OpeningHours> OpeningHours { get; set; } = new();
////        public List<ScheduleException> Exceptions { get; set; } = new();
////        // Computed property for display
////        public string TenantName => Tenant?.TenantName ?? "Unknown";
////    }

////    public class Tenant
////    {
////        public int TenantID { get; set; }
////        public string TenantName { get; set; } = string.Empty;
////        public string? TenantCode { get; set; }
////        public bool IsActive { get; set; } = true;
////        public DateTime CreatedDate { get; set; }

////        public List<Schedule> Schedules { get; set; } = new();
////    }

////    public class OpeningHours
////    {
////        public int OpeningHoursID { get; set; }
////        public int ScheduleID { get; set; }
////        public int DayOfWeek { get; set; } // 0=Sunday, 1=Monday, etc.
////        public TimeSpan? Period1_StartTime { get; set; }
////        public TimeSpan? Period1_EndTime { get; set; }
////        public TimeSpan? Period2_StartTime { get; set; }
////        public TimeSpan? Period2_EndTime { get; set; }
////        public bool IsClosed { get; set; }

////        // Add these two properties
////        public string? ClosedMessagePrompt { get; set; }
////        public string? ClosedMessageAudioFile { get; set; }
////        public string? RedirectToNumber { get; set; }  // Add this line

////        public Schedule? Schedule { get; set; }

////        public string DayName => ((DayOfWeek)DayOfWeek).ToString();
////    }
////    //public class OpeningHours
////    //{
////    //    public int OpeningHoursID { get; set; }
////    //    public int ScheduleID { get; set; }
////    //    public int DayOfWeek { get; set; } // 0=Sunday, 1=Monday, etc.
////    //    public TimeSpan? Period1_StartTime { get; set; }
////    //    public TimeSpan? Period1_EndTime { get; set; }
////    //    public TimeSpan? Period2_StartTime { get; set; }
////    //    public TimeSpan? Period2_EndTime { get; set; }
////    //    public bool IsClosed { get; set; }

////    //    public Schedule? Schedule { get; set; }

////    //    public string DayName => ((DayOfWeek)DayOfWeek).ToString();
////    //}

////    public class ScheduleException
////    {
////        public int ExceptionID { get; set; }
////        public int ScheduleID { get; set; }
////        public string ExceptionName { get; set; } = string.Empty;
////        public DateTime StartDateTime { get; set; }
////        public DateTime EndDateTime { get; set; }
////        public string ExceptionType { get; set; } = "Custom";
////        public string Status { get; set; } = "Closed";
////        public string? ClosedMessagePrompt { get; set; }
////        public string? ClosedMessageAudioFile { get; set; }
////        public string? RedirectToNumber { get; set; }
////        public string? RedirectToQueue { get; set; }
////        public bool IsRecurring { get; set; }
////        public string? RecurrencePattern { get; set; }
////        public DateTime? RecurrenceEndDate { get; set; }
////        public Guid? RecurrenceGroupID { get; set; }  // Add this line
////        public bool IsActive { get; set; } = true;
////        public bool ClearCall { get; set; } = true;
////        public DateTime CreatedDate { get; set; }
////        public DateTime ModifiedDate { get; set; }
////        public string? CreatedBy { get; set; }
////        public string? ModifiedBy { get; set; }

////        public Schedule? Schedule { get; set; }

////        public string Title => ExceptionName;
////        public string Start => StartDateTime.ToString("yyyy-MM-ddTHH:mm:ss");
////        public string End => EndDateTime.ToString("yyyy-MM-ddTHH:mm:ss");
////        public string Color => Status == "Open" ? "#28a745" : "#dc3545";
////    }

////    public class ScheduleGroup
////    {
////        public int GroupID { get; set; }
////        public string GroupName { get; set; } = string.Empty;
////        public string? Description { get; set; }
////        public bool IsActive { get; set; } = true;
////        public DateTime CreatedDate { get; set; }
////        public string? CreatedBy { get; set; }

////        public List<Schedule> Schedules { get; set; } = new();
////        public int ScheduleCount { get; set; }
////    }

////    public class UserGroupAccess
////    {
////        public int AccessID { get; set; }
////        public string Username { get; set; } = string.Empty;
////        public int GroupID { get; set; }
////        public string AccessLevel { get; set; } = "Read"; // Read, Edit, Admin
////        public DateTime GrantedDate { get; set; }
////        public string? GrantedBy { get; set; }

////        public ScheduleGroup? Group { get; set; }
////    }

////    public class AudioMessage
////    {
////        public int MessageID { get; set; }
////        public int TenantID { get; set; }
////        public string MessageName { get; set; } = string.Empty;
////        public string? MessageText { get; set; }
////        public string? AudioFilePath { get; set; }
////        public string MessageType { get; set; } = "Closed";
////        public bool IsActive { get; set; } = true;
////        public DateTime CreatedDate { get; set; }
////    }
////}
