using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SchedulerWeb.Data;
using SchedulerWeb.Models.ViewModels;
using SchedulerWeb.Services;
using System.Security.Claims;

namespace SchedulerWeb.Controllers
{
    public class AccountController : Controller
    {
        private readonly IScheduleRepository _repo;
        private readonly IUserService _userService;
        private readonly ILogger<AccountController> _logger;

        public AccountController(
            IScheduleRepository repo,
            IUserService userService,
            ILogger<AccountController> logger)
        {
            _repo = repo;
            _userService = userService;
            _logger = logger;
        }

        [AllowAnonymous]
        [HttpGet]
        public async Task<IActionResult> Login(string? returnUrl = null)
        {
            // Don't show login if already authenticated
            if (User.Identity?.IsAuthenticated == true)
            {
                return RedirectToAction("Index", "Schedule");
            }

            var tenants = await _repo.GetAllTenantsAsync();

            var tenantItems = tenants.Select(t => new Microsoft.AspNetCore.Mvc.Rendering.SelectListItem
            {
                Value = t.TenantID.ToString(),
                Text = t.TenantName
            }).ToList();

            tenantItems.Insert(0, new Microsoft.AspNetCore.Mvc.Rendering.SelectListItem
            {
                Value = "0",
                Text = "-- Välj Tenant --"
            });

            var vm = new LoginViewModel
            {
                ReturnUrl = returnUrl,
                Tenants = tenantItems
            };

            // Only try to get session tenant if not authenticated
            var sessionTenantId = HttpContext.Session.GetInt32("SelectedTenantID");
            vm.TenantId = sessionTenantId ?? 0;

            return View(vm);
        }

