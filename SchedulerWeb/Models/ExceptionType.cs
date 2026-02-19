namespace SchedulerWeb.Models
{
    public class ExceptionType
    {
        public int ExceptionTypeID { get; set; }
        public int TenantID { get; set; }
        public string TypeName { get; set; } = string.Empty;
        public string? Description { get; set; }
        public bool IsActive { get; set; } = true;
        public bool IsSystem { get; set; } = false;  // ← ADD THIS
        public int SortOrder { get; set; } = 0;
        public DateTime CreatedDate { get; set; } = DateTime.Now;
        public string? CreatedBy { get; set; }
        public DateTime ModifiedDate { get; set; } = DateTime.Now;
        public string? ModifiedBy { get; set; }

        // Navigation properties
        public Tenant? Tenant { get; set; }
        public List<ScheduleException> ScheduleExceptions { get; set; } = new();

        // Display helper property
        public string DisplayName => IsActive ? TypeName : $"{TypeName} -Deleted-";
    }
}