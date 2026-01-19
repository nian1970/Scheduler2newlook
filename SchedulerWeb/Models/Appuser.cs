namespace SchedulerWeb.Models
{
    /// <summary>
    /// Application user with permission settings.
    /// ADD THIS CLASS to your existing Schedule.cs file (after the existing classes)
    /// OR create a new file: Models/AppUser.cs
    /// </summary>
    public class AppUser
    {
        public int UserID { get; set; }
        public string Username { get; set; } = string.Empty;
        public string? DisplayName { get; set; }
        public string? Email { get; set; }
        public bool IsAdmin { get; set; }
        public bool IsActive { get; set; } = true;

        public DateTime CreatedDate { get; set; } = DateTime.Now;
     
        public int FailedLoginAttempts { get; set; } = 0;
        public DateTime? LockoutEnd { get; set; }
        public string? PinHash { get; set; }

        //public bool ShowInactiveSchedules { get; set; } = true;  // Add this line


        public DateTime? LastLoginDate { get; set; }

        // Tenants this user can access
        public List<UserTenantAccess> TenantAccess { get; set; } = new();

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