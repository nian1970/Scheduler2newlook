using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SchedulerWeb.Data;
using SchedulerWeb.Models;
using SchedulerWeb.Models.ViewModels;
using SchedulerWeb.Services;

namespace SchedulerWeb.Controllers
{
    [Authorize(Roles = "Admin")]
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

        #region Group Management

        // GET: ScheduleGroup
        public async Task<IActionResult> Index()
        {
            var groups = await _repository.GetAllGroupsAsync();
            var ungroupedSchedules = await _repository.GetUngroupedSchedulesAsync();

            ViewBag.UngroupedCount = ungroupedSchedules.Count;

            return View(groups);
        }

        // GET: ScheduleGroup/Ungrouped
        public async Task<IActionResult> Ungrouped()
        {
            // Create virtual group for ungrouped schedules
            var virtualGroup = new ScheduleGroup
            {
                GroupID = UNGROUPED_GROUP_ID,
                GroupName = UNGROUPED_GROUP_NAME,
                Description = "Schedules that haven't been assigned to any group yet",
                IsActive = true,
                CreatedDate = DateTime.Now,
                CreatedBy = "System"
            };

            // Get ungrouped schedules
            var ungroupedSchedules = await _repository.GetUngroupedSchedulesAsync();
            virtualGroup.Schedules = ungroupedSchedules;
            virtualGroup.ScheduleCount = ungroupedSchedules.Count;

            // For "available schedules" - these are schedules already in groups (NOT available to add)
            var allSchedules = await _repository.GetAllSchedulesAsync();
            var schedulesInGroups = (await _repository.GetAllGroupsAsync())
                .SelectMany(g => g.Schedules.Select(s => s.ScheduleID))
                .ToHashSet();

            var availableSchedules = allSchedules
                .Where(s => schedulesInGroups.Contains(s.ScheduleID))
                .ToList();

            ViewBag.AvailableSchedules = availableSchedules;
            ViewBag.IsVirtualGroup = true;

            return View("Details", virtualGroup);
        }

        // GET: ScheduleGroup/Details/5
        public async Task<IActionResult> Details(int id)
        {
            var group = await _repository.GetGroupByIdAsync(id);
            if (group == null)
            {
                return NotFound();
            }

            // Get ONLY ungrouped schedules (schedules not in ANY group)
            var ungroupedSchedules = await _repository.GetUngroupedSchedulesAsync();

            ViewBag.AvailableSchedules = ungroupedSchedules;
            return View(group);
        }

        // GET: ScheduleGroup/Create
        public IActionResult Create()
        {
            return View();
        }

        // POST: ScheduleGroup/Create

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(ScheduleGroup group)
        {
            if (ModelState.IsValid)
            {
                // Get current user to determine tenant
                var currentUser = await _userService.GetCurrentUserAsync();
                if (currentUser == null)
                    return RedirectToAction("Login", "Account");

                group.TenantID = currentUser.TenantID;  // ← ADD THIS LINE
                group.CreatedBy = User.Identity?.Name ?? "Admin";
                group.CreatedDate = DateTime.Now;
                group.IsActive = true;

                var groupId = await _repository.CreateGroupAsync(group);

                _logger.LogInformation(
                    "User {Username} created schedule group {GroupId} ({GroupName})",
                    User.Identity?.Name,
                    groupId,
                    group.GroupName
                );

                TempData["Success"] = $"Schedule group '{group.GroupName}' created successfully.";
                return RedirectToAction(nameof(Details), new { id = groupId });
            }

            return View(group);
        }
        //[HttpPost]
        //[ValidateAntiForgeryToken]
        //public async Task<IActionResult> Create(ScheduleGroup group)
        //{
        //    if (ModelState.IsValid)
        //    {
        //        group.TenantID = currentUser.TenantID;
        //        group.CreatedBy = User.Identity?.Name ?? "Admin";
        //        group.CreatedDate = DateTime.Now;
        //        group.IsActive = true;

        //        var groupId = await _repository.CreateGroupAsync(group);

        //        _logger.LogInformation(
        //            "User {Username} created schedule group {GroupId} ({GroupName})",
        //            User.Identity?.Name,
        //            groupId,
        //            group.GroupName
        //        );

