
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SchedulerWeb.Data;
using SchedulerWeb.Models;

namespace SchedulerWeb.Services
{
    public class UserService : IUserService
    {
        private readonly SchedulerDbContext _db;
        private readonly IHttpContextAccessor _http;
        private readonly IPasswordHasher<AppUser> _hasher;

        public UserService(
            SchedulerDbContext db,
            IHttpContextAccessor http,
            IPasswordHasher<AppUser> hasher)
        {
            _db = db;
            _http = http;
            _hasher = hasher;
        }

        public async Task<AppUser?> GetCurrentUserAsync()
        {
            var username = _http.HttpContext?.User?.Identity?.Name;
            if (string.IsNullOrWhiteSpace(username))
                return null;

            return await _db.AppUsers
                .Include(u => u.TenantAccess)
                .ThenInclude(a => a.Tenant)
                .FirstOrDefaultAsync(u => u.Username == username && u.IsActive);
        }

        public async Task<bool> CanUserAccessTenantAsync(string username, int tenantId)
        {
            if (string.IsNullOrWhiteSpace(username))
                return false;

            var user = await _db.AppUsers
                .AsNoTracking()
                .FirstOrDefaultAsync(u => u.Username == username && u.IsActive);

            if (user == null) return false;
            if (user.IsAdmin) return true;

            return await _db.UserTenantAccess
                .AsNoTracking()
                .AnyAsync(a => a.UserID == user.UserID && a.TenantID == tenantId);
        }

        public async Task<bool> CanUserEditTenantAsync(string username, int tenantId)
        {
            if (string.IsNullOrWhiteSpace(username))
                return false;

            var user = await _db.AppUsers
                .AsNoTracking()
                .FirstOrDefaultAsync(u => u.Username == username && u.IsActive);

            if (user == null) return false;
            if (user.IsAdmin) return true;

            return await _db.UserTenantAccess
                .AsNoTracking()
                .AnyAsync(a => a.UserID == user.UserID && a.TenantID == tenantId && a.CanEdit);
        }

        public async Task<AppUser> GetOrCreateUserAsync(string username, string displayName)
        {
            username = (username ?? "").Trim();
            displayName = (displayName ?? "").Trim();

            var existing = await _db.AppUsers.FirstOrDefaultAsync(u => u.Username == username);
            if (existing != null)
            {
                if (string.IsNullOrWhiteSpace(existing.DisplayName) && !string.IsNullOrWhiteSpace(displayName))
                {
                    existing.DisplayName = displayName;
                    await _db.SaveChangesAsync();
                }
                return existing;
            }

            var newUser = new AppUser
            {
                Username = username,
                DisplayName = string.IsNullOrWhiteSpace(displayName) ? username : displayName,
                IsAdmin = false,
                IsActive = true
            };

            _db.AppUsers.Add(newUser);
            await _db.SaveChangesAsync();
            return newUser;
        }

        public async Task<AppUser?> AuthenticateAsync(string username, string pin)
        {
            username = (username ?? "").Trim();
            pin = (pin ?? "").Trim();

            if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(pin))
                return null;

            var user = await _db.AppUsers.FirstOrDefaultAsync(u => u.Username == username && u.IsActive);
            if (user == null)
                return null;

            if (string.IsNullOrWhiteSpace(user.PinHash))
                return null; // no PIN set => can't login

            var verify = _hasher.VerifyHashedPassword(user, user.PinHash, pin);
            if (verify == PasswordVerificationResult.Failed)
                return null;

            if (verify == PasswordVerificationResult.SuccessRehashNeeded)
            {
                user.PinHash = _hasher.HashPassword(user, pin);
                await _db.SaveChangesAsync();
            }

            return user;
        }

        public async Task SetPinAsync(int userId, string pin)
        {
            pin = (pin ?? "").Trim();
            if (string.IsNullOrWhiteSpace(pin))
                throw new ArgumentException("PIN cannot be empty.", nameof(pin));

            var user = await _db.AppUsers.FirstOrDefaultAsync(u => u.UserID == userId);
            if (user == null)
                throw new InvalidOperationException("User not found.");

            user.PinHash = _hasher.HashPassword(user, pin);
            await _db.SaveChangesAsync();
        }
    }
}




//using Microsoft.AspNetCore.Http;
//using Microsoft.AspNetCore.Identity;
//using Microsoft.EntityFrameworkCore;
//using SchedulerWeb.Data;
//using SchedulerWeb.Models;

//namespace SchedulerWeb.Services
//{
//    public class UserService : IUserService
//    {
//        private readonly SchedulerDbContext _db;
//        private readonly IHttpContextAccessor _http;
//        private readonly IPasswordHasher<AppUser> _hasher;

//        public UserService(
//            SchedulerDbContext db,
//            IHttpContextAccessor http,
//            IPasswordHasher<AppUser> hasher)
//        {
//            _db = db;
//            _http = http;
//            _hasher = hasher;
//        }

