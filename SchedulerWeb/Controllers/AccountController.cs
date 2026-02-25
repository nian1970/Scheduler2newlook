using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SchedulerWeb.Data;
using SchedulerWeb.Models;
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
            if (User.Identity?.IsAuthenticated == true)
                return RedirectToAction("Index", "Schedule");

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
                Tenants = tenantItems,
                TenantId = HttpContext.Session.GetInt32("SelectedTenantID") ?? 0
            };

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

            if (vm.TenantId == 0)
            {
                vm.ErrorMessage = "Please select a tenant.";
                return View(vm);
            }

            if (!tenants.Any(t => t.TenantID == vm.TenantId))
            {
                vm.ErrorMessage = "Please select a valid tenant.";
                return View(vm);
            }

            var user = await _userService.AuthenticateAsync(vm.Username, vm.Pin);

            if (user == null)
            {
                var lockedUser = await _userService.GetUserByUsernameAsync(vm.Username);
                if (lockedUser != null &&
                    lockedUser.LockoutEnd.HasValue &&
                    lockedUser.LockoutEnd.Value > DateTime.Now)
                {
                    var minutesLeft = (int)(lockedUser.LockoutEnd.Value - DateTime.Now).TotalMinutes;
                    vm.ErrorMessage = $"Account is locked. Please try again in {minutesLeft} minute(s).";
                    _logger.LogWarning("Locked account login attempt: User={Username}", vm.Username);
                }
                else
                {
                    vm.ErrorMessage = "Invalid username or PIN.";
                    _logger.LogWarning("Failed login attempt: User={Username}, IP={IP}",
                        vm.Username, HttpContext.Connection.RemoteIpAddress);
                }
                return View(vm);
            }

            // Sysadmin and ITAdmin bypass tenant access check (they can access all tenants)
            if (!user.UserRole.IsGlobalAdmin() &&
                !await _userService.CanUserAccessTenantAsync(user.Username, vm.TenantId))
            {
                vm.ErrorMessage = "You are authenticated, but not granted access to this tenant.";
                _logger.LogWarning("User {Username} denied access to tenant {TenantId}", vm.Username, vm.TenantId);
                return View(vm);
            }

            // Build claims — UserRole replaces the old "Admin" role claim
            var claims = new List<Claim>
            {
                new Claim(ClaimTypes.NameIdentifier, user.UserID.ToString()),
                new Claim(ClaimTypes.Name, user.Username),
                new Claim("DisplayName", user.DisplayName ?? user.Username),
                new Claim("SelectedTenantID", vm.TenantId.ToString()),
                new Claim("UserRole", ((int)user.UserRole).ToString())
            };

            var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
            var principal = new ClaimsPrincipal(identity);

            var authProperties = new AuthenticationProperties
            {
                IsPersistent = true,
                ExpiresUtc = DateTimeOffset.UtcNow.AddHours(8),
                AllowRefresh = true
            };

            authProperties.Items["LastUpdate"] = DateTime.UtcNow.ToString("o");

            await HttpContext.SignInAsync(
                CookieAuthenticationDefaults.AuthenticationScheme,
                principal,
                authProperties);

            HttpContext.Session.SetInt32("SelectedTenantID", vm.TenantId);

            _logger.LogInformation("Login: User={Username}, Role={Role}, Tenant={TenantId}, IP={IP}",
                user.Username, user.UserRole, vm.TenantId, HttpContext.Connection.RemoteIpAddress);

            return RedirectToAction("Index", "Schedule", new { tenantId = vm.TenantId });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Logout()
        {
            var username = User.Identity?.Name ?? "Unknown";
            await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            HttpContext.Session.Clear();
            _logger.LogInformation("Logout: User={Username}", username);
            return RedirectToAction(nameof(Login));
        }

        [HttpGet]
        public IActionResult Claims()
        {
            var lines = User.Claims
                .Select(c => $"{c.Type} = {c.Value}")
                .ToList();
            lines.Insert(0, $"IsAuthenticated: {User.Identity?.IsAuthenticated}");
            lines.Insert(1, "---");
            return Content(string.Join("\n", lines), "text/plain");
        }

        [HttpGet]
        public IActionResult AccessDenied(string? returnUrl = null)
        {
            ViewBag.ReturnUrl = returnUrl;
            _logger.LogWarning("Access denied: User={Username}, ReturnUrl={Url}",
                User.Identity?.Name ?? "Anonymous", returnUrl);
            return View();
        }
    }
}
