namespace SchedulerWeb.Models
{
    public class AuditLog
    {
        public int AuditLogID { get; set; }
        public DateTime LogDate { get; set; } = DateTime.Now;
        public string Username { get; set; } = string.Empty;
        public string Action { get; set; } = string.Empty;
        public string? EntityType { get; set; }
        public int? EntityID { get; set; }
        public string? EntityName { get; set; }
        public int? TenantID { get; set; }
        public string? TenantName { get; set; }
        public string? Field { get; set; }
        public string? OldValue { get; set; }
        public string? NewValue { get; set; }
        public string? AdditionalInfo { get; set; }
    }
}