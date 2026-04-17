using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SchedulerWeb.Data;
using SchedulerWeb.Models;
using SchedulerWeb.Models.ViewModels;

namespace SchedulerWeb.Controllers
{
    /// <summary>
    /// Accessible to TenantAdmin and above. Individual actions restrict further where needed.
    /// </summary>
    [Authorize(Policy = "TenantAdmin")]
    public class AdminController : Controller
    {
        private readonly SchedulerDbContext _db;
        private readonly IPasswordHasher<AppUser> _hasher;
        private readonly IConfiguration _config;
        private readonly ILogger<AdminController> _logger;
        private readonly SystemSettings _settings;

        public AdminController(
            SchedulerDbContext db,
            IPasswordHasher<AppUser> hasher,
            IConfiguration config,
            ILogger<AdminController> logger,
            IOptions<SystemSettings> systemSettings)
        {
            _db = db;
            _hasher = hasher;
            _config = config;
            _logger = logger;
            _settings = systemSettings.Value;
        }

        // ── Helper: get the current user's role from claims ───────────────────
        private UserRole CurrentUserRole =>
            Enum.TryParse<UserRole>(
                User.FindFirst("UserRole")?.Value ?? "3", out var r) ? r : UserRole.BasicUser;

        private int CurrentUserTenantId =>
            int.TryParse(User.FindFirst("SelectedTenantID")?.Value, out var t) ? t : 0;

        private string CurrentUsername => User.Identity?.Name ?? "";

        // ── Helper: build the list of roles the current user can assign ───────
        private List<SelectListItem> GetAssignableRoles(UserRole editorRole)
        {
            // Sysadmin can assign any role
            // ITAdmin can assign TenantAdmin and BasicUser
            // TenantAdmin can only assign BasicUser (and TenantAdmin peers)
            var allowed = editorRole switch
            {
                UserRole.Sysadmin => new[] { UserRole.Sysadmin, UserRole.ITAdmin, UserRole.TenantAdmin, UserRole.BasicUser },
                UserRole.ITAdmin => new[] { UserRole.TenantAdmin, UserRole.BasicUser },
                UserRole.TenantAdmin => new[] { UserRole.TenantAdmin, UserRole.BasicUser },
                _ => Array.Empty<UserRole>()
            };

            return allowed.Select(r => new SelectListItem
            {
                Value = ((int)r).ToString(),
                Text = r.DisplayName()
            }).ToList();
        }

        // ── Helper: can the current user see/edit the target user? ─────────────
        private bool CanSeeUser(AppUser target)
        {
            var myRole = CurrentUserRole;
            var myTenantId = CurrentUserTenantId;

            return myRole switch
            {
                // Sysadmin sees everyone
                UserRole.Sysadmin => true,

                // ITAdmin sees everyone except Sysadmins
                UserRole.ITAdmin => target.UserRole != UserRole.Sysadmin,

                // TenantAdmin sees only users in their own tenant (no ITAdmins, no Sysadmins)
                UserRole.TenantAdmin =>
                    target.UserRole != UserRole.Sysadmin &&
                    target.UserRole != UserRole.ITAdmin &&
                    target.TenantID == myTenantId,

                _ => false
            };
        }