        //        TempData["Success"] = $"Schedule group '{group.GroupName}' created successfully.";
        //        return RedirectToAction(nameof(Details), new { id = groupId });
        //    }

        //    return View(group);
        //}

        // GET: ScheduleGroup/Edit/5
        public async Task<IActionResult> Edit(int id)
        {
            var group = await _repository.GetGroupByIdAsync(id);
            if (group == null)
            {
                return NotFound();
            }

            return View(group);
        }

        // POST: ScheduleGroup/Edit/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(int id, ScheduleGroup group)
        {
            if (id != group.GroupID)
            {
                return NotFound();
            }

            if (ModelState.IsValid)
            {
                await _repository.UpdateGroupAsync(group);

                _logger.LogInformation(
                    "User {Username} updated schedule group {GroupId} ({GroupName})",
                    User.Identity?.Name,
                    id,
                    group.GroupName
                );

                TempData["Success"] = $"Schedule group '{group.GroupName}' updated successfully.";
                return RedirectToAction(nameof(Details), new { id = group.GroupID });
            }

            return View(group);
        }

        // POST: ScheduleGroup/Delete/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Delete(int id)
        {
            var group = await _repository.GetGroupByIdAsync(id);
            if (group == null)
            {
                return NotFound();
            }

            await _repository.DeleteGroupAsync(id);

            _logger.LogInformation(
                "User {Username} deleted schedule group {GroupId} ({GroupName})",
                User.Identity?.Name,
                id,
                group.GroupName
            );

            TempData["Success"] = $"Schedule group '{group.GroupName}' deleted successfully. Schedules moved to 'Ungrouped'.";
            return RedirectToAction(nameof(Index));
        }

        #endregion

        #region Schedule Membership

        // POST: ScheduleGroup/AddSchedule
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> AddSchedule(int groupId, int scheduleId)
        {
            var group = await _repository.GetGroupByIdAsync(groupId);
            if (group == null)
            {
                return NotFound();
            }

            var schedule = await _repository.GetScheduleByIdAsync(scheduleId);
            if (schedule == null)
            {
                TempData["Error"] = "Schedule not found.";
                return RedirectToAction(nameof(Details), new { id = groupId });
            }

            // ✅ CHECK: Ensure schedule is not already in ANY group
            var allGroups = await _repository.GetAllGroupsAsync();
            foreach (var existingGroup in allGroups)
            {
                var schedulesInGroup = await _repository.GetSchedulesInGroupAsync(existingGroup.GroupID);
                if (schedulesInGroup.Any(s => s.ScheduleID == scheduleId))
                {
                    TempData["Error"] = $"Schedule '{schedule.ScheduleName}' is already in group '{existingGroup.GroupName}'. A schedule can only belong to one group. Remove it from '{existingGroup.GroupName}' first if you want to move it.";
                    return RedirectToAction(nameof(Details), new { id = groupId });
                }
            }

            await _repository.AddScheduleToGroupAsync(groupId, scheduleId, User.Identity?.Name ?? "Admin");

            _logger.LogInformation(
                "User {Username} added schedule {ScheduleId} ({ScheduleName}) to group {GroupId} ({GroupName})",
                User.Identity?.Name,
                scheduleId,
                schedule.ScheduleName,
                groupId,
                group.GroupName
            );

            TempData["Success"] = $"Schedule '{schedule.ScheduleName}' added to group '{group.GroupName}'.";
            return RedirectToAction(nameof(Details), new { id = groupId });
        }

        // POST: ScheduleGroup/RemoveSchedule
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RemoveSchedule(int groupId, int scheduleId)
        {
            var group = await _repository.GetGroupByIdAsync(groupId);
            if (group == null)
            {
                return NotFound();
            }

            var schedule = await _repository.GetScheduleByIdAsync(scheduleId);

            await _repository.RemoveScheduleFromGroupAsync(groupId, scheduleId);

            _logger.LogInformation(
                "User {Username} removed schedule {ScheduleId} from group {GroupId} ({GroupName})",
                User.Identity?.Name,
                scheduleId,
                groupId,
                group.GroupName
            );

            TempData["Success"] = $"Schedule '{schedule?.ScheduleName}' removed from group. It's now in 'Ungrouped'.";
            return RedirectToAction(nameof(Details), new { id = groupId });
        }