        [AllowAnonymous]
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Login(LoginViewModel vm, string? returnUrl = null)
        {
            vm.ReturnUrl = vm.ReturnUrl ?? returnUrl;

            var tenants = await _repo.GetAllTenantsAsync();

            var tenantItems = tenants.Select(t => new Microsoft.AspNetCore.Mvc.Rendering.SelectListItem
            {
                Value = t.TenantID.ToString(),
                Text = t.TenantName
            }).ToList();

            tenantItems.Insert(0, new Microsoft.AspNetCore.Mvc.Rendering.SelectListItem
            {
                Value = "0",
                Text = "-- Välj Tenant --"
            });

            vm.Tenants = tenantItems;

            if (!ModelState.IsValid)
                return View(vm);

            //if (vm.TenantId <= 0)
            if (vm.TenantId == 0)  // Only block "-- Välj Tenant --", allow -1
            {
                vm.ErrorMessage = "Please select a tenant.";
                return View(vm);
            }

            if (!tenants.Any(t => t.TenantID == vm.TenantId))
            {
                vm.ErrorMessage = "Please select a valid tenant.";
                return View(vm);
            }

            // Authenticate user (includes PIN verification and account lockout check)
            var user = await _userService.AuthenticateAsync(vm.Username, vm.Pin);

            if (user == null)
            {
                // Check if account is locked
                var lockedUser = await _userService.GetUserByUsernameAsync(vm.Username);
                if (lockedUser != null &&
                    lockedUser.LockoutEnd.HasValue &&
                    lockedUser.LockoutEnd.Value > DateTime.Now)
                {
                    var minutesLeft = (int)(lockedUser.LockoutEnd.Value - DateTime.Now).TotalMinutes;
                    vm.ErrorMessage = $"Account is locked. Please try again in {minutesLeft} minute(s).";

                    _logger.LogWarning(
                        "Locked account login attempt: User={Username}, LockoutEnd={LockoutEnd}",
                        vm.Username,
                        lockedUser.LockoutEnd
                    );
                }
                else
                {
                    vm.ErrorMessage = "Invalid username or PIN.";

                    _logger.LogWarning(
                        "Failed login attempt: User={Username}, IP={IpAddress}",
                        vm.Username,
                        HttpContext.Connection.RemoteIpAddress
                    );
                }

                return View(vm);
            }

            // Check tenant access
            if (!user.IsAdmin && !await _userService.CanUserAccessTenantAsync(user.Username, vm.TenantId))
            {
                vm.ErrorMessage = "You are authenticated, but not granted access to this tenant.";

                _logger.LogWarning(
                    "User {Username} attempted to access tenant {TenantId} without permission",
                    user.Username,
                    vm.TenantId
                );

                return View(vm);
            }

            // Create claims
            var claims = new List<Claim>
            {
                new Claim(ClaimTypes.NameIdentifier, user.UserID.ToString()),
                new Claim(ClaimTypes.Name, user.Username),
                new Claim("DisplayName", user.DisplayName ?? user.Username),
                new Claim("SelectedTenantID", vm.TenantId.ToString())
            };

            if (user.IsAdmin)
                claims.Add(new Claim(ClaimTypes.Role, "Admin"));

            var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
            var principal = new ClaimsPrincipal(identity);

            var authProperties = new AuthenticationProperties
            {
                IsPersistent = true, // Remember me
                ExpiresUtc = DateTimeOffset.UtcNow.AddHours(8),
                AllowRefresh = true
            };

            // Store last update time for activity tracking
            authProperties.Items["LastUpdate"] = DateTime.UtcNow.ToString("o");

            await HttpContext.SignInAsync(
                CookieAuthenticationDefaults.AuthenticationScheme,
                principal,
                authProperties);

            // Store selected tenant in session
            HttpContext.Session.SetInt32("SelectedTenantID", vm.TenantId);

            _logger.LogInformation(
                "Successful login: User={Username}, Tenant={TenantId}, IP={IpAddress}",
                user.Username,
                vm.TenantId,
                HttpContext.Connection.RemoteIpAddress
            );

            // Redirect to return URL or default
            //if (!string.IsNullOrWhiteSpace(vm.ReturnUrl) && Url.IsLocalUrl(vm.ReturnUrl))
            //    return Redirect(vm.ReturnUrl);

            return RedirectToAction("Index", "Schedule", new { tenantId = vm.TenantId });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Logout()
        {
            var username = User.Identity?.Name ?? "Unknown";

            await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            HttpContext.Session.Clear();

            _logger.LogInformation(
                "User logged out: User={Username}",
                username
            );

            return RedirectToAction(nameof(Login));
        }

        [HttpGet]
        public IActionResult AccessDenied(string? returnUrl = null)
        {
            ViewBag.ReturnUrl = returnUrl;

            _logger.LogWarning(
                "Access denied: User={Username}, ReturnUrl={ReturnUrl}",
                User.Identity?.Name ?? "Anonymous",
                returnUrl
            );

            return View();
        }

        // Add this to your AccountController

        //[HttpPost]
        //[ValidateAntiForgeryToken]
        //public async Task<IActionResult> UpdatePreference(string preferenceName, bool value)
        //{
        //    try
        //    {
        //        _logger.LogInformation("UpdatePreference called: preferenceName={PreferenceName}, value={Value}", preferenceName, value);

        //        var currentUser = await _userService.GetCurrentUserAsync();
        //        if (currentUser == null)
        //        {
        //            _logger.LogWarning("UpdatePreference: Current user not found");
        //            return Json(new { success = false, message = "User not found" });
        //        }

        //        _logger.LogInformation("UpdatePreference: User={Username}, Preference={PreferenceName}, Value={Value}",
        //            currentUser.Username, preferenceName, value);

        //        var success = await _userService.UpdateUserPreferenceAsync(currentUser.Username, preferenceName, value);

        //        if (success)
        //        {
        //            _logger.LogInformation("UpdatePreference: Successfully updated preference for user {Username}", currentUser.Username);
        //            return Json(new { success = true, message = "Preference updated successfully" });
        //        }

        //        _logger.LogWarning("UpdatePreference: Failed to update preference for user {Username}", currentUser.Username);
        //        return Json(new { success = false, message = "Failed to update preference in database" });
        //    }
        //    catch (Exception ex)
        //    {
        //        _logger.LogError(ex, "UpdatePreference: Exception occurred");
        //        return Json(new { success = false, message = $"Error: {ex.Message}" });
        //    }
        //}
    }
}