        // ─────────────────────────────────────────────────────────────────────
        // USERS LIST
        // ─────────────────────────────────────────────────────────────────────
        [HttpGet]
        public async Task<IActionResult> Users()
        {
            var myRole = CurrentUserRole;
            var myTenantId = CurrentUserTenantId;

            var query = _db.AppUsers
                .AsNoTracking();
                //.Where(u => u.IsActive);

            // Filter by what the current user is allowed to see
            query = myRole switch
            {
                UserRole.Sysadmin => query,
                UserRole.ITAdmin => query.Where(u => u.UserRole != UserRole.Sysadmin),
                UserRole.TenantAdmin => query.Where(u =>
                    u.TenantID == myTenantId &&
                    u.UserRole != UserRole.Sysadmin &&
                    u.UserRole != UserRole.ITAdmin),
                _ => query.Where(u => false) // BasicUser can't reach this page anyway
            };

            var users = await query.OrderBy(u => u.UserRole).ThenBy(u => u.Username).ToListAsync();

            var access = await _db.UserTenantAccess
                .AsNoTracking()
                .Include(a => a.Tenant)
                .ToListAsync();

            var list = users.Select(u =>
            {
                var userAccess = access.Where(a => a.UserID == u.UserID).ToList();
                return new AdminUserListItem
                {
                    UserID = u.UserID,
                    Username = u.Username,
                    DisplayName = u.DisplayName,
                    UserRole = u.UserRole,
                    IsActive = u.IsActive,
                    CreatedDate = u.CreatedDate,
                    LastLoginDate = u.LastLoginDate,
                    TenantCount = userAccess.Count,
                    DefaultTenantName = userAccess.FirstOrDefault(a => a.IsDefault)?.Tenant?.TenantName
                                        ?? userAccess.FirstOrDefault()?.Tenant?.TenantName
                };
            }).ToList();

            return View(list);
        }

        // ─────────────────────────────────────────────────────────────────────
        // CREATE USER
        // ─────────────────────────────────────────────────────────────────────
        [HttpGet]
        public async Task<IActionResult> CreateUser()
        {
            if (!_settings.LocalUserCreation)
                return NotFound();

            var myRole = CurrentUserRole;
            var myTenantId = CurrentUserTenantId;

            var tenants = await GetVisibleTenantsAsync(myRole, myTenantId);

            var vm = new CreateUserViewModel
            {
                Tenants = tenants.Select(t => new SelectListItem
                {
                    Value = t.TenantID.ToString(),
                    Text = t.TenantName
                }).ToList()
            };

            ViewBag.AssignableRoles = GetAssignableRoles(myRole);
            return View(vm);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateUser(CreateUserViewModel vm)
        {
            if (!_settings.LocalUserCreation)
                return NotFound();

            var myRole = CurrentUserRole;
            var myTenantId = CurrentUserTenantId;

            var tenants = await GetVisibleTenantsAsync(myRole, myTenantId);
            vm.Tenants = tenants.Select(t => new SelectListItem
            {
                Value = t.TenantID.ToString(),
                Text = t.TenantName
            }).ToList();
            ViewBag.AssignableRoles = GetAssignableRoles(myRole);

            if (!ModelState.IsValid)
                return View(vm);

            if (!tenants.Any(t => t.TenantID == vm.TenantId))
            {
                vm.ErrorMessage = "Please select a valid tenant.";
                return View(vm);
            }

            // TenantAdmin is locked to their own tenant
            if (myRole == UserRole.TenantAdmin && vm.TenantId != myTenantId)
            {
                vm.ErrorMessage = "Du kan bara skapa användare i din egen tenant.";
                return View(vm);
            }

            var username = (vm.Username ?? "").Trim();
            if (await _db.AppUsers.AnyAsync(u => u.Username == username))
            {
                vm.ErrorMessage = "Username already exists.";
                return View(vm);
            }

            // Validate that the chosen role is assignable by this user
            var assignableRoles = GetAssignableRoles(myRole);
            if (!assignableRoles.Any(r => r.Value == ((int)vm.UserRole).ToString()))
            {
                vm.ErrorMessage = "Du har inte behörighet att tilldela den rollen.";
                return View(vm);
            }

            var user = new AppUser
            {
                Username = username,
                TenantID = vm.TenantId,
                DisplayName = string.IsNullOrWhiteSpace(vm.DisplayName) ? username : vm.DisplayName.Trim(),
                Email = string.IsNullOrWhiteSpace(vm.Email) ? null : vm.Email.Trim(),
                UserRole = vm.UserRole,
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
                GrantedBy = CurrentUsername
            });

            await _db.SaveChangesAsync();

            _logger.LogInformation("User '{Username}' (Role={Role}) created by {CreatedBy}",
                user.Username, user.UserRole, CurrentUsername);

            TempData["Success"] = $"Användaren '{user.Username}' skapades.";
            return RedirectToAction(nameof(Users));
        }

