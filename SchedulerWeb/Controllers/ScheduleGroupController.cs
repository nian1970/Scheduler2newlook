using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SchedulerWeb.Data;
using SchedulerWeb.Models;
using SchedulerWeb.Models.ViewModels;
using SchedulerWeb.Services;

namespace SchedulerWeb.Controllers
{
    [Authorize(Policy = "TenantAdmin")]
    public class ScheduleGroupController : Controller
    {
        private readonly IScheduleRepository _repository;
        private readonly IUserService _userService;
        private readonly ILogger<ScheduleGroupController> _logger;


        private const int UNGROUPED_GROUP_ID = -1;
        private const string UNGROUPED_GROUP_NAME = "Ungrouped Schedules";

        public ScheduleGroupController(
            IScheduleRepository repository,
            IUserService userService,
            ILogger<ScheduleGroupController> logger)
        {
            _repository = repository;
            _userService = userService;
            _logger = logger;
        }

        // ── Helpers ──────────────────────────────────────────────────────────

        private UserRole CurrentUserRole =>
            Enum.TryParse<UserRole>(User.FindFirst("UserRole")?.Value ?? "3", out var r) ? r : UserRole.BasicUser;

        private int CurrentTenantId =>
            //int.TryParse(User.FindFirst("SelectedTenantID")?.Value, out var t) ? t : 0;
            int.TryParse(User.FindFirst("SelectedTenantID")?.Value, out var t) && t != 0 ? t : -1;

        /// <summary>Builds the tenant select list for ViewBag.</summary>
        private async Task PopulateTenantViewBagAsync(int? selectedTenantId = null)
        {
            var role = CurrentUserRole;
            List<Tenant> tenants;

            if (role.IsGlobalAdmin())
            {
                tenants = await _repository.GetAllTenantsAsync();
            }
            else
            {
                // TenantAdmin: load all tenants they have access to (not just login tenant)
                var currentUser = await _userService.GetCurrentUserAsync();
                var accessibleTenantIds = currentUser?.TenantAccess
                    .Select(a => a.TenantID)
                    .ToHashSet() ?? new HashSet<int>();

                tenants = (await _repository.GetAllTenantsAsync())
                    .Where(t => accessibleTenantIds.Contains(t.TenantID))
                    .ToList();
            }

            ViewBag.Tenants = tenants;
            ViewBag.SelectedTenantId = selectedTenantId ?? CurrentTenantId;
        }

        // ─────────────────────────────────────────────────────────────────────
        // INDEX
        // ─────────────────────────────────────────────────────────────────────
        [HttpGet]
        public async Task<IActionResult> Index(int? tenantId)
        {
            var role = CurrentUserRole;
            var myTenantId = CurrentTenantId;

            // Default to login tenant if none selected
            tenantId ??= myTenantId;

            // For non-global admins, verify they have access to the requested tenant
            if (!role.IsGlobalAdmin())
            {
                var currentUser = await _userService.GetCurrentUserAsync();
                var accessibleTenantIds = currentUser?.TenantAccess
                    .Select(a => a.TenantID)
                    .ToHashSet() ?? new HashSet<int>();

                // If requested tenant not accessible, fall back to login tenant
                if (!accessibleTenantIds.Contains(tenantId.Value))
                    tenantId = myTenantId;
            }

            await PopulateTenantViewBagAsync(tenantId);

            //var groups = tenantId.HasValue && tenantId.Value > 0
            var groups = tenantId.HasValue && tenantId.Value != 0
                ? await _repository.GetGroupsByTenantAsync(tenantId.Value)
                : await _repository.GetAllGroupsAsync();

            var ungroupedSchedules = await _repository.GetUngroupedSchedulesAsync(tenantId);
            ViewBag.UngroupedCount = ungroupedSchedules.Count;
            ViewBag.SelectedTenantId = tenantId;

            return View(groups);
        }

        // ─────────────────────────────────────────────────────────────────────
        // UNGROUPED
        // ─────────────────────────────────────────────────────────────────────
        public async Task<IActionResult> Ungrouped(int? tenantId)
        {
            var role = CurrentUserRole;
            if (!role.IsGlobalAdmin())
                tenantId = CurrentTenantId;
            else
                tenantId ??= CurrentTenantId;

            var virtualGroup = new ScheduleGroup
            {
                GroupID = UNGROUPED_GROUP_ID,
                GroupName = UNGROUPED_GROUP_NAME,
                Description = "Schedules that haven't been assigned to any group yet",
                IsActive = true,
                CreatedDate = DateTime.Now,
                CreatedBy = "System"
            };

            var ungroupedSchedules = await _repository.GetUngroupedSchedulesAsync(tenantId);
            virtualGroup.Schedules = ungroupedSchedules;
            virtualGroup.ScheduleCount = ungroupedSchedules.Count;

            var allSchedules = await _repository.GetAllSchedulesAsync(tenantId);
            var schedulesInGroups = (await _repository.GetAllGroupsAsync())
                .SelectMany(g => g.Schedules.Select(s => s.ScheduleID))
                .ToHashSet();

            ViewBag.AvailableSchedules = allSchedules
                .Where(s => schedulesInGroups.Contains(s.ScheduleID))
                .ToList();
            ViewBag.IsVirtualGroup = true;

            return View("Details", virtualGroup);
        }