//        public async Task<AppUser?> GetCurrentUserAsync()
//        {
//            var username = _http.HttpContext?.User?.Identity?.Name;
//            if (string.IsNullOrWhiteSpace(username))
//                return null;

//            return await _db.Set<AppUser>()
//                .Include(u => u.TenantAccess)
//                .ThenInclude(ta => ta.Tenant)
//                .FirstOrDefaultAsync(u => u.Username == username && u.IsActive);
//        }

//        public async Task<bool> CanUserAccessTenantAsync(string username, int tenantId)
//        {
//            if (string.IsNullOrWhiteSpace(username))
//                return false;

//            var user = await _db.Set<AppUser>()
//                .Include(u => u.TenantAccess)
//                .FirstOrDefaultAsync(u => u.Username == username && u.IsActive);

//            if (user == null) return false;
//            if (user.IsAdmin) return true;

//            return user.TenantAccess.Any(a => a.TenantID == tenantId);
//        }

//        public async Task<bool> CanUserEditTenantAsync(string username, int tenantId)
//        {
//            if (string.IsNullOrWhiteSpace(username))
//                return false;

//            var user = await _db.Set<AppUser>()
//                .Include(u => u.TenantAccess)
//                .FirstOrDefaultAsync(u => u.Username == username && u.IsActive);

//            if (user == null) return false;
//            if (user.IsAdmin) return true;

//            return user.TenantAccess.Any(a => a.TenantID == tenantId && a.CanEdit);
//        }

//        public async Task<AppUser> GetOrCreateUserAsync(string username, string displayName)
//        {
//            username = (username ?? "").Trim();
//            displayName = (displayName ?? "").Trim();

//            var user = await _db.Set<AppUser>()
//                .FirstOrDefaultAsync(u => u.Username == username);

//            if (user != null)
//            {
//                if (string.IsNullOrWhiteSpace(user.DisplayName) && !string.IsNullOrWhiteSpace(displayName))
//                {
//                    user.DisplayName = displayName;
//                    await _db.SaveChangesAsync();
//                }
//                return user;
//            }

//            // NOTE:
//            // DefaultTenantID is computed from TenantAccess in your model, so we DO NOT set it.
//            // Also: we do NOT grant tenant access automatically here (you said you want control).

//            var newUser = new AppUser
//            {
//                Username = username,
//                DisplayName = string.IsNullOrWhiteSpace(displayName) ? username : displayName,
//                IsAdmin = false,
//                IsActive = true,
//                LastLoginDate = null,
//                PinHash = null
//            };

//            _db.Add(newUser);
//            await _db.SaveChangesAsync();
//            return newUser;
//        }

//        // ✅ Local DB auth using hashed PIN stored in AppUser.PinHash
//        public async Task<AppUser?> AuthenticateAsync(string username, string pin)
//        {
//            username = (username ?? "").Trim();
//            pin = (pin ?? "").Trim();

//            if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(pin))
//                return null;

//            var user = await _db.Set<AppUser>()
//                .FirstOrDefaultAsync(u => u.Username == username && u.IsActive);

//            if (user == null)
//                return null;

//            if (string.IsNullOrWhiteSpace(user.PinHash))
//                return null; // user exists but no PIN set

//            var verify = _hasher.VerifyHashedPassword(user, user.PinHash, pin);
//            if (verify == PasswordVerificationResult.Failed)
//                return null;

//            // Optional: upgrade hash automatically
//            if (verify == PasswordVerificationResult.SuccessRehashNeeded)
//            {
//                user.PinHash = _hasher.HashPassword(user, pin);
//            }

//            user.LastLoginDate = DateTime.Now;
//            await _db.SaveChangesAsync();

//            return user;
//        }

//        // Optional helper if you want to set/change a user's PIN later (admin UI etc.)
//        public async Task<bool> SetPinAsync(string username, string newPin)
//        {
//            username = (username ?? "").Trim();
//            newPin = (newPin ?? "").Trim();
//            if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(newPin))
//                return false;

//            var user = await _db.Set<AppUser>()
//                .FirstOrDefaultAsync(u => u.Username == username);

//            if (user == null) return false;

//            user.PinHash = _hasher.HashPassword(user, newPin);
//            await _db.SaveChangesAsync();
//            return true;
//        }
//    }
//}



//using Microsoft.AspNetCore.Http;
//using Microsoft.AspNetCore.Identity;
//using Microsoft.EntityFrameworkCore;
//using SchedulerWeb.Data;
//using SchedulerWeb.Models;

//namespace SchedulerWeb.Services
//{
//    public class UserService : IUserService
//    {
//        private readonly SchedulerDbContext _db;
//        private readonly IHttpContextAccessor _http;
//        private readonly IPasswordHasher<AppUser> _hasher;

//        public UserService(
//            SchedulerDbContext db,
//            IHttpContextAccessor http,
//            IPasswordHasher<AppUser> hasher)
//        {
//            _db = db;
//            _http = http;
//            _hasher = hasher;
//        }

