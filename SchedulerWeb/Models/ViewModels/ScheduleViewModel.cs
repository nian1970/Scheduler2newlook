namespace SchedulerWeb.Models.ViewModels
{
    public class ScheduleViewModel
    {
        public Schedule Schedule { get; set; } = new();
        public List<OpeningHours> WeeklyHours { get; set; } = new();
        public List<ScheduleException> UpcomingExceptions { get; set; } = new();
    }

    public class CalendarViewModel
    {
        public int ScheduleID { get; set; }
        public string ScheduleName { get; set; } = string.Empty;
        public List<CalendarEvent> Events { get; set; } = new();
    }

    public class CalendarEvent
    {
        public int Id { get; set; }
        public string Title { get; set; } = string.Empty;
        public string Start { get; set; } = string.Empty;
        public string End { get; set; } = string.Empty;
        public string Color { get; set; } = "#dc3545";
        public string Type { get; set; } = "Custom";
        public string? Description { get; set; }
        public bool AllDay { get; set; }
    }
    public class ExceptionFormModel
    {
        public int ExceptionID { get; set; }
        public int ScheduleID { get; set; }
        public string ExceptionName { get; set; } = string.Empty;
        public DateTime StartDateTime { get; set; }
        public DateTime EndDateTime { get; set; }
        public string ExceptionType { get; set; } = "Custom";
        public string Status { get; set; } = "Closed";
        public string? ClosedMessageAudioFile { get; set; }
        public string? RedirectToNumber { get; set; }
        public bool IsRecurring { get; set; }
        public bool ClearCall { get; set; } = true;
        public string? RecurrencePattern { get; set; }
        public DateTime? RecurrenceEndDate { get; set; }
        public bool IsAvalanche { get; set; } = false;
    }
}