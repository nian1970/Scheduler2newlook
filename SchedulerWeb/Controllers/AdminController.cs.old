
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using SchedulerWeb.Data;
using SchedulerWeb.Models;
using SchedulerWeb.Models.ViewModels;

namespace SchedulerWeb.Controllers
{
    [Authorize(Roles = "Admin")]
    public class AdminController : Controller
    {
        private readonly SchedulerDbContext _db;
        private readonly IPasswordHasher<AppUser> _hasher;

        public AdminController(SchedulerDbContext db, IPasswordHasher<AppUser> hasher)
        {
            _db = db;
            _hasher = hasher;
        }

        // ----------------------------
        // USERS LIST
        // ----------------------------
        [HttpGet]
        public async Task<IActionResult> Users()
        {
            var users = await _db.AppUsers
                .AsNoTracking()
                 .Where(u => u.IsActive)
                .OrderBy(u => u.Username)
                .ToListAsync();

            var access = await _db.UserTenantAccess
                .AsNoTracking()
                .Include(a => a.Tenant)
                .ToListAsync();

            var list = users.Select(u =>
            {
                var userAccess = access.Where(a => a.UserID == u.UserID).ToList();
                var defaultTenant = userAccess.FirstOrDefault(a => a.IsDefault)?.Tenant?.TenantName
                                    ?? userAccess.FirstOrDefault()?.Tenant?.TenantName;

                return new AdminUserListItem
                {
                    UserID = u.UserID,
                    Username = u.Username,
                    DisplayName = u.DisplayName,
                    IsAdmin = u.IsAdmin,
                    IsActive = u.IsActive,
                    CreatedDate = u.CreatedDate,
                    LastLoginDate = u.LastLoginDate,
                    TenantCount = userAccess.Count,
                    DefaultTenantName = defaultTenant
                };
            }).ToList();

            return View(list);
        }

        // ----------------------------
        // CREATE USER (Admin-only)
        // ----------------------------
        [HttpGet]
        public async Task<IActionResult> CreateUser()
        {
            //var tenants = await _db.Tenants.OrderBy(t => t.TenantName).ToListAsync();
            var tenants = await _db.Tenants
                 .Where(t => t.TenantID > 0 || !_db.Tenants.Any(x => x.TenantID > 0 && x.IsActive))
                 .OrderBy(t => t.TenantName)
                 .ToListAsync();

            var vm = new CreateUserViewModel
            {
                Tenants = tenants.Select(t => new Microsoft.AspNetCore.Mvc.Rendering.SelectListItem
                {
                    Value = t.TenantID.ToString(),
                    Text = t.TenantName
                }).ToList()
            };

            return View(vm);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateUser(CreateUserViewModel vm)
        {
            // repopulate dropdown
            //var tenants = await _db.Tenants.OrderBy(t => t.TenantName).ToListAsync();
            var tenants = await _db.Tenants
                .Where(t => t.TenantID > 0 || !_db.Tenants.Any(x => x.TenantID > 0 && x.IsActive))
                .OrderBy(t => t.TenantName)
                .ToListAsync();

            vm.Tenants = tenants.Select(t => new Microsoft.AspNetCore.Mvc.Rendering.SelectListItem
            {
                Value = t.TenantID.ToString(),
                Text = t.TenantName
            }).ToList();

            if (!ModelState.IsValid)
                return View(vm);

            if (!tenants.Any(t => t.TenantID == vm.TenantId))
            {
                vm.ErrorMessage = "Please select a valid tenant.";
                return View(vm);
            }

            var username = (vm.Username ?? "").Trim();
            if (await _db.AppUsers.AnyAsync(u => u.Username == username))
            {
                vm.ErrorMessage = "Username already exists.";
                return View(vm);
            }

            var user = new AppUser
            {
                Username = username,
                TenantID = vm.TenantId,
                DisplayName = string.IsNullOrWhiteSpace(vm.DisplayName) ? username : vm.DisplayName.Trim(),
                Email = string.IsNullOrWhiteSpace(vm.Email) ? null : vm.Email.Trim(),
                IsAdmin = vm.IsAdmin,
                IsActive = vm.IsActive,
                CreatedDate = DateTime.Now
            };

            user.PinHash = _hasher.HashPassword(user, vm.Pin);

            _db.AppUsers.Add(user);
            await _db.SaveChangesAsync();

            _db.UserTenantAccess.Add(new UserTenantAccess
            {
                UserID = user.UserID,
                TenantID = vm.TenantId,
                IsDefault = true,
                CanEdit = vm.CanEdit,
                GrantedDate = DateTime.Now,
                GrantedBy = User.Identity?.Name ?? "Admin"
            });

            await _db.SaveChangesAsync();

            TempData["Success"] = $"User '{user.Username}' created.";
            return RedirectToAction(nameof(Users));
        }

        // ----------------------------
        // EDIT USER (details)
        // ----------------------------
        [HttpGet]
        public async Task<IActionResult> EditUser(int id)
        {
            var user = await _db.AppUsers
                .Include(u => u.TenantAccess)
                .ThenInclude(a => a.Tenant)
                .FirstOrDefaultAsync(u => u.UserID == id);

            if (user == null) return NotFound();

            //var allTenants = await _db.Tenants
            //    .AsNoTracking()
            //    .OrderBy(t => t.TenantName)
            //    .ToListAsync();
            var allTenants = await _db.Tenants
                 .AsNoTracking()
                 .Where(t => t.TenantID > 0 || !_db.Tenants.Any(x => x.TenantID > 0 && x.IsActive))
                 .OrderBy(t => t.TenantName)
                 .ToListAsync();

            var assignedTenantIds = user.TenantAccess.Select(a => a.TenantID).ToHashSet();

            var vm = new EditUserViewModel
            {
                UserID = user.UserID,
                Username = user.Username,
                DisplayName = user.DisplayName,
                Email = user.Email,
                IsAdmin = user.IsAdmin,
                IsActive = user.IsActive,
                CreatedDate = user.CreatedDate,
                LastLoginDate = user.LastLoginDate,

                TenantAccess = user.TenantAccess
                    .OrderByDescending(a => a.IsDefault)
                    .ThenBy(a => a.Tenant?.TenantName)
                    .Select(a => new UserTenantAccessItem
                    {
                        AccessID = a.AccessID,
                        TenantID = a.TenantID,
                        TenantName = a.Tenant?.TenantName ?? ("Tenant " + a.TenantID),
                        IsDefault = a.IsDefault,
                        CanEdit = a.CanEdit
                    }).ToList(),

                AvailableTenants = allTenants
                    .Where(t => !assignedTenantIds.Contains(t.TenantID))
                    .Select(t => new Microsoft.AspNetCore.Mvc.Rendering.SelectListItem
                    {
                        Value = t.TenantID.ToString(),
                        Text = t.TenantName
                    }).ToList()
            };

            return View(vm);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateUser(EditUserViewModel vm)
        {
            var user = await _db.AppUsers.FirstOrDefaultAsync(u => u.UserID == vm.UserID);
            if (user == null) return NotFound();

            user.DisplayName = string.IsNullOrWhiteSpace(vm.DisplayName) ? user.Username : vm.DisplayName.Trim();
            user.Email = string.IsNullOrWhiteSpace(vm.Email) ? null : vm.Email.Trim();
            user.IsAdmin = vm.IsAdmin;
            //user.IsActive = vm.IsActive;

            await _db.SaveChangesAsync();
            TempData["Success"] = "User updated.";
            return RedirectToAction(nameof(EditUser), new { id = vm.UserID });
        }


        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteUser(int id)
        {
            var user = await _db.AppUsers.FirstOrDefaultAsync(u => u.UserID == id);
            if (user == null) return NotFound();

            if (user.Username == User.Identity?.Name)
            {
                TempData["Error"] = "You cannot delete your own account.";
                return RedirectToAction(nameof(EditUser), new { id });
            }

            user.IsActive = false;
            await _db.SaveChangesAsync();

            TempData["Success"] = $"User '{user.Username}' has been deleted.";
            return RedirectToAction(nameof(Users));
        }


        // ----------------------------
        // TENANT ACCESS MANAGEMENT
        // ----------------------------
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> AddTenantAccess(int userId, int tenantId, bool canEdit, bool isDefault)
        {
            var user = await _db.AppUsers.FirstOrDefaultAsync(u => u.UserID == userId);
            if (user == null) return NotFound();

            var tenantExists = await _db.Tenants.AnyAsync(t => t.TenantID == tenantId);
            if (!tenantExists)
            {
                TempData["Error"] = "Invalid tenant.";
                return RedirectToAction(nameof(EditUser), new { id = userId });
            }

            var already = await _db.UserTenantAccess.AnyAsync(a => a.UserID == userId && a.TenantID == tenantId);
            if (already)
            {
                TempData["Error"] = "User already has access to this tenant.";
                return RedirectToAction(nameof(EditUser), new { id = userId });
            }

            // If user has no access yet, force default = true
            var hasAny = await _db.UserTenantAccess.AnyAsync(a => a.UserID == userId);
            if (!hasAny) isDefault = true;

            if (isDefault)
            {
                var others = await _db.UserTenantAccess.Where(a => a.UserID == userId).ToListAsync();
                foreach (var o in others) o.IsDefault = false;
            }

            _db.UserTenantAccess.Add(new UserTenantAccess
            {
                UserID = userId,
                TenantID = tenantId,
                IsDefault = isDefault,
                CanEdit = canEdit,
                GrantedDate = DateTime.Now,
                GrantedBy = User.Identity?.Name ?? "Admin"
            });

            await _db.SaveChangesAsync();

            TempData["Success"] = "Tenant access added.";
            return RedirectToAction(nameof(EditUser), new { id = userId });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateTenantAccess(int userId, int accessId, bool canEdit, bool isDefault)
        {
            var access = await _db.UserTenantAccess.FirstOrDefaultAsync(a => a.AccessID == accessId && a.UserID == userId);
            if (access == null) return NotFound();

            if (isDefault)
            {
                var others = await _db.UserTenantAccess.Where(a => a.UserID == userId && a.AccessID != accessId).ToListAsync();
                foreach (var o in others) o.IsDefault = false;
            }

            access.CanEdit = canEdit;
            access.IsDefault = isDefault;

            await _db.SaveChangesAsync();

            // Ensure at least one default if user has any access
            await EnsureDefaultTenantAsync(userId);

            TempData["Success"] = "Tenant access updated.";
            return RedirectToAction(nameof(EditUser), new { id = userId });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RemoveTenantAccess(int userId, int accessId)
        {
            var access = await _db.UserTenantAccess.FirstOrDefaultAsync(a => a.AccessID == accessId && a.UserID == userId);
            if (access == null) return NotFound();

            _db.UserTenantAccess.Remove(access);
            await _db.SaveChangesAsync();

            await EnsureDefaultTenantAsync(userId);

            TempData["Success"] = "Tenant access removed.";
            return RedirectToAction(nameof(EditUser), new { id = userId });
        }

        private async Task EnsureDefaultTenantAsync(int userId)
        {
            var list = await _db.UserTenantAccess.Where(a => a.UserID == userId).ToListAsync();
            if (list.Count == 0) return;

            if (!list.Any(a => a.IsDefault))
            {
                list[0].IsDefault = true;
                await _db.SaveChangesAsync();
            }
        }

        // ----------------------------
        // RESET PIN
        // ----------------------------
        [HttpGet]
        public async Task<IActionResult> ResetPin(int id)
        {
            var user = await _db.AppUsers.AsNoTracking().FirstOrDefaultAsync(u => u.UserID == id);
            if (user == null) return NotFound();

            return View(new ResetPinViewModel
            {
                UserID = user.UserID,
                Username = user.Username
            });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ResetPin(ResetPinViewModel vm)
        {
            if (!ModelState.IsValid)
                return View(vm);

            var user = await _db.AppUsers.FirstOrDefaultAsync(u => u.UserID == vm.UserID);
            if (user == null) return NotFound();

            user.PinHash = _hasher.HashPassword(user, vm.NewPin);
            await _db.SaveChangesAsync();

            TempData["Success"] = "PIN reset successfully.";
            return RedirectToAction(nameof(EditUser), new { id = vm.UserID });
        }
    }
}



//using Microsoft.AspNetCore.Authorization;
//using Microsoft.AspNetCore.Identity;
//using Microsoft.AspNetCore.Mvc;
//using Microsoft.EntityFrameworkCore;
//using SchedulerWeb.Data;
//using SchedulerWeb.Models;
//using SchedulerWeb.Models.ViewModels;

//namespace SchedulerWeb.Controllers
//{
//    [Authorize(Roles = "Admin")]
//    public class AdminController : Controller
//    {
//        private readonly SchedulerDbContext _db;
//        private readonly IPasswordHasher<AppUser> _hasher;

//        public AdminController(SchedulerDbContext db, IPasswordHasher<AppUser> hasher)
//        {
//            _db = db;
//            _hasher = hasher;
//        }

//        [HttpGet]
//        public async Task<IActionResult> CreateUser()
//        {
//            var tenants = await _db.Tenants
//                .OrderBy(t => t.TenantName)
//                .ToListAsync();

//            var vm = new CreateUserViewModel
//            {
//                Tenants = tenants.Select(t => new Microsoft.AspNetCore.Mvc.Rendering.SelectListItem
//                {
//                    Value = t.TenantID.ToString(),
//                    Text = t.TenantName
//                }).ToList()
//            };

//            return View(vm);
//        }

//        [HttpPost]
//        [ValidateAntiForgeryToken]
//        public async Task<IActionResult> CreateUser(CreateUserViewModel vm)
//        {
//            // repopulate dropdown
//            var tenants = await _db.Tenants
//                .OrderBy(t => t.TenantName)
//                .ToListAsync();

//            vm.Tenants = tenants.Select(t => new Microsoft.AspNetCore.Mvc.Rendering.SelectListItem
//            {
//                Value = t.TenantID.ToString(),
//                Text = t.TenantName
//            }).ToList();

//            if (!ModelState.IsValid)
//                return View(vm);

//            // tenant must exist
//            if (!tenants.Any(t => t.TenantID == vm.TenantId))
//            {
//                vm.ErrorMessage = "Please select a valid tenant.";
//                return View(vm);
//            }

//            var username = (vm.Username ?? "").Trim();

//            // prevent duplicates
//            var exists = await _db.AppUsers.AnyAsync(u => u.Username == username);
//            if (exists)
//            {
//                vm.ErrorMessage = "Username already exists.";
//                return View(vm);
//            }

//            var user = new AppUser
//            {
//                Username = username,
//                DisplayName = string.IsNullOrWhiteSpace(vm.DisplayName) ? username : vm.DisplayName.Trim(),
//                Email = string.IsNullOrWhiteSpace(vm.Email) ? null : vm.Email.Trim(),
//                IsAdmin = vm.IsAdmin,
//                IsActive = vm.IsActive,
//                LastLoginDate = null
//            };

//            // hash + store PIN
//            user.PinHash = _hasher.HashPassword(user, vm.Pin);

//            _db.AppUsers.Add(user);

//            // If your dbo.Users.CreatedDate is NOT NULL and has no default,
//            // set it as a "shadow property" even though AppUser doesn't define it.
//            _db.Entry(user).Property("CreatedDate").CurrentValue = DateTime.Now;

//            await _db.SaveChangesAsync();

//            // grant tenant access (default)
//            _db.UserTenantAccess.Add(new UserTenantAccess
//            {
//                UserID = user.UserID,
//                TenantID = vm.TenantId,
//                IsDefault = true,
//                CanEdit = vm.CanEdit,
//                GrantedDate = DateTime.Now,
//                GrantedBy = User.Identity?.Name ?? "Admin"
//            });

//            await _db.SaveChangesAsync();

//            TempData["Success"] = $"User '{user.Username}' created and granted access to tenant '{tenants.First(t => t.TenantID == vm.TenantId).TenantName}'.";
//            return RedirectToAction(nameof(CreateUser));
//        }
//    }
//}



//using Microsoft.AspNetCore.Authorization;
//using Microsoft.AspNetCore.Identity;
//using Microsoft.AspNetCore.Mvc;
//using SchedulerWeb.Data;
//using SchedulerWeb.Models;

//namespace SchedulerWeb.Controllers
//{
//    [Authorize(Roles = "Admin")]
//    public class AdminController : Controller
//    {
//        private readonly SchedulerDbContext _db;
//        private readonly IPasswordHasher<AppUser> _hasher;

//        public AdminController(SchedulerDbContext db, IPasswordHasher<AppUser> hasher)
//        {
//            _db = db;
//            _hasher = hasher;
//        }

//        // GET /Admin/SetPin?username=bob&pin=12345
//        [HttpGet]
//        public IActionResult SetPin(string username, string pin)
//        {
//            var user = _db.AppUsers.FirstOrDefault(u => u.Username == username);
//            if (user == null) return NotFound("User not found");

//            user.PinHash = _hasher.HashPassword(user, pin);
//            _db.SaveChanges();

//            return Content($"PIN updated for {username}");
//        }
//    }
//}