        // ─────────────────────────────────────────────────────────────────────
        // IMPORT CC USER
        // ─────────────────────────────────────────────────────────────────────
        [HttpGet]
        public async Task<IActionResult> ImportCcUser(int? tenantId)
        {
            var myRole = CurrentUserRole;
            var myTenantId = CurrentUserTenantId;

            var allTenants = await GetVisibleTenantsAsync(myRole, myTenantId);

            if (!tenantId.HasValue)
                tenantId = HttpContext.Session.GetInt32("SelectedTenantID");
            if (!tenantId.HasValue && allTenants.Any())
                tenantId = allTenants.First().TenantID;

            // TenantAdmin is locked to their own tenant
            if (myRole == UserRole.TenantAdmin)
                tenantId = myTenantId;

            var vm = new ImportCcUserViewModel
            {
                TenantId = tenantId ?? 0,
                Tenants = BuildTenantSelectList(allTenants, tenantId),
                TenantName = allTenants.FirstOrDefault(t => t.TenantID == tenantId)?.TenantName ?? ""
            };

            if (tenantId.HasValue && tenantId.Value != 0)
            {
                vm.CcUsers = await FetchCcUsersAsync(tenantId.Value);
                if (!vm.CcUsers.Any())
                    vm.InfoMessage = $"Inga aktiva användare hittades i nextccdb för vald tenant.";
                else
                    vm.InfoMessage = $"Debug: {vm.CcUsers.Count} användare hämtades.";
            }

            ViewBag.AssignableRoles = GetAssignableRoles(myRole);
            return View(vm);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]

