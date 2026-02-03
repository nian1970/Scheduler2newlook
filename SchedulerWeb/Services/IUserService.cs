using SchedulerWeb.Models;

namespace SchedulerWeb.Services
{
    public interface IUserService
    {
        /// <summary>
        /// Get current user from HTTP context
        /// </summary>
        Task<AppUser?> GetCurrentUserAsync();

        /// <summary>
        /// PHASE 2 UPDATE: Added optional tenantId parameter
        /// Get user by username, optionally filtered by tenant
        /// </summary>
        Task<AppUser?> GetUserByUsernameAsync(string username, int? tenantId = null);

        /// <summary>
        /// PHASE 2 UPDATE: Added optional tenantId parameter
        /// Authenticate user with PIN, optionally within specific tenant context
        /// </summary>
        Task<AppUser?> AuthenticateAsync(string username, string pin, int? tenantId = null);

        /// <summary>
        /// Check if user can access a specific tenant
        /// </summary>
        Task<bool> CanUserAccessTenantAsync(int username, int tenantId);

        // Add these NEW signatures (UserID-based):
      
        Task<bool> CanUserEditTenantAsync(int userId, int tenantId);

        // KEEP these existing signatures (Username-based):
        Task<bool> CanUserAccessTenantAsync(string username, int tenantId);
        Task<bool> CanUserEditTenantAsync(string username, int tenantId);

  

           



            
            Task UpdateLastLoginAsync(int userId);
            
            
            
  




        /// </summary>
        Task<AppUser> GetOrCreateUserAsync(string username, string displayName);

        /// <summary>
        /// Update last login date for user
        /// </summary>
        

        /// <summary>
        /// Set user PIN/password
        /// </summary>
        Task SetPinAsync(int userId, string pin);

        /// <summary>
        /// Get all active users
        /// </summary>
        Task<List<AppUser>> GetAllUsersAsync();

        /// <summary>
        /// Get user by ID
        /// </summary>
        Task<AppUser?> GetUserByIdAsync(int userId);

        /// <summary>
        /// PHASE 2 NOTE: CreateUserAsync must include TenantID in implementation
        /// Create new user
        /// </summary>
        Task<int> CreateUserAsync(AppUser user);

        /// <summary>
        /// Update existing user
        /// </summary>
        Task<bool> UpdateUserAsync(AppUser user);

        /// <summary>
        /// Soft delete user
        /// </summary>
        Task<bool> DeleteUserAsync(int userId);

        // OPTIONAL PHASE 2 ADDITION:
        /// <summary>
        /// Get current user ID from claims (helper method)
        /// </summary>
        int? GetCurrentUserId();
    }
}




//using SchedulerWeb.Models;

//namespace SchedulerWeb.Services
//{
//    public interface IUserService
//    {
//        Task<AppUser?> GetCurrentUserAsync();

//        Task<bool> CanUserAccessTenantAsync(string username, int tenantId);
//        Task<bool> CanUserEditTenantAsync(string username, int tenantId);

//        Task<AppUser> GetOrCreateUserAsync(string username, string displayName);

//        // ✅ Local auth
//        Task<AppUser?> AuthenticateAsync(string username, string pin);

//        // ✅ ADD THIS: Get user by username (for lockout check)
//        Task<AppUser?> GetUserByUsernameAsync(string username);

//        // ✅ ADD THIS: Update last login date
//        Task UpdateLastLoginAsync(int userId);

//        // Optional helper (useful for admin/seed tooling)
//        Task SetPinAsync(int userId, string pin);
//        // Add this method
//        Task<List<AppUser>> GetAllUsersAsync();
//        //Task<bool> UpdateUserPreferenceAsync(string username, string preferenceName, bool value);  // Add this line



//            Task<AppUser?> GetUserByIdAsync(int userId);
//            Task<int> CreateUserAsync(AppUser user);
//            Task<bool> UpdateUserAsync(AppUser user);
//            Task<bool> DeleteUserAsync(int userId);


//    }
//}