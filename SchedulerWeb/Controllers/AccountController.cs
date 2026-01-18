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

        public AccountController(IScheduleRepository repo, IUserService userService)
        {
            _repo = repo;
            _userService = userService;
        }

        [AllowAnonymous]
        [HttpGet]
        public async Task<IActionResult> Login(string? returnUrl = null)
        {
            var tenants = await _repo.GetAllTenantsAsync();

            var tenantItems = tenants.Select(t => new Microsoft.AspNetCore.Mvc.Rendering.SelectListItem
            {
                Value = t.TenantID.ToString(),
                Text = t.TenantName
            }).ToList();

            tenantItems.Insert(0, new Microsoft.AspNetCore.Mvc.Rendering.SelectListItem
            {
                Value = "0",
                Text = "Select Tenant"
            });

            var vm = new LoginViewModel
            {
                ReturnUrl = returnUrl,
                Tenants = tenantItems
            };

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
                Text = "Select Tenant"
            });

            vm.Tenants = tenantItems;

            if (!ModelState.IsValid)
                return View(vm);

            if (vm.TenantId <= 0)
            {
                vm.ErrorMessage = "Please select a tenant.";
                return View(vm);
            }

            if (!tenants.Any(t => t.TenantID == vm.TenantId))
            {
                vm.ErrorMessage = "Please select a valid tenant.";
                return View(vm);
            }

            // ✅ local DB auth (hashed PIN)
            var user = await _userService.AuthenticateAsync(vm.Username, vm.Pin);
            if (user == null)
            {
                vm.ErrorMessage = "Invalid username or PIN.";
                return View(vm);
            }

            if (!user.IsAdmin && !await _userService.CanUserAccessTenantAsync(user.Username, vm.TenantId))
            {
                vm.ErrorMessage = "You are authenticated, but not granted access to this tenant.";
                return View(vm);
            }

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

            await HttpContext.SignInAsync(
                CookieAuthenticationDefaults.AuthenticationScheme,
                new ClaimsPrincipal(identity));

            HttpContext.Session.SetInt32("SelectedTenantID", vm.TenantId);

            if (!string.IsNullOrWhiteSpace(vm.ReturnUrl) && Url.IsLocalUrl(vm.ReturnUrl))
                return Redirect(vm.ReturnUrl);

            return RedirectToAction("Index", "Schedule", new { tenantId = vm.TenantId });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Logout()
        {
            await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            HttpContext.Session.Clear();
            return RedirectToAction(nameof(Login));
        }

        [HttpGet]
        public IActionResult AccessDenied() => Content("Access denied.");
    }
}
