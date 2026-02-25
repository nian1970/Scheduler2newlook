namespace SchedulerWeb.Models
{
    /// <summary>
    /// Application user with role-based privilege levels.
    /// </summary>
    public class AppUser
    {
        public int UserID { get; set; }
        public int TenantID { get; set; }
        public string Username { get; set; } = string.Empty;
        public string? DisplayName { get; set; }
        public string? Email { get; set; }

        /// <summary>
        /// Role-based privilege level. Replaces the old IsAdmin bool for access control.
        /// Default: BasicUser (3)
        /// </summary>
        public UserRole UserRole { get; set; } = UserRole.BasicUser;

        /// <summary>
        /// Kept for backward compatibility — derived from UserRole.
        /// Use UserRole for all new access control logic.
        /// </summary>
        public bool IsAdmin => UserRole == UserRole.Sysadmin || UserRole == UserRole.ITAdmin;

        public bool IsActive { get; set; } = true;
        public DateTime CreatedDate { get; set; } = DateTime.Now;
        public int FailedLoginAttempts { get; set; } = 0;
        public DateTime? LockoutEnd { get; set; }
        public string? PinHash { get; set; }
        public DateTime? LastLoginDate { get; set; }

        // Navigation properties
        public Tenant? Tenant { get; set; }
        public List<UserTenantAccess> TenantAccess { get; set; } = new();

        // Computed helpers
        public bool CanSelectTenant => UserRole.IsGlobalAdmin() || TenantAccess.Count > 1;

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