//        public async Task<AppUser?> GetCurrentUserAsync()
//        {
//            var username = _http.HttpContext?.User?.Identity?.Name;
//            if (string.IsNullOrWhiteSpace(username))
//                return null;

//            return await _db.Set<AppUser>()
//                .Include(u => u.TenantAccess)
//                .ThenInclude(ta => ta.Tenant)
//                .FirstOrDefaultAsync(u => u.Username == username);
//        }

//        public async Task<bool> CanUserAccessTenantAsync(string username, int tenantId)
//        {
//            if (string.IsNullOrWhiteSpace(username))
//                return false;

//            var user = await _db.Set<AppUser>()
//                .Include(u => u.TenantAccess)
//                .FirstOrDefaultAsync(u => u.Username == username);

//            if (user == null) return false;
//            if (user.IsAdmin) return true;

//            return user.TenantAccess != null && user.TenantAccess.Any(a => a.TenantID == tenantId);
//        }

//        public async Task<bool> CanUserEditTenantAsync(string username, int tenantId)
//        {
//            if (string.IsNullOrWhiteSpace(username))
//                return false;

//            var user = await _db.Set<AppUser>()
//                .Include(u => u.TenantAccess)
//                .FirstOrDefaultAsync(u => u.Username == username);

//            if (user == null) return false;
//            if (user.IsAdmin) return true;

//            return user.TenantAccess != null && user.TenantAccess.Any(a => a.TenantID == tenantId && a.CanEdit);
//        }

//        public async Task<AppUser> GetOrCreateUserAsync(string username, string displayName)
//        {
//            username = (username ?? "").Trim();
//            displayName = (displayName ?? "").Trim();

//            var user = await _db.Set<AppUser>().FirstOrDefaultAsync(u => u.Username == username);
//            if (user != null)
//            {
//                if (string.IsNullOrWhiteSpace(user.DisplayName) && !string.IsNullOrWhiteSpace(displayName))
//                {
//                    user.DisplayName = displayName;
//                    await _db.SaveChangesAsync();
//                }
//                return user;
//            }

//            var newUser = new AppUser
//            {
//                Username = username,
//                DisplayName = string.IsNullOrWhiteSpace(displayName) ? username : displayName,
//                IsAdmin = false
//                // ❌ Do NOT set DefaultTenantID here if it's read-only
//            };

//            _db.Add(newUser);
//            await _db.SaveChangesAsync();
//            return newUser;
//        }

//        public async Task<AppUser?> AuthenticateAsync(string username, string pin)
//        {
//            username = (username ?? "").Trim();
//            pin = (pin ?? "").Trim();

//            if (string.IsNullOrWhiteSpace(username) || string.IsNullOrWhiteSpace(pin))
//                return null;

//            var user = await _db.Set<AppUser>().FirstOrDefaultAsync(u => u.Username == username);
//            if (user == null)
//                return null;

//            // Supported property names: PinHash, PINHash, PasswordHash, HashedPin
//            var (hashProp, hashValue) = TryGetStringProperty(user, "PinHash", "PINHash", "PasswordHash", "HashedPin");

//            if (!string.IsNullOrWhiteSpace(hashProp) && !string.IsNullOrWhiteSpace(hashValue))
//            {
//                var verify = _hasher.VerifyHashedPassword(user, hashValue, pin);
//                if (verify == PasswordVerificationResult.Failed)
//                    return null;

//                if (verify == PasswordVerificationResult.SuccessRehashNeeded)
//                {
//                    var newHash = _hasher.HashPassword(user, pin);
//                    TrySetStringProperty(user, hashProp, newHash);
//                    await _db.SaveChangesAsync();
//                }

//                return user;
//            }

//            // Fallback: plain Pin or PIN (not recommended long-term)
//            var (_, plainPin) = TryGetStringProperty(user, "Pin", "PIN");
//            if (!string.IsNullOrWhiteSpace(plainPin))
//            {
//                if (plainPin != pin)
//                    return null;

//                return user;
//            }

//            return null;
//        }

//        private static (string propName, string? value) TryGetStringProperty(object obj, params string[] names)
//        {
//            var t = obj.GetType();
//            foreach (var name in names)
//            {
//                var p = t.GetProperty(name);
//                if (p != null && p.PropertyType == typeof(string))
//                {
//                    return (name, p.GetValue(obj) as string);
//                }
//            }

//            // ✅ Must return a tuple, not "return;"
//            return ("", null);
//        }

//        private static bool TrySetStringProperty(object obj, string propName, string value)
//        {
//            var t = obj.GetType();
//            var p = t.GetProperty(propName);
//            if (p == null) return false;
//            if (!p.CanWrite) return false;
//            if (p.PropertyType != typeof(string)) return false;

//            p.SetValue(obj, value);
//            return true;
//        }
//    }
//}