        // ─────────────────────────────────────────────────────────────────────
        // DETAILS
        // ─────────────────────────────────────────────────────────────────────
        public async Task<IActionResult> Details(int id)
        {
            var group = await _repository.GetGroupByIdAsync(id);
            if (group == null) return NotFound();

            // Scope ungrouped schedule list to the group's tenant
            var ungroupedSchedules = await _repository.GetUngroupedSchedulesAsync(group.TenantID);
            ViewBag.AvailableSchedules = ungroupedSchedules;

            return View(group);
        }

        // ─────────────────────────────────────────────────────────────────────
        // CREATE
        // ─────────────────────────────────────────────────────────────────────
        [HttpGet]
        public async Task<IActionResult> Create(int? tenantId)
        {
            var role = CurrentUserRole;
            if (!role.IsGlobalAdmin())
                tenantId = CurrentTenantId;
            else
                tenantId ??= CurrentTenantId;

            await PopulateTenantViewBagAsync(tenantId);

            var group = new ScheduleGroup { TenantID = tenantId ?? 0 };
            return View(group);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(ScheduleGroup group)
        {
            var role = CurrentUserRole;
            var currentUser = await _userService.GetCurrentUserAsync();
            if (currentUser == null) return RedirectToAction("Login", "Account");

            // TenantAdmin locked to their own tenant regardless of POST data
            if (!role.IsGlobalAdmin())
                group.TenantID = CurrentTenantId;

            //if (group.TenantID <= 0)
            if (group.TenantID == 0)
                ModelState.AddModelError("TenantID", "Välj en tenant.");

            if (!ModelState.IsValid)
            {
                await PopulateTenantViewBagAsync(group.TenantID);
                return View(group);
            }

            group.CreatedBy = User.Identity?.Name ?? "Admin";
            group.CreatedDate = DateTime.Now;
            group.IsActive = true;

            var groupId = await _repository.CreateGroupAsync(group);

            _logger.LogInformation("User {Username} created group {GroupId} ({GroupName}) in tenant {TenantId}",
                User.Identity?.Name, groupId, group.GroupName, group.TenantID);

            TempData["Success"] = $"Schemagruppen '{group.GroupName}' skapades.";
            return RedirectToAction(nameof(Details), new { id = groupId });
        }

        // ─────────────────────────────────────────────────────────────────────
        // EDIT
        // ─────────────────────────────────────────────────────────────────────
        [HttpGet]
        public async Task<IActionResult> Edit(int id)
        {
            var group = await _repository.GetGroupByIdAsync(id);
            if (group == null) return NotFound();
            return View(group);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(int id, ScheduleGroup group)
        {
            if (id != group.GroupID) return NotFound();

            if (ModelState.IsValid)
            {
                await _repository.UpdateGroupAsync(group);
                _logger.LogInformation("User {Username} updated group {GroupId} ({GroupName})",
                    User.Identity?.Name, id, group.GroupName);
                TempData["Success"] = $"Schemagruppen '{group.GroupName}' uppdaterades.";
                return RedirectToAction(nameof(Details), new { id = group.GroupID });
            }

            return View(group);
        }

        // ─────────────────────────────────────────────────────────────────────
        // DELETE
        // ─────────────────────────────────────────────────────────────────────
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Delete(int id)
        {
            var group = await _repository.GetGroupByIdAsync(id);
            if (group == null) return NotFound();

            var tenantId = group.TenantID;
            await _repository.DeleteGroupAsync(id);

            _logger.LogInformation("User {Username} deleted group {GroupId} ({GroupName})",
                User.Identity?.Name, id, group.GroupName);

            TempData["Success"] = $"Schemagruppen '{group.GroupName}' togs bort.";
            return RedirectToAction(nameof(Index), new { tenantId });
        }

        // ─────────────────────────────────────────────────────────────────────
        // SCHEDULE MEMBERSHIP
        // ─────────────────────────────────────────────────────────────────────
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> AddSchedule(int groupId, int scheduleId)
        {
            var group = await _repository.GetGroupByIdAsync(groupId);
            if (group == null) return NotFound();

            var schedule = await _repository.GetScheduleByIdAsync(scheduleId);
            if (schedule == null)
            {
                TempData["Error"] = "Schedule not found.";
                return RedirectToAction(nameof(Details), new { id = groupId });
            }

            var allGroups = await _repository.GetAllGroupsAsync();
            foreach (var existingGroup in allGroups)
            {
                var schedulesInGroup = await _repository.GetSchedulesInGroupAsync(existingGroup.GroupID);
                if (schedulesInGroup.Any(s => s.ScheduleID == scheduleId))
                {
                    TempData["Error"] = $"Schemat '{schedule.ScheduleName}' finns redan i gruppen '{existingGroup.GroupName}'.";
                    return RedirectToAction(nameof(Details), new { id = groupId });
                }
            }

            await _repository.AddScheduleToGroupAsync(groupId, scheduleId, User.Identity?.Name ?? "Admin");
            TempData["Success"] = $"Schemat '{schedule.ScheduleName}' lades till i gruppen '{group.GroupName}'.";
            return RedirectToAction(nameof(Details), new { id = groupId });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RemoveSchedule(int groupId, int scheduleId)
        {
            var group = await _repository.GetGroupByIdAsync(groupId);
            if (group == null) return NotFound();

            var schedule = await _repository.GetScheduleByIdAsync(scheduleId);
            await _repository.RemoveScheduleFromGroupAsync(groupId, scheduleId);

            TempData["Success"] = $"Schemat '{schedule?.ScheduleName}' togs bort från gruppen.";
            return RedirectToAction(nameof(Details), new { id = groupId });
        }

        // ─────────────────────────────────────────────────────────────────────
        // USER ACCESS MANAGEMENT
        // ─────────────────────────────────────────────────────────────────────
        public async Task<IActionResult> ManageAccess(int id)
        {
            ScheduleGroup? group;
            bool isUngrouped = (id == UNGROUPED_GROUP_ID);

            if (isUngrouped)
            {
                group = new ScheduleGroup
                {
                    GroupID = UNGROUPED_GROUP_ID,
                    GroupName = UNGROUPED_GROUP_NAME,
                    Description = "Access to schedules not in any group",
                    IsActive = true,
                    CreatedDate = DateTime.Now,
                    CreatedBy = "System"
                };
                var ungroupedSchedules = await _repository.GetUngroupedSchedulesAsync();
                group.Schedules = ungroupedSchedules;
                group.ScheduleCount = ungroupedSchedules.Count;
            }
            else
            {
                group = await _repository.GetGroupByIdAsync(id);
                if (group == null) return NotFound();
            }

            var userAccess = await _repository.GetGroupUserAccessAsync(id);
            var allUsers = await _userService.GetAllUsersAsync();
            var usersWithAccess = userAccess.Select(ua => ua.UserID).ToHashSet();
            var availableUsers = allUsers.Where(u => !usersWithAccess.Contains(u.UserID)).ToList();

            var viewModel = new ScheduleGroupAccessViewModel
            {
                Group = group,
                UserAccess = userAccess,
                AvailableUsers = availableUsers
            };

            ViewBag.IsVirtualGroup = isUngrouped;
            return View(viewModel);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> GrantAccess(int groupId, int userId, string accessLevel)
        {
            if (userId <= 0)
            {
                TempData["Error"] = "Användare krävs.";
                return RedirectToAction(nameof(ManageAccess), new { id = groupId });
            }

            var user = await _userService.GetUserByIdAsync(userId);
            if (user == null)
            {
                TempData["Error"] = "Användaren hittades inte.";
                return RedirectToAction(nameof(ManageAccess), new { id = groupId });
            }

            var hasAccess = await _repository.HasUserGroupAccessAsync(userId, groupId);
            if (hasAccess)
            {
                TempData["Error"] = $"'{user.DisplayName ?? user.Username}' har redan åtkomst till denna grupp.";
                return RedirectToAction(nameof(ManageAccess), new { id = groupId });
            }

            await _repository.GrantUserAccessAsync(userId, groupId, accessLevel, User.Identity?.Name ?? "Admin");
            TempData["Success"] = $"Åtkomst beviljad till '{user.DisplayName ?? user.Username}'.";
            return RedirectToAction(nameof(ManageAccess), new { id = groupId });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> UpdateAccess(int groupId, int userId, string accessLevel)
        {
            var user = await _userService.GetUserByIdAsync(userId);

            if (string.IsNullOrWhiteSpace(accessLevel))
            {
                await _repository.RevokeUserAccessAsync(userId, groupId);
                TempData["Success"] = $"Åtkomst borttagen från '{user?.DisplayName ?? user?.Username ?? "användare"}'.";
            }
            else
            {
                await _repository.GrantUserAccessAsync(userId, groupId, accessLevel, User.Identity?.Name ?? "Admin");
                TempData["Success"] = $"Åtkomstnivå uppdaterad till {accessLevel}.";
            }

            return RedirectToAction(nameof(ManageAccess), new { id = groupId });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RevokeAccess(int groupId, int userId)
        {
            var user = await _userService.GetUserByIdAsync(userId);
            await _repository.RevokeUserAccessAsync(userId, groupId);
            TempData["Success"] = $"Åtkomst borttagen från '{user?.DisplayName ?? user?.Username ?? "användare"}'.";
            return RedirectToAction(nameof(ManageAccess), new { id = groupId });
        }
    }
}