        [ActionName("ImportCcUser")]
        public IActionResult ImportCcUserSwitchTenant(int tenantId)
        {
            return RedirectToAction(nameof(ImportCcUser), new { tenantId });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SaveImportedCcUser(ImportCcUserViewModel vm)
        {
            var myRole = CurrentUserRole;
            var myTenantId = CurrentUserTenantId;

            // TenantAdmin locked to own tenant
            if (myRole == UserRole.TenantAdmin)
                vm.TenantId = myTenantId;

            var allTenants = await GetVisibleTenantsAsync(myRole, myTenantId);
            vm.Tenants = BuildTenantSelectList(allTenants, vm.TenantId);
            vm.TenantName = allTenants.FirstOrDefault(t => t.TenantID == vm.TenantId)?.TenantName ?? "";
            vm.CcUsers = await FetchCcUsersAsync(vm.TenantId);
            ViewBag.AssignableRoles = GetAssignableRoles(myRole);

            if (string.IsNullOrWhiteSpace(vm.SelectedLogonId))
            {
                vm.ErrorMessage = "Välj en användare ur listan.";
                return View(nameof(ImportCcUser), vm);
            }

            var ccUser = vm.CcUsers.FirstOrDefault(u =>
                string.Equals(u.LogonId, vm.SelectedLogonId, StringComparison.OrdinalIgnoreCase));

            if (ccUser == null)
            {
                vm.ErrorMessage = "Vald användare hittades inte. Försök igen.";
                return View(nameof(ImportCcUser), vm);
            }

            var username = ccUser.LogonId.Trim();
            var displayName = string.IsNullOrWhiteSpace(ccUser.DisplayName) ? username : ccUser.DisplayName;

            if (await _db.AppUsers.AnyAsync(u => u.Username == username))
            {
                vm.ErrorMessage = $"Användaren '{username}' finns redan i systemet.";
                return View(nameof(ImportCcUser), vm);
            }

            var generatedPin = Random.Shared.Next(100000, 999999).ToString();

            var newUser = new AppUser
            {
                Username = username,
                TenantID = vm.TenantId,
                DisplayName = displayName,
                UserRole = vm.UserRole,
                IsActive = true,
                CreatedDate = DateTime.Now
            };

            // Only hash a PIN if local authentication is enabled
            if (_settings.LocalUserCreation)
                newUser.PinHash = _hasher.HashPassword(newUser, generatedPin);

            _db.AppUsers.Add(newUser);
            await _db.SaveChangesAsync();

            if (vm.IsDefault)
            {
                var existing = await _db.UserTenantAccess
                    .Where(a => a.UserID == newUser.UserID).ToListAsync();
                foreach (var a in existing) a.IsDefault = false;
            }

            _db.UserTenantAccess.Add(new UserTenantAccess
            {
                UserID = newUser.UserID,
                TenantID = vm.TenantId,
                IsDefault = vm.IsDefault,
                CanEdit = vm.CanEdit,
                GrantedDate = DateTime.Now,
                GrantedBy = CurrentUsername
            });

            await _db.SaveChangesAsync();

            _logger.LogInformation("CC import: '{LogonId}' -> '{Username}' (Role={Role}) by {Admin}",
                vm.SelectedLogonId, username, newUser.UserRole, CurrentUsername);

            TempData["Success"] = _settings.LocalUserCreation
               ? $"Användaren '{username}' ({displayName}) importerades. Temporär PIN: {generatedPin}"
               : $"Användaren '{username}' ({displayName}) importerades.";
            return RedirectToAction(nameof(Users));
        }

        // ─────────────────────────────────────────────────────────────────────
        // EDIT USER
        // ─────────────────────────────────────────────────────────────────────
        [HttpGet]
        public async Task<IActionResult> EditUser(int id)
        {
            var myRole = CurrentUserRole;
            var myTenantId = CurrentUserTenantId;

            var user = await _db.AppUsers
                .Include(u => u.TenantAccess)
                .ThenInclude(a => a.Tenant)
                .FirstOrDefaultAsync(u => u.UserID == id);

            if (user == null) return NotFound();

            // Access check
            if (!CanSeeUser(user))
            {
                TempData["Error"] = "Du har inte behörighet att redigera den användaren.";
                return RedirectToAction(nameof(Users));
            }

            var allTenants = await GetVisibleTenantsAsync(myRole, myTenantId);
            var assignedTenantIds = user.TenantAccess.Select(a => a.TenantID).ToHashSet();

            var vm = new EditUserViewModel
            {
                UserID = user.UserID,
                Username = user.Username,
                DisplayName = user.DisplayName,
                Email = user.Email,
                UserRole = user.UserRole,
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
                        TenantName = a.Tenant?.TenantName ?? $"Tenant {a.TenantID}",
                        IsDefault = a.IsDefault,
                        CanEdit = a.CanEdit
                    }).ToList(),

                AvailableTenants = allTenants
                    .Where(t => !assignedTenantIds.Contains(t.TenantID))
                    .Select(t => new SelectListItem
                    {
                        Value = t.TenantID.ToString(),
                        Text = t.TenantName
                    }).ToList(),

                AssignableRoles = GetAssignableRoles(myRole)
            };

