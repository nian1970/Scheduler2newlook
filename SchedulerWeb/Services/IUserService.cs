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

        // Optional helper (useful for admin/seed tooling)
        Task SetPinAsync(int userId, string pin);
    }
}


//using SchedulerWeb.Models;

//namespace SchedulerWeb.Services
//{
//    public interface IUserService
//    {
//        // Used by ScheduleController
//        Task<AppUser?> GetCurrentUserAsync();
//        Task<bool> CanUserAccessTenantAsync(string username, int tenantId);
//        Task<bool> CanUserEditTenantAsync(string username, int tenantId);

//        // Used by earlier login flows (and still useful)
//        Task<AppUser> GetOrCreateUserAsync(string username, string displayName);

//        // ✅ New: local DB authentication (username + pin)
//        Task<AppUser?> AuthenticateAsync(string username, string pin);
//    }
//}
