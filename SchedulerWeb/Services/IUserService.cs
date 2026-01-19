using SchedulerWeb.Models;

namespace SchedulerWeb.Services
{
    public interface IUserService
    {
        Task<AppUser?> GetCurrentUserAsync();

        Task<bool> CanUserAccessTenantAsync(string username, int tenantId);
        Task<bool> CanUserEditTenantAsync(string username, int tenantId);

        Task<AppUser> GetOrCreateUserAsync(string username, string displayName);

        // ✅ Local auth
        Task<AppUser?> AuthenticateAsync(string username, string pin);

        // ✅ ADD THIS: Get user by username (for lockout check)
        Task<AppUser?> GetUserByUsernameAsync(string username);

        // ✅ ADD THIS: Update last login date
        Task UpdateLastLoginAsync(int userId);

        // Optional helper (useful for admin/seed tooling)
        Task SetPinAsync(int userId, string pin);
        // Add this method
        Task<List<AppUser>> GetAllUsersAsync();
        //Task<bool> UpdateUserPreferenceAsync(string username, string preferenceName, bool value);  // Add this line

  

            Task<AppUser?> GetUserByIdAsync(int userId);
            Task<int> CreateUserAsync(AppUser user);
            Task<bool> UpdateUserAsync(AppUser user);
            Task<bool> DeleteUserAsync(int userId);

  
    }
}