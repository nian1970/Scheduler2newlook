namespace SchedulerWeb.Models
{
    /// <summary>
    /// Application user with permission settings.
    /// PHASE 2 UPDATE: Added TenantID property and Tenant navigation
    /// </summary>
    public class AppUser
    {
        public int UserID { get; set; }
        public int TenantID { get; set; }  // ← NEW: User now belongs to a specific tenant
        public string Username { get; set; } = string.Empty;
        public string? DisplayName { get; set; }
        public string? Email { get; set; }
        public bool IsAdmin { get; set; }
        public bool IsActive { get; set; } = true;

        public DateTime CreatedDate { get; set; } = DateTime.Now;

        public int FailedLoginAttempts { get; set; } = 0;
        public DateTime? LockoutEnd { get; set; }
        public string? PinHash { get; set; }

        public DateTime? LastLoginDate { get; set; }

        // Navigation properties
        public Tenant? Tenant { get; set; }  // ← NEW: Direct tenant relationship
        public List<UserTenantAccess> TenantAccess { get; set; } = new();  // ← KEEP: Multi-tenant access

        // Computed properties for UI logic
        public bool CanSelectTenant => IsAdmin || TenantAccess.Count > 1;

        public int? DefaultTenantID => TenantAccess
            .FirstOrDefault(t => t.IsDefault)?.TenantID
            ?? TenantAccess.FirstOrDefault()?.TenantID;

        public string? DefaultTenantName => TenantAccess
            .FirstOrDefault(t => t.IsDefault)?.Tenant?.TenantName
            ?? TenantAccess.FirstOrDefault()?.Tenant?.TenantName;
    }

    /// <summary>
    /// User's access to a specific tenant
    /// </summary>
    public class UserTenantAccess
    {
        public int AccessID { get; set; }
        public int UserID { get; set; }
        public int TenantID { get; set; }
        public bool IsDefault { get; set; }
        public bool CanEdit { get; set; } = true;
        public DateTime GrantedDate { get; set; }
        public string? GrantedBy { get; set; }

        // Navigation
        public Tenant? Tenant { get; set; }
    }
}