            return View(vm);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateUser(EditUserViewModel vm)
        {
            var myRole = CurrentUserRole;

            var user = await _db.AppUsers.FirstOrDefaultAsync(u => u.UserID == vm.UserID);
            if (user == null) return NotFound();

            if (!CanSeeUser(user))
            {
                TempData["Error"] = "Du har inte behörighet att redigera den användaren.";
                return RedirectToAction(nameof(Users));
            }

            // Validate role assignment
            var assignableRoles = GetAssignableRoles(myRole);
            if (!assignableRoles.Any(r => r.Value == ((int)vm.UserRole).ToString()))
            {
                TempData["Error"] = "Du har inte behörighet att tilldela den rollen.";
                return RedirectToAction(nameof(EditUser), new { id = vm.UserID });
            }

            user.DisplayName = string.IsNullOrWhiteSpace(vm.DisplayName) ? user.Username : vm.DisplayName.Trim();
            user.Email = string.IsNullOrWhiteSpace(vm.Email) ? null : vm.Email.Trim();
            user.UserRole = vm.UserRole;

            await _db.SaveChangesAsync();

            _logger.LogInformation("User '{Username}' updated by {Editor}", user.Username, CurrentUsername);

            TempData["Success"] = "Användaren uppdaterades.";
            return RedirectToAction(nameof(EditUser), new { id = vm.UserID });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteUser(int id)
        {
            var user = await _db.AppUsers
                .Include(u => u.TenantAccess)  // om navigation properties finns
                .FirstOrDefaultAsync(u => u.UserID == id);
            if (user == null) return NotFound();

            if (!CanSeeUser(user))
            {
                TempData["Error"] = "Du har inte behörighet att ta bort den användaren.";
                return RedirectToAction(nameof(Users));
            }

            if (user.Username == CurrentUsername)
            {
                TempData["Error"] = "Du kan inte ta bort ditt eget konto.";
                return RedirectToAction(nameof(EditUser), new { id });
            }

            if (user.UserRole == UserRole.Sysadmin && CurrentUserRole != UserRole.Sysadmin)
            {
                TempData["Error"] = "Sysadmin-kontot kan inte tas bort.";
                return RedirectToAction(nameof(EditUser), new { id });
            }

            var username = user.Username;

            // Hårt delete — EF cascade eller manuell cleanup
            _db.AppUsers.Remove(user);
            await _db.SaveChangesAsync();

            _logger.LogInformation("User '{Username}' deleted by {Editor}", username, CurrentUsername);

            TempData["Success"] = $"Användaren '{username}' har tagits bort.";
            return RedirectToAction(nameof(Users));
        }

        //[HttpPost]
        //[ValidateAntiForgeryToken]
        //public async Task<IActionResult> DeleteUser(int id)
        //{
        //    var user = await _db.AppUsers.FirstOrDefaultAsync(u => u.UserID == id);
        //    if (user == null) return NotFound();

        //    if (!CanSeeUser(user))
        //    {
        //        TempData["Error"] = "Du har inte behörighet att ta bort den användaren.";
        //        return RedirectToAction(nameof(Users));
        //    }

        //    if (user.Username == CurrentUsername)
        //    {
        //        TempData["Error"] = "Du kan inte ta bort ditt eget konto.";
        //        return RedirectToAction(nameof(EditUser), new { id });
        //    }

        //    // Prevent deletion of Sysadmin unless you are Sysadmin
        //    if (user.UserRole == UserRole.Sysadmin && CurrentUserRole != UserRole.Sysadmin)
        //    {
        //        TempData["Error"] = "Sysadmin-kontot kan inte tas bort.";
        //        return RedirectToAction(nameof(EditUser), new { id });
        //    }

        //    user.IsActive = false;
        //    await _db.SaveChangesAsync();

        //    _logger.LogInformation("User '{Username}' deactivated by {Editor}", user.Username, CurrentUsername);

        //    TempData["Success"] = $"Användaren '{user.Username}' inaktiverades.";
        //    return RedirectToAction(nameof(Users));
        //}

        // ─────────────────────────────────────────────────────────────────────
        // TENANT ACCESS MANAGEMENT
        // ─────────────────────────────────────────────────────────────────────
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> AddTenantAccess(int userId, int tenantId, bool canEdit, bool isDefault)
        {
            var myRole = CurrentUserRole;
            var myTenantId = CurrentUserTenantId;

            // TenantAdmin can only add access to their own tenant
            if (myRole == UserRole.TenantAdmin && tenantId != myTenantId)
            {
                TempData["Error"] = "Du kan bara ge access till din egen tenant.";
                return RedirectToAction(nameof(EditUser), new { id = userId });
            }

            var user = await _db.AppUsers.FirstOrDefaultAsync(u => u.UserID == userId);
            if (user == null) return NotFound();

            if (!CanSeeUser(user))
            {
                TempData["Error"] = "Åtkomst nekad.";
                return RedirectToAction(nameof(Users));
            }

            if (!await _db.Tenants.AnyAsync(t => t.TenantID == tenantId))
            {
                TempData["Error"] = "Ogiltig tenant.";
                return RedirectToAction(nameof(EditUser), new { id = userId });
            }

            if (await _db.UserTenantAccess.AnyAsync(a => a.UserID == userId && a.TenantID == tenantId))
            {
                TempData["Error"] = "Användaren har redan access till den tenanten.";
                return RedirectToAction(nameof(EditUser), new { id = userId });
            }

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
                GrantedBy = CurrentUsername
            });

