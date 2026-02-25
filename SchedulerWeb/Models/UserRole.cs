namespace SchedulerWeb.Models
{
    /// <summary>
    /// Defines the privilege level of an application user.
    /// Stored as int in the Users table (UserRole column).
    /// </summary>
    public enum UserRole
    {
        /// <summary>
        /// Break-glass account. Full access to everything.
        /// Hidden from all user lists except other Sysadmins.
        /// Single account: "Admin" (renamed conceptually to Sysadmin).
        /// </summary>
        Sysadmin = 0,

        /// <summary>
        /// IT department / platform manager.
        /// Can manage all tenants, create TenantAdmins and BasicUsers.
        /// Cannot create other ITAdmins (only Sysadmin can).
        /// Visible to other ITAdmins and Sysadmin.
        /// </summary>
        ITAdmin = 1,

        /// <summary>
        /// Tenant-scoped administrator.
        /// Can manage schedules and create BasicUsers within their own tenant only.
        /// Cannot access other tenants.
        /// Visible to ITAdmins, Sysadmin, and other TenantAdmins in same tenant.
        /// </summary>
        TenantAdmin = 2,

        /// <summary>
        /// Standard user.
        /// Can edit schedules and exceptions within assigned tenant and schedule groups.
        /// Cannot manage users.
        /// </summary>
        BasicUser = 3
    }

    /// <summary>
    /// Helper extensions for role checks
    /// </summary>
    public static class UserRoleExtensions
    {
        public static bool IsSysadmin(this UserRole role)    => role == UserRole.Sysadmin;
        public static bool IsITAdmin(this UserRole role)     => role == UserRole.ITAdmin;
        public static bool IsTenantAdmin(this UserRole role) => role == UserRole.TenantAdmin;
        public static bool IsBasicUser(this UserRole role)   => role == UserRole.BasicUser;

        /// <summary>Sysadmin or ITAdmin — can manage platform-wide</summary>
        public static bool IsGlobalAdmin(this UserRole role) =>
            role == UserRole.Sysadmin || role == UserRole.ITAdmin;

        /// <summary>Any level that can manage users</summary>
        public static bool CanManageUsers(this UserRole role) =>
            role == UserRole.Sysadmin || role == UserRole.ITAdmin || role == UserRole.TenantAdmin;

        public static string DisplayName(this UserRole role) => role switch
        {
            UserRole.Sysadmin    => "Sysadmin",
            UserRole.ITAdmin     => "IT Admin",
            UserRole.TenantAdmin => "Tenant Admin",
            UserRole.BasicUser   => "Användare",
            _                    => "Okänd"
        };

        public static string BadgeClass(this UserRole role) => role switch
        {
            UserRole.Sysadmin    => "bg-danger",
            UserRole.ITAdmin     => "bg-warning text-dark",
            UserRole.TenantAdmin => "bg-info text-dark",
            UserRole.BasicUser   => "bg-secondary",
            _                    => "bg-secondary"
        };
    }
}