        #endregion

        #region User Access Management

        // GET: ScheduleGroup/ManageAccess/5
        public async Task<IActionResult> ManageAccess(int id)
        {
            ScheduleGroup group;
            bool isUngrouped = (id == UNGROUPED_GROUP_ID);

            if (isUngrouped)
            {
                // Virtual ungrouped group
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
                if (group == null)
                {
                    return NotFound();
                }
            }

            // Get existing user access for this group
            var userAccess = await _repository.GetGroupUserAccessAsync(id);

            // Get all users (for dropdown)
            var allUsers = await _userService.GetAllUsersAsync();

            // Filter out users who already have access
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

        // POST: ScheduleGroup/GrantAccess
        [HttpPost]
        [ValidateAntiForgeryToken]

        public async Task<IActionResult> GrantAccess(int groupId, int userId, string accessLevel)
        {
            if (userId <= 0)
            {
                TempData["Error"] = "User is required.";
                return RedirectToAction(nameof(ManageAccess), new { id = groupId });
            }

            var user = await _userService.GetUserByIdAsync(userId);
            if (user == null)
            {
                TempData["Error"] = "User not found.";
                return RedirectToAction(nameof(ManageAccess), new { id = groupId });
            }

            var hasAccess = await _repository.HasUserGroupAccessAsync(userId, groupId);
            if (hasAccess)
            {
                TempData["Error"] = $"User '{user.DisplayName ?? user.Username}' already has access to this group.";
                return RedirectToAction(nameof(ManageAccess), new { id = groupId });
            }

            await _repository.GrantUserAccessAsync(
                userId,
                groupId,
                accessLevel,
                User.Identity?.Name ?? "Admin"
            );

            _logger.LogInformation(
                "User {AdminUsername} granted {AccessLevel} access to user {UserId} ({Username}) for group {GroupId}",
                User.Identity?.Name,
                accessLevel,
                userId,
                user.Username,
                groupId
            );

            TempData["Success"] = $"Access granted to '{user.DisplayName ?? user.Username}' with {accessLevel} permissions.";
            return RedirectToAction(nameof(ManageAccess), new { id = groupId });
        }
        //public async Task<IActionResult> GrantAccess(int groupId, int userId, string accessLevel)
        //{
        //    if (userId <= 0)
        //    {
        //        TempData["Error"] = "Username is required.";
        //        return RedirectToAction(nameof(ManageAccess), new { id = groupId });
        //    }

        //    // Validate user exists
        //    var user = await _userService.GetUserByIdAsync(userId);
        //    if (user == null)
        //    {
        //        TempData["Error"] = $"User '{userId}' not found.";
        //        return RedirectToAction(nameof(ManageAccess), new { id = groupId });
        //    }

        //    // Check if user already has access
        //    var hasAccess = await _repository.HasUserGroupAccessAsync(userId, groupId);
        //    if (hasAccess)
        //    {
        //        TempData["Error"] = $"User '{user.DisplayName ?? user.Username}' already has access to this group.";
        //        return RedirectToAction(nameof(ManageAccess), new { id = groupId });
        //    }

        //    await _repository.GrantUserAccessAsync(
        //        userId,
        //        groupId,
        //        accessLevel,
        //        User.Identity?.Name ?? "Admin"
        //    );

        //    _logger.LogInformation(
        //        "User {AdminUsername} granted {AccessLevel} access to user {Username} for group {GroupId}",
        //        User.Identity?.Name,
        //        accessLevel,
        //        userId,
        //        groupId
        //    );

        //    TempData["Success"] = $"Access granted to '{user.DisplayName ?? user.Username}' with {accessLevel} permissions.";
        //    return RedirectToAction(nameof(ManageAccess), new { id = groupId });
        //}

        // POST: ScheduleGroup/UpdateAccess

        [HttpPost]
        [ValidateAntiForgeryToken]

        public async Task<IActionResult> UpdateAccess(int groupId, int userId, string accessLevel)
        {
            var user = await _userService.GetUserByIdAsync(userId);

            if (string.IsNullOrWhiteSpace(accessLevel))
            {
                // Revoke access
                await _repository.RevokeUserAccessAsync(userId, groupId);

                _logger.LogInformation(
                    "User {AdminUsername} revoked access from user {UserId} for group {GroupId}",
                    User.Identity?.Name,
                    userId,
                    groupId
                );

                TempData["Success"] = $"Access revoked from '{user?.DisplayName ?? user?.Username ?? "user"}'.";
            }
            else
            {
                // Update access level
                await _repository.GrantUserAccessAsync(userId, groupId, accessLevel, User.Identity?.Name ?? "Admin");

                _logger.LogInformation(
                    "User {AdminUsername} updated access level to {AccessLevel} for user {UserId} in group {GroupId}",
                    User.Identity?.Name,
                    accessLevel,
                    userId,
                    groupId
                );

                TempData["Success"] = $"Access level updated to {accessLevel}.";
            }

            return RedirectToAction(nameof(ManageAccess), new { id = groupId });
        }
        //public async Task<IActionResult> UpdateAccess(int groupId, int userId, string accessLevel)
        //{
        //    // FIX: Check if accessLevel is empty/null - this means REMOVE access
        //    if (string.IsNullOrWhiteSpace(accessLevel))
        //    {
        //        // Remove access
        //        await _repository.RevokeUserAccessAsync(userId, groupId);

        //        _logger.LogInformation(
        //            "User {AdminUsername} revoked access from user {Username} for group {GroupId}",
        //            User.Identity?.Name,
        //            userId,
        //            groupId
        //        );

        //        TempData["Success"] = $"Access revoked from '{userId}'.";
        //    }
        //    else
        //    {
        //        // Update access level
        //        await _repository.GrantUserAccessAsync(
        //            userId,
        //            groupId,
        //            accessLevel,
        //            User.Identity?.Name ?? "Admin"
        //        );

        //        _logger.LogInformation(
        //            "User {AdminUsername} updated access level to {AccessLevel} for user {Username} in group {GroupId}",
        //            User.Identity?.Name,
        //            accessLevel,
        //            userId,
        //            groupId
        //        );

        //        TempData["Success"] = $"Access level updated to {accessLevel}.";
        //    }

        //    return RedirectToAction(nameof(ManageAccess), new { id = groupId });
        //}
        //[HttpPost]
        //[ValidateAntiForgeryToken]
        //public async Task<IActionResult> UpdateAccess(int groupId, string username, string accessLevel)
        //{
        //    await _repository.GrantUserAccessAsync(
        //        username,
        //        groupId,
        //        accessLevel,
        //        User.Identity?.Name ?? "Admin"
        //    );

        //    _logger.LogInformation(
        //        "User {AdminUsername} updated access level to {AccessLevel} for user {Username} in group {GroupId}",
        //        User.Identity?.Name,
        //        accessLevel,
        //        username,
        //        groupId
        //    );

        //    TempData["Success"] = $"Access level updated to {accessLevel}.";
        //    return RedirectToAction(nameof(ManageAccess), new { id = groupId });
        //}

        // POST: ScheduleGroup/RevokeAccess
        [HttpPost]
        [ValidateAntiForgeryToken]

        public async Task<IActionResult> RevokeAccess(int groupId, int userId)
        {
            var user = await _userService.GetUserByIdAsync(userId);

            await _repository.RevokeUserAccessAsync(userId, groupId);

            _logger.LogInformation(
                "User {AdminUsername} revoked access from user {UserId} for group {GroupId}",
                User.Identity?.Name,
                userId,
                groupId
            );

            TempData["Success"] = $"Access revoked from '{user?.DisplayName ?? user?.Username ?? "user"}'.";
            return RedirectToAction(nameof(ManageAccess), new { id = groupId });
        }
        //public async Task<IActionResult> RevokeAccess(int groupId, int userId)
        //{
        //    await _repository.RevokeUserAccessAsync(userId, groupId);

        //    _logger.LogInformation(
        //        "User {AdminUsername} revoked access from user {Username} for group {GroupId}",
        //        User.Identity?.Name,
        //        userId,
        //        groupId
        //    );

        //    TempData["Success"] = $"Access revoked from '{userId}'.";
        //    return RedirectToAction(nameof(ManageAccess), new { id = groupId });
        //}

        #endregion
    }
}