            await _db.SaveChangesAsync();

            TempData["Success"] = "Tenant access tillagd.";
            return RedirectToAction(nameof(EditUser), new { id = userId });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateTenantAccess(int userId, int accessId, bool canEdit, bool isDefault)
        {
            var access = await _db.UserTenantAccess
                .FirstOrDefaultAsync(a => a.AccessID == accessId && a.UserID == userId);
            if (access == null) return NotFound();

            if (isDefault)
            {
                var others = await _db.UserTenantAccess
                    .Where(a => a.UserID == userId && a.AccessID != accessId).ToListAsync();
                foreach (var o in others) o.IsDefault = false;
            }

            access.CanEdit = canEdit;
            access.IsDefault = isDefault;

            await _db.SaveChangesAsync();
            await EnsureDefaultTenantAsync(userId);

            TempData["Success"] = "Tenant access uppdaterad.";
            return RedirectToAction(nameof(EditUser), new { id = userId });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RemoveTenantAccess(int userId, int accessId)
        {
            var access = await _db.UserTenantAccess
                .FirstOrDefaultAsync(a => a.AccessID == accessId && a.UserID == userId);
            if (access == null) return NotFound();

            _db.UserTenantAccess.Remove(access);
            await _db.SaveChangesAsync();
            await EnsureDefaultTenantAsync(userId);

            TempData["Success"] = "Tenant access borttagen.";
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

        // ─────────────────────────────────────────────────────────────────────
        // RESET PIN
        // ─────────────────────────────────────────────────────────────────────
        [HttpGet]
        public async Task<IActionResult> ResetPin(int id)
        {
            var user = await _db.AppUsers.AsNoTracking().FirstOrDefaultAsync(u => u.UserID == id);
            if (user == null) return NotFound();

            if (!CanSeeUser(user))
            {
                TempData["Error"] = "Åtkomst nekad.";
                return RedirectToAction(nameof(Users));
            }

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

            if (!CanSeeUser(user))
            {
                TempData["Error"] = "Åtkomst nekad.";
                return RedirectToAction(nameof(Users));
            }

            user.PinHash = _hasher.HashPassword(user, vm.NewPin);
            await _db.SaveChangesAsync();

            TempData["Success"] = "PIN återställd.";
            return RedirectToAction(nameof(EditUser), new { id = vm.UserID });
        }

        // ─────────────────────────────────────────────────────────────────────
        // PRIVATE HELPERS
        // ─────────────────────────────────────────────────────────────────────

        /// <summary>Returns tenants visible to the current user's role.</summary>
        /// 
        private async Task<List<Tenant>> GetVisibleTenantsAsync(UserRole role, int myTenantId)
        {
            if (role.IsGlobalAdmin())
            {
                var allActive = await _db.Tenants
                    .AsNoTracking()
                    .Where(t => t.IsActive)
                    .OrderBy(t => t.TenantName)
                    .ToListAsync();

                // If real tenants exist (ID > 0), hide the default -1 tenant
                var realTenants = allActive.Where(t => t.TenantID > 0).ToList();
                return realTenants.Any() ? realTenants : allActive;
            }
            else
            {
                return await _db.Tenants
                    .AsNoTracking()
                    .Where(t => t.TenantID == myTenantId && t.IsActive)
                    .ToListAsync();
            }
        }
        //private async Task<List<Tenant>> GetVisibleTenantsAsync(UserRole role, int myTenantId)
        //{
        //    if (role.IsGlobalAdmin())
        //    {
        //        return await _db.Tenants
        //            .AsNoTracking()
        //            .Where(t => t.TenantID > 0)
        //            .OrderBy(t => t.TenantName)
        //            .ToListAsync();
        //    }
        //    else
        //    {
        //        // TenantAdmin only sees their own tenant
        //        return await _db.Tenants
        //            .AsNoTracking()
        //            .Where(t => t.TenantID == myTenantId)
        //            .ToListAsync();
        //    }
        //}

        //private async Task<List<CcUserItem>> FetchCcUsersAsync(int tenantId)
        //{
        //    var result = new List<CcUserItem>();
        //    var connStr = _config.GetConnectionString("TenantConnection");

        //    if (string.IsNullOrWhiteSpace(connStr))
        //    {
        //        _logger.LogError("Connection string 'TenantConnection' is not configured.");
        //        return result;
        //    }

        //    const string sql = @"
        //        SELECT [last_name], [first_name], [middle_name], [logon_id]
        //        FROM   [dbo].[cc_user]
        //        WHERE  tenant_id   = @TenantId
        //          AND  delete_date > GETDATE()
        //        ORDER BY last_name, first_name";

        //    await using var conn = new SqlConnection(connStr);
        //    await conn.OpenAsync();
        //    await using var cmd = new SqlCommand(sql, conn);
        //    cmd.Parameters.AddWithValue("@TenantId", tenantId);
        //    await using var reader = await cmd.ExecuteReaderAsync();
        private async Task<List<CcUserItem>> FetchCcUsersAsync(int tenantId)
        {
            var result = new List<CcUserItem>();
            var connStr = _config.GetConnectionString("TenantConnection");

            if (string.IsNullOrWhiteSpace(connStr))
            {
                _logger.LogError("Connection string 'TenantConnection' is not configured.");
                return result;
            }

            // Map Scheduler2 TenantID to nextccdb tenant_id
            // In a non-tenanted MiCC system, Scheduler2 uses -1 but nextccdb uses 1
           // int ccTenantId = tenantId == -1 ? 1 : tenantId;

            const string sql = @"
        SELECT [last_name], [first_name], [middle_name], [logon_id]
        FROM   [dbo].[cc_user]
        WHERE  tenant_id   = @TenantId
          AND  delete_date > GETDATE()
          AND  NOT (last_name LIKE '<%>')
        ORDER BY last_name, first_name";

            await using var conn = new SqlConnection(connStr);
            await conn.OpenAsync();

            // Temp debug
            var testCmd = new SqlCommand("SELECT COUNT(*) FROM [dbo].[cc_user] WHERE tenant_id = @TenantId AND delete_date > GETDATE()", conn);
            testCmd.Parameters.AddWithValue("@TenantId", tenantId);
            //var count = (int)await testCmd.ExecuteScalarAsync();
            var count = (int)(await testCmd.ExecuteScalarAsync() ?? 0);
            _logger.LogInformation("FetchCcUsers debug count={Count} for tenantId={TenantId}", count, tenantId);

            await using var cmd = new SqlCommand(sql, conn);
            cmd.Parameters.AddWithValue("@TenantId", tenantId);  // ← use tenantId directly
            await using var reader = await cmd.ExecuteReaderAsync();

            while (await reader.ReadAsync())
            {
                result.Add(new CcUserItem
                {
                    LastName = reader["last_name"] as string,
                    FirstName = reader["first_name"] as string,
                    MiddleName = reader["middle_name"] as string,
                    LogonId = (reader["logon_id"] as string ?? "").Trim()
                });
            }

            return result;
        }

        private static List<SelectListItem> BuildTenantSelectList(
            IEnumerable<Tenant> tenants, int? selectedId)
        {
            var list = tenants.Select(t => new SelectListItem
            {
                Value = t.TenantID.ToString(),
                Text = t.TenantName,
                Selected = t.TenantID == selectedId
            }).ToList();

            list.Insert(0, new SelectListItem
            {
                Value = "0",
                Text = "-- Välj Tenant --",
                Selected = !selectedId.HasValue || selectedId == 0
            });

            return list;
        }
    }
}
