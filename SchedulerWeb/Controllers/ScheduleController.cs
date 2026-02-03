using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SchedulerWeb.Data;
using SchedulerWeb.Models;
using SchedulerWeb.Models.ViewModels;
using SchedulerWeb.Services;

namespace SchedulerWeb.Controllers
{
    [Authorize]
    public class ScheduleController : Controller
    {
        private readonly IScheduleRepository _repository;
        private readonly IUserService _userService;
        private readonly ILogger<ScheduleController> _logger;

        public ScheduleController(
            IScheduleRepository repository,
            IUserService userService,
            ILogger<ScheduleController> logger)
        {
            _repository = repository;
            _userService = userService;
            _logger = logger;
        }

        // Helper: require that an authenticated cookie user also exists in your local DB
        private async Task<AppUser?> RequireCurrentUserAsync()
        {
            var currentUser = await _userService.GetCurrentUserAsync();
            if (currentUser == null)
            {
                TempData["Error"] = "Användarkontot saknar konfiguration. Kontakta administratör.";
                // cookie exists but no local user row / mapping -> force logout-ish behavior
                return null;
            }
            return currentUser;
        }

        private async Task<bool> EnsureTenantAccessAsync(AppUser currentUser, int tenantId)
        {
            if (currentUser.IsAdmin) return true;
            //return await _userService.CanUserAccessTenantAsync(currentUser.Username, tenantId);
            return await _userService.CanUserAccessTenantAsync(currentUser.UserID, tenantId);
        }


        private async Task<bool> EnsureTenantEditAsync(AppUser currentUser, int tenantId)
        {
            if (currentUser.IsAdmin) return true;
            return await _userService.CanUserEditTenantAsync(currentUser.UserID, tenantId);
        }

        // GET: Schedule

        // GET: Schedule
        public async Task<IActionResult> Index(int? tenantId, string sortBy = "ScheduleName", string sortOrder = "asc")
        {
            var currentUser = await RequireCurrentUserAsync();
            if (currentUser == null)
                return RedirectToAction("Login", "Account");

            // Get user's accessible tenants
            var userTenants = currentUser.TenantAccess
                .Where(ta => ta.Tenant != null)
                .Select(ta => ta.Tenant!)
                .ToList();

            if (!userTenants.Any() && !currentUser.IsAdmin)
            {
                TempData["Error"] = "Du har inte åtkomst till några tenants. Vänligen kontakta en administratör.";
                ViewBag.Tenants = new List<Tenant>();
                ViewBag.CurrentUser = currentUser;
                ViewBag.SortBy = sortBy;
                ViewBag.SortOrder = sortOrder;
                return View(new List<ScheduleListItemViewModel>());
            }

            // Reuse last selected tenant from Session if not provided
            if (!tenantId.HasValue)
            {
                var sessionTenantId = HttpContext.Session.GetInt32("SelectedTenantID");
                if (sessionTenantId.HasValue)
                    tenantId = sessionTenantId.Value;
            }

            // If still no tenant selected -> show select tenant UI
            if (!tenantId.HasValue)
            {
                // Try to use default tenant
                tenantId = currentUser.DefaultTenantID;

                // If still no tenant, use first available tenant
                if (!tenantId.HasValue && userTenants.Any())
                {
                    tenantId = userTenants.First().TenantID;
                }

                // If admin and no tenant selected, get first tenant from all tenants
                if (!tenantId.HasValue && currentUser.IsAdmin)
                {
                    var allTenants = await _repository.GetAllTenantsAsync();
                    if (allTenants.Any())
                    {
                        tenantId = allTenants.First().TenantID;
                    }
                }
            }

            // Validate selected tenant against permissions
            if (!currentUser.IsAdmin && tenantId.HasValue && !userTenants.Any(t => t.TenantID == tenantId.Value))
            {
                TempData["Error"] = "Du saknar behörighet för denna tenant.";
                tenantId = currentUser.DefaultTenantID;

                // If still not valid, fallback to first tenant
                if (tenantId == null || !userTenants.Any(t => t.TenantID == tenantId.Value))
                    tenantId = userTenants.FirstOrDefault()?.TenantID;
            }

            if (!tenantId.HasValue)
            {
                TempData["Info"] = "Vänligen välj en tenant för att visa scheman.";
                ViewBag.Tenants = currentUser.IsAdmin
                    ? await _repository.GetAllTenantsAsync()
                    : userTenants;
                ViewBag.SelectedTenantId = null;
                ViewBag.CurrentUser = currentUser;
                ViewBag.SortBy = sortBy;
                ViewBag.SortOrder = sortOrder;
                HttpContext.Session.Remove("SelectedTenantID");
                return View(new List<ScheduleListItemViewModel>());
            }

            // Store selected tenant in session
            HttpContext.Session.SetInt32("SelectedTenantID", tenantId.Value);

            // ===== THIS IS THE KEY FIX =====
            // Get schedules filtered by user's group access
            // Get schedules filtered by user's group access
            List<Schedule> schedules;

            if (currentUser.IsAdmin)
            {
                // Admins see ALL schedules for the tenant
                schedules = (await _repository.GetAllSchedulesAsync(tenantId)).ToList();
            }
            else
            {
                // Non-admins see schedules from their assigned groups + ungrouped schedules
                schedules = (await _repository.GetUserAccessibleSchedulesAsync(currentUser.UserID, tenantId.Value)).ToList();
            }
            // ===== END FIX =====

            var scheduleIds = schedules.Select(s => s.ScheduleID).ToList();

            // Load group names and statuses in bulk (parallel for better performance)
            var groupsTask = _repository.GetScheduleGroupNamesBulkAsync(scheduleIds);
            var statusesTask = _repository.GetScheduleStatusesBulkAsync(scheduleIds, DateTime.Now);

            await Task.WhenAll(groupsTask, statusesTask);

            var groupsDict = await groupsTask;
            var statusesDict = await statusesTask;

            // Create view models with group and status information
            var viewModels = schedules.Select(s => new ScheduleListItemViewModel
            {
                Schedule = s,
                GroupNames = groupsDict.ContainsKey(s.ScheduleID)
                    ? groupsDict[s.ScheduleID]
                    : new List<string>(),
                Status = statusesDict.ContainsKey(s.ScheduleID)
                    ? statusesDict[s.ScheduleID]
                    : "Unknown"
            }).ToList();

            // Apply sorting
            viewModels = sortBy.ToLower() switch
            {
                "scheduleid" => sortOrder == "desc"
                    ? viewModels.OrderByDescending(s => s.Schedule.ScheduleID).ToList()
                    : viewModels.OrderBy(s => s.Schedule.ScheduleID).ToList(),
                "schedulename" => sortOrder == "desc"
                    ? viewModels.OrderByDescending(s => s.Schedule.ScheduleName).ToList()
                    : viewModels.OrderBy(s => s.Schedule.ScheduleName).ToList(),
                "description" => sortOrder == "desc"
                    ? viewModels.OrderByDescending(s => s.Schedule.Description ?? "").ToList()
                    : viewModels.OrderBy(s => s.Schedule.Description ?? "").ToList(),
                "status" => sortOrder == "desc"
                    ? viewModels.OrderByDescending(s => s.Status).ToList()
                    : viewModels.OrderBy(s => s.Status).ToList(),
                "modifieddate" => sortOrder == "desc"
                    ? viewModels.OrderByDescending(s => s.Schedule.ModifiedDate).ToList()
                    : viewModels.OrderBy(s => s.Schedule.ModifiedDate).ToList(),
                "groups" => sortOrder == "desc"
                    ? viewModels.OrderByDescending(s => s.GroupsDisplay).ToList()
                    : viewModels.OrderBy(s => s.GroupsDisplay).ToList(),
                _ => viewModels.OrderBy(s => s.Schedule.ScheduleName).ToList()
            };

            ViewBag.Tenants = currentUser.IsAdmin
                ? await _repository.GetAllTenantsAsync()
                : userTenants;
            ViewBag.SelectedTenantId = tenantId;
            ViewBag.CurrentUser = currentUser;
            ViewBag.SortBy = sortBy;
            ViewBag.SortOrder = sortOrder;

            return View(viewModels);
        }

        //public async Task<IActionResult> Index(int? tenantId, string sortBy = "ScheduleName", string sortOrder = "asc")
        //{
        //    var currentUser = await RequireCurrentUserAsync();
        //    if (currentUser == null)
        //        return RedirectToAction("Login", "Account");

        //    // Get user's accessible tenants
        //    var userTenants = currentUser.TenantAccess
        //        .Where(ta => ta.Tenant != null)
        //        .Select(ta => ta.Tenant!)
        //        .ToList();

        //    if (!userTenants.Any() && !currentUser.IsAdmin)
        //    {
        //        TempData["Error"] = "You do not have access to any tenants. Please contact an administrator.";
        //        ViewBag.Tenants = new List<Tenant>();
        //        ViewBag.CurrentUser = currentUser;
        //        ViewBag.SortBy = sortBy;
        //        ViewBag.SortOrder = sortOrder;
        //        return View(new List<ScheduleListItemViewModel>());
        //    }

        //    // Reuse last selected tenant from Session if not provided
        //    if (!tenantId.HasValue)
        //    {
        //        var sessionTenantId = HttpContext.Session.GetInt32("SelectedTenantID");
        //        if (sessionTenantId.HasValue)
        //            tenantId = sessionTenantId.Value;
        //    }

        //    // If still no tenant selected -> show select tenant UI
        //    if (!tenantId.HasValue)
        //    {
        //        // Try to use default tenant
        //        tenantId = currentUser.DefaultTenantID;

        //        // If still no tenant, use first available tenant
        //        if (!tenantId.HasValue && userTenants.Any())
        //        {
        //            tenantId = userTenants.First().TenantID;
        //        }

        //        // If admin and no tenant selected, get first tenant from all tenants
        //        if (!tenantId.HasValue && currentUser.IsAdmin)
        //        {
        //            var allTenants = await _repository.GetAllTenantsAsync();
        //            if (allTenants.Any())
        //            {
        //                tenantId = allTenants.First().TenantID;
        //            }
        //        }
        //    }

        //    // Validate selected tenant against permissions
        //    if (!currentUser.IsAdmin && tenantId.HasValue && !userTenants.Any(t => t.TenantID == tenantId.Value))
        //    {
        //        TempData["Error"] = "You do not have access to this tenant.";
        //        tenantId = currentUser.DefaultTenantID;

        //        // If still not valid, fallback to first tenant
        //        if (tenantId == null || !userTenants.Any(t => t.TenantID == tenantId.Value))
        //            tenantId = userTenants.FirstOrDefault()?.TenantID;
        //    }

        //    if (!tenantId.HasValue)
        //    {
        //        TempData["Info"] = "Please select a tenant to view schedules.";
        //        ViewBag.Tenants = currentUser.IsAdmin
        //            ? await _repository.GetAllTenantsAsync()
        //            : userTenants;
        //        ViewBag.SelectedTenantId = null;
        //        ViewBag.CurrentUser = currentUser;
        //        ViewBag.SortBy = sortBy;
        //        ViewBag.SortOrder = sortOrder;
        //        HttpContext.Session.Remove("SelectedTenantID");
        //        return View(new List<ScheduleListItemViewModel>());
        //    }

        //    // Store selected tenant in session
        //    HttpContext.Session.SetInt32("SelectedTenantID", tenantId.Value);

        //    var schedules = await _repository.GetAllSchedulesAsync(tenantId);
        //    var scheduleIds = schedules.Select(s => s.ScheduleID).ToList();

        //    // Load group names and statuses in bulk (parallel for better performance)
        //    var groupsTask = _repository.GetScheduleGroupNamesBulkAsync(scheduleIds);
        //    var statusesTask = _repository.GetScheduleStatusesBulkAsync(scheduleIds, DateTime.Now);

        //    await Task.WhenAll(groupsTask, statusesTask);

        //    var groupsDict = await groupsTask;
        //    var statusesDict = await statusesTask;

        //    // Create view models with group and status information
        //    var viewModels = schedules.Select(s => new ScheduleListItemViewModel
        //    {
        //        Schedule = s,
        //        GroupNames = groupsDict.ContainsKey(s.ScheduleID)
        //            ? groupsDict[s.ScheduleID]
        //            : new List<string>(),
        //        Status = statusesDict.ContainsKey(s.ScheduleID)
        //            ? statusesDict[s.ScheduleID]
        //            : "Unknown"
        //    }).ToList();

        //    // Apply sorting
        //    viewModels = sortBy.ToLower() switch
        //    {
        //        "scheduleid" => sortOrder == "desc"
        //            ? viewModels.OrderByDescending(s => s.Schedule.ScheduleID).ToList()
        //            : viewModels.OrderBy(s => s.Schedule.ScheduleID).ToList(),
        //        "schedulename" => sortOrder == "desc"
        //            ? viewModels.OrderByDescending(s => s.Schedule.ScheduleName).ToList()
        //            : viewModels.OrderBy(s => s.Schedule.ScheduleName).ToList(),
        //        "description" => sortOrder == "desc"
        //            ? viewModels.OrderByDescending(s => s.Schedule.Description ?? "").ToList()
        //            : viewModels.OrderBy(s => s.Schedule.Description ?? "").ToList(),
        //        "status" => sortOrder == "desc"
        //            ? viewModels.OrderByDescending(s => s.Status).ToList()
        //            : viewModels.OrderBy(s => s.Status).ToList(),
        //        "modifieddate" => sortOrder == "desc"
        //            ? viewModels.OrderByDescending(s => s.Schedule.ModifiedDate).ToList()
        //            : viewModels.OrderBy(s => s.Schedule.ModifiedDate).ToList(),
        //        "groups" => sortOrder == "desc"
        //            ? viewModels.OrderByDescending(s => s.GroupsDisplay).ToList()
        //            : viewModels.OrderBy(s => s.GroupsDisplay).ToList(),
        //        _ => viewModels.OrderBy(s => s.Schedule.ScheduleName).ToList()
        //    };

        //    ViewBag.Tenants = currentUser.IsAdmin
        //        ? await _repository.GetAllTenantsAsync()
        //        : userTenants;
        //    ViewBag.SelectedTenantId = tenantId;
        //    ViewBag.CurrentUser = currentUser;
        //    ViewBag.SortBy = sortBy;
        //    ViewBag.SortOrder = sortOrder;

        //    return View(viewModels);
        //}
        //public async Task<IActionResult> Index(int? tenantId)
        //{
        //    var currentUser = await RequireCurrentUserAsync();
        //    if (currentUser == null)
        //        return RedirectToAction("Login", "Account");

        //    // Get user's accessible tenants
        //    var userTenants = currentUser.TenantAccess
        //        .Where(ta => ta.Tenant != null)
        //        .Select(ta => ta.Tenant!)
        //        .ToList();

        //    if (!userTenants.Any() && !currentUser.IsAdmin)
        //    {
        //        TempData["Error"] = "You do not have access to any tenants. Please contact an administrator.";
        //        ViewBag.Tenants = new List<Tenant>();
        //        ViewBag.CurrentUser = currentUser;
        //        return View(new List<Schedule>());
        //    }

        //    // Reuse last selected tenant from Session if not provided
        //    if (!tenantId.HasValue)
        //    {
        //        var sessionTenantId = HttpContext.Session.GetInt32("SelectedTenantID");
        //        if (sessionTenantId.HasValue)
        //            tenantId = sessionTenantId.Value;
        //    }

        //    // If still no tenant selected -> show select tenant UI
        //    if (!tenantId.HasValue)
        //    {
        //        // Try to use default tenant
        //        tenantId = currentUser.DefaultTenantID;

        //        // If still no tenant, use first available tenant
        //        if (!tenantId.HasValue && userTenants.Any())
        //        {
        //            tenantId = userTenants.First().TenantID;
        //        }

        //        // If admin and no tenant selected, get first tenant from all tenants
        //        if (!tenantId.HasValue && currentUser.IsAdmin)
        //        {
        //            var allTenants = await _repository.GetAllTenantsAsync();
        //            if (allTenants.Any())
        //            {
        //                tenantId = allTenants.First().TenantID;
        //            }
        //        }
        //    }

        //    // Validate selected tenant against permissions
        //    if (!currentUser.IsAdmin && tenantId.HasValue && !userTenants.Any(t => t.TenantID == tenantId.Value))
        //    {
        //        TempData["Error"] = "You do not have access to this tenant.";
        //        tenantId = currentUser.DefaultTenantID;

        //        // If still not valid, fallback to first tenant
        //        if (tenantId == null || !userTenants.Any(t => t.TenantID == tenantId.Value))
        //            tenantId = userTenants.FirstOrDefault()?.TenantID;
        //    }

        //    if (!tenantId.HasValue)
        //    {
        //        TempData["Info"] = "Please select a tenant to view schedules.";
        //        ViewBag.Tenants = currentUser.IsAdmin
        //            ? await _repository.GetAllTenantsAsync()
        //            : userTenants;
        //        ViewBag.SelectedTenantId = null;
        //        ViewBag.CurrentUser = currentUser;
        //        HttpContext.Session.Remove("SelectedTenantID");
        //        return View(new List<Schedule>());
        //    }

        //    // Store selected tenant in session
        //    HttpContext.Session.SetInt32("SelectedTenantID", tenantId.Value);

        //    var schedules = await _repository.GetAllSchedulesAsync(tenantId);

        //    ViewBag.Tenants = currentUser.IsAdmin
        //        ? await _repository.GetAllTenantsAsync()
        //        : userTenants;
        //    ViewBag.SelectedTenantId = tenantId;
        //    ViewBag.CurrentUser = currentUser;

        //    return View(schedules);
        //}

        // GET: Schedule/Details/5
        public async Task<IActionResult> Details(int id)
        {
            var currentUser = await RequireCurrentUserAsync();
            if (currentUser == null)
                return RedirectToAction("Login", "Account");

            var schedule = await _repository.GetScheduleByIdAsync(id);
            if (schedule == null) return NotFound();

            // ALWAYS enforce tenant access (even if user lookup changes later)
            if (!await EnsureTenantAccessAsync(currentUser, schedule.TenantID))
            {
                TempData["Error"] = "Du saknar behörighet för det här schemat.";
                return RedirectToAction(nameof(Index));
            }

            var viewModel = new ScheduleViewModel
            {
                Schedule = schedule,
                WeeklyHours = await _repository.GetOpeningHoursAsync(id),
                UpcomingExceptions = await _repository.GetExceptionsAsync(id, DateTime.Now, DateTime.Now.AddMonths(3))
            };

            //ViewBag.CanEdit = await EnsureTenantEditAsync(currentUser, schedule.TenantID);
            ViewBag.CanEdit = await CanUserEditScheduleAsync(currentUser, id);

            // Optional: keep tenant sticky when browsing details
            HttpContext.Session.SetInt32("SelectedTenantID", schedule.TenantID);

            return View(viewModel);
        }

        /// Check if user can edit a specific schedule (either via tenant edit rights OR group access)
        /// </summary>
        private async Task<bool> CanUserEditScheduleAsync(AppUser currentUser, int scheduleId)
        {
            // Admins can edit everything
            if (currentUser.IsAdmin)
                return true;

            // Get the schedule to check tenant
            var schedule = await _repository.GetScheduleByIdAsync(scheduleId);
            if (schedule == null)
                return false;

            // Check if user can edit this tenant (CanEdit flag)
            var canEditTenant = await _userService.CanUserEditTenantAsync(currentUser.UserID, schedule.TenantID);
            if (!canEditTenant)
                return false;  // User doesn't have CanEdit for this tenant

            // Check if user can edit via group access
            return await _repository.CanUserEditScheduleViaGroupAsync(currentUser.UserID, scheduleId);
        }

        // GET: Schedule/Create
        public async Task<IActionResult> Create()
        {
            var currentUser = await RequireCurrentUserAsync();
            if (currentUser == null)
                return RedirectToAction("Login", "Account");

            List<Tenant> editableTenants;
            if (currentUser.IsAdmin)
            {
                editableTenants = await _repository.GetAllTenantsAsync();
            }
            else
            {
                editableTenants = currentUser.TenantAccess
                    .Where(ta => ta.CanEdit && ta.Tenant != null)
                    .Select(ta => ta.Tenant!)
                    .ToList();
            }

            if (!editableTenants.Any())
            {
                TempData["Error"] = "Du har inte behörighet att skapa scheman.";
                return RedirectToAction(nameof(Index));
            }

            ViewBag.Tenants = editableTenants;
            ViewBag.CurrentUser = currentUser;

            var selectedTenantId = HttpContext.Session.GetInt32("SelectedTenantID") ?? currentUser.DefaultTenantID;
            ViewBag.SelectedTenantId = selectedTenantId;

            return View();
        }

        // POST: Schedule/Create
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(Schedule schedule)
        {
            var currentUser = await RequireCurrentUserAsync();
            if (currentUser == null)
                return RedirectToAction("Login", "Account");

            if (!await EnsureTenantEditAsync(currentUser, schedule.TenantID))
            {
                TempData["Error"] = "Du har inte behörighet att skapa schema i det här tenanten.";
                return RedirectToAction(nameof(Index));
            }

            if (ModelState.IsValid)
            {
                schedule.CreatedBy = currentUser.Username;
                schedule.CreatedDate = DateTime.Now;
                schedule.ModifiedDate = DateTime.Now;

                var scheduleId = await _repository.CreateScheduleAsync(schedule);

                var defaultHours = new List<OpeningHours>();
                for (int day = 0; day <= 6; day++)
                {
                    if (day >= 1 && day <= 5)
                    {
                        defaultHours.Add(new OpeningHours
                        {
                            ScheduleID = scheduleId,
                            DayOfWeek = day,
                            Period1_StartTime = new TimeSpan(8, 0, 0),
                            Period1_EndTime = new TimeSpan(17, 0, 0),
                            Period2_StartTime = null,
                            Period2_EndTime = null,
                            IsClosed = false
                        });
                    }
                    else
                    {
                        defaultHours.Add(new OpeningHours
                        {
                            ScheduleID = scheduleId,
                            DayOfWeek = day,
                            IsClosed = true
                        });
                    }
                }

                await _repository.SaveOpeningHoursAsync(scheduleId, defaultHours);

                TempData["Success"] = $"Schema '{schedule.ScheduleName}' Skapades.";
                return RedirectToAction(nameof(Details), new { id = scheduleId });
            }

            ViewBag.Tenants = currentUser.IsAdmin
                ? await _repository.GetAllTenantsAsync()
                : currentUser.TenantAccess.Where(ta => ta.CanEdit && ta.Tenant != null).Select(ta => ta.Tenant!).ToList();

            ViewBag.CurrentUser = currentUser;

            return View(schedule);
        }

        // GET: Schedule/GetOpeningHoursJson/5
        [HttpGet]
        public async Task<IActionResult> GetOpeningHoursJson(int id)
        {
            var currentUser = await RequireCurrentUserAsync();
            if (currentUser == null)
                return Unauthorized();

            var schedule = await _repository.GetScheduleByIdAsync(id);
            if (schedule == null) return NotFound();

            if (!await EnsureTenantAccessAsync(currentUser, schedule.TenantID))
                return Forbid();

            var hours = await _repository.GetOpeningHoursAsync(id);

            var result = hours.Select(h => new
            {
                dayOfWeek = h.DayOfWeek,
                period1_StartTime = h.Period1_StartTime?.ToString(@"hh\:mm"),
                period1_EndTime = h.Period1_EndTime?.ToString(@"hh\:mm"),
                period2_StartTime = h.Period2_StartTime?.ToString(@"hh\:mm"),
                period2_EndTime = h.Period2_EndTime?.ToString(@"hh\:mm"),
                period3_StartTime = h.Period3_StartTime?.ToString(@"hh\:mm"),
                period3_EndTime = h.Period3_EndTime?.ToString(@"hh\:mm"),
                period4_StartTime = h.Period4_StartTime?.ToString(@"hh\:mm"),
                period4_EndTime = h.Period4_EndTime?.ToString(@"hh\:mm"),
                isClosed = h.IsClosed
            });

            return Json(result);
        }

        // GET: Schedule/Edit/5
        public async Task<IActionResult> Edit(int id)
        {
            var currentUser = await RequireCurrentUserAsync();
            if (currentUser == null)
                return RedirectToAction("Login", "Account");

            var schedule = await _repository.GetScheduleByIdAsync(id);
            if (schedule == null) return NotFound();

            if (!await CanUserEditScheduleAsync(currentUser, id))
            {
                TempData["Error"] = "Du har inte behörighet att ändra det här schemat.";
                return RedirectToAction(nameof(Details), new { id });
            }
            //if (!await EnsureTenantEditAsync(currentUser, schedule.TenantID))
            //{
            //    TempData["Error"] = "You do not have permission to edit this schedule.";
            //    return RedirectToAction(nameof(Details), new { id });
            //}

            ViewBag.Tenants = await _repository.GetAllTenantsAsync();
            ViewBag.CurrentUser = currentUser;

            return View(schedule);
        }

        // POST: Schedule/Edit/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(int id, Schedule schedule)
        {
            if (id != schedule.ScheduleID) return NotFound();

            var currentUser = await RequireCurrentUserAsync();
            if (currentUser == null)
                return RedirectToAction("Login", "Account");

            var existingSchedule = await _repository.GetScheduleByIdAsync(id);
            if (existingSchedule == null) return NotFound();

            if (!await CanUserEditScheduleAsync(currentUser, id))
            {
                TempData["Error"] = "Du har inte behörighet att ändra det här schemat.";
                return RedirectToAction(nameof(Details), new { id });
            }
            //if (!await EnsureTenantEditAsync(currentUser, existingSchedule.TenantID))
            //{
            //    TempData["Error"] = "You do not have permission to edit this schedule.";
            //    return RedirectToAction(nameof(Details), new { id });
            //}

            if (ModelState.IsValid)
            {
                schedule.ModifiedBy = currentUser.Username;
                schedule.ModifiedDate = DateTime.Now;

                await _repository.UpdateScheduleAsync(schedule);
                TempData["Success"] = "Schemat updaterades.";
                return RedirectToAction(nameof(Details), new { id = schedule.ScheduleID });
            }

            ViewBag.Tenants = await _repository.GetAllTenantsAsync();
            ViewBag.CurrentUser = currentUser;
            return View(schedule);
        }

        // GET: Schedule/Delete/5
        public async Task<IActionResult> Delete(int id)
        {
            var currentUser = await RequireCurrentUserAsync();
            if (currentUser == null)
                return RedirectToAction("Login", "Account");

            var schedule = await _repository.GetScheduleByIdAsync(id);
            if (schedule == null) return NotFound();

            if (!await CanUserEditScheduleAsync(currentUser, id))
            {
                TempData["Error"] = "Du har inte behörighet att ta bort det här schemat.";
                return RedirectToAction(nameof(Details), new { id });
            }

            //if (!await EnsureTenantEditAsync(currentUser, schedule.TenantID))
            //{
            //    TempData["Error"] = "You do not have permission to delete this schedule.";
            //    return RedirectToAction(nameof(Details), new { id });
            //}

            return View(schedule);
        }

        // POST: Schedule/Delete/5
        [HttpPost, ActionName("Delete")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteConfirmed(int id)
        {
            var currentUser = await RequireCurrentUserAsync();
            if (currentUser == null)
                return RedirectToAction("Login", "Account");

            var schedule = await _repository.GetScheduleByIdAsync(id);
            if (schedule == null) return NotFound();

            if (!await CanUserEditScheduleAsync(currentUser, id))
            {
                TempData["Error"] = "Du saknar behörighet för att radera detta schema.";
                return RedirectToAction(nameof(Index));
            }
            //if (!await EnsureTenantEditAsync(currentUser, schedule.TenantID))
            //{
            //    TempData["Error"] = "You do not have permission to delete this schedule.";
            //    return RedirectToAction(nameof(Index));
            //}

            await _repository.DeleteScheduleAsync(id);
            TempData["Success"] = $"Schema '{schedule.ScheduleName}' borttaget.";
            return RedirectToAction(nameof(Index));
        }

        // GET: Schedule/Calendar/5
        public async Task<IActionResult> Calendar(int id)
        {
            var currentUser = await RequireCurrentUserAsync();
            if (currentUser == null)
                return RedirectToAction("Login", "Account");

            var schedule = await _repository.GetScheduleByIdAsync(id);
            if (schedule == null) return NotFound();

            if (!await EnsureTenantAccessAsync(currentUser, schedule.TenantID))
            {
                TempData["Error"] = "Du saknar behörighet för det här schemat.";
                return RedirectToAction(nameof(Index));
            }

            ViewBag.Schedule = schedule;
            //ViewBag.CanEdit = await EnsureTenantEditAsync(currentUser, schedule.TenantID);
            ViewBag.CanEdit = await CanUserEditScheduleAsync(currentUser, id);

            HttpContext.Session.SetInt32("SelectedTenantID", schedule.TenantID);

            return View();
        }

        // Add this method to your ScheduleController.cs

        // GET: Schedule/GetScheduleStatusJson/5
        [HttpGet]
        public async Task<IActionResult> GetScheduleStatusJson(int id)
        {
            var currentUser = await RequireCurrentUserAsync();
            if (currentUser == null)
                return Unauthorized();

            var schedule = await _repository.GetScheduleByIdAsync(id);
            if (schedule == null) return NotFound();

            if (!await EnsureTenantAccessAsync(currentUser, schedule.TenantID))
                return Forbid();

            var status = await _repository.GetScheduleStatusAsync(id, DateTime.Now);

            return Json(new
            {
                status = status.Status,
                message = status.Message,
                checkedDateTime = status.CheckedDateTime.ToString("yyyy-MM-dd HH:mm:ss")
            });
        }

        // GET: Schedule/OpeningHours/5
        public async Task<IActionResult> OpeningHours(int id)
        {
            var currentUser = await RequireCurrentUserAsync();
            if (currentUser == null)
                return RedirectToAction("Login", "Account");

            var schedule = await _repository.GetScheduleByIdAsync(id);
            if (schedule == null) return NotFound();

            if (!await EnsureTenantAccessAsync(currentUser, schedule.TenantID))
            {
                TempData["Error"] = "Du saknar behörighet för det här schemat.";
                return RedirectToAction(nameof(Index));
            }

            var hours = await _repository.GetOpeningHoursAsync(id);

            for (int day = 0; day <= 6; day++)
            {
                if (!hours.Any(h => h.DayOfWeek == day))
                {
                    hours.Add(new OpeningHours
                    {
                        ScheduleID = id,
                        DayOfWeek = day,
                        IsClosed = true
                    });
                }
            }

            //hours = hours.OrderBy(h => h.DayOfWeek).ToList();
            hours = hours.OrderBy(h => h.DayOfWeek == 0 ? 7 : h.DayOfWeek).ToList();

            ViewBag.Schedule = schedule;
            //ViewBag.CanEdit = await EnsureTenantEditAsync(currentUser, schedule.TenantID);
            ViewBag.CanEdit = await CanUserEditScheduleAsync(currentUser, id);

            HttpContext.Session.SetInt32("SelectedTenantID", schedule.TenantID);

            return View(hours);
        }

        // POST: Schedule/SaveOpeningHours

        // ============================================================================
        // FIXED SaveOpeningHours - Handles unchecked checkboxes properly
        // Add this to ScheduleController.cs
        // ============================================================================

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SaveOpeningHours(int scheduleId, List<OpeningHours> hours)
        {
            var currentUser = await RequireCurrentUserAsync();
            if (currentUser == null)
                return RedirectToAction("Login", "Account");

            var schedule = await _repository.GetScheduleByIdAsync(scheduleId);
            if (schedule == null) return NotFound();

            if (!await EnsureTenantEditAsync(currentUser, schedule.TenantID))
            {
                TempData["Error"] = "You do not have permission to edit this schedule.";
                return RedirectToAction(nameof(Details), new { id = scheduleId });
            }

            if (ModelState.IsValid)
            {
                // ✅ FIX: Handle unchecked checkboxes
                // When checkboxes are unchecked, they don't post any value
                // We need to check the Request.Form to see if they were present

                for (int i = 0; i < hours.Count; i++)
                {
                    hours[i].ScheduleID = scheduleId;

                    // ✅ FIX: Handle ClearCall checkbox
                    // If the key exists in form, use its value; otherwise it's unchecked (false)
                    var clearCallKey = $"hours[{i}].ClearCall";
                    hours[i].ClearCall = Request.Form.ContainsKey(clearCallKey) &&
                                         Request.Form[clearCallKey].ToString().Contains("true");

                    // ✅ FIX: Handle Closed1_ClearCall checkbox
                    var closed1Key = $"hours[{i}].Closed1_ClearCall";
                    if (Request.Form.ContainsKey(closed1Key))
                    {
                        hours[i].Closed1_ClearCall = Request.Form[closed1Key].ToString().Contains("true");
                    }
                    else
                    {
                        hours[i].Closed1_ClearCall = false; // ✅ FIXED: Save false instead of null
                    }

                    // ✅ FIX: Handle Closed2_ClearCall checkbox
                    var closed2Key = $"hours[{i}].Closed2_ClearCall";
                    if (Request.Form.ContainsKey(closed2Key))
                    {
                        hours[i].Closed2_ClearCall = Request.Form[closed2Key].ToString().Contains("true");
                    }
                    else
                    {
                        hours[i].Closed2_ClearCall = false; // ✅ FIXED: Save false instead of null
                    }

                    // ✅ FIX: Handle Closed3_ClearCall checkbox
                    var closed3Key = $"hours[{i}].Closed3_ClearCall";
                    if (Request.Form.ContainsKey(closed3Key))
                    {
                        hours[i].Closed3_ClearCall = Request.Form[closed3Key].ToString().Contains("true");
                    }
                    else
                    {
                        hours[i].Closed3_ClearCall = false; // ✅ FIXED: Save false instead of null
                    }
                }

                //await _repository.SaveOpeningHoursAsync(scheduleId, hours);
                await _repository.SaveOpeningHoursAsync(scheduleId, hours, currentUser.Username);
                TempData["Success"] = "Opening hours updated successfully!";
                return RedirectToAction(nameof(Details), new { id = scheduleId });
            }

            return RedirectToAction(nameof(OpeningHours), new { id = scheduleId });
        }

        //[HttpPost]
        //[ValidateAntiForgeryToken]
        //public async Task<IActionResult> SaveOpeningHours(int scheduleId, List<OpeningHours> hours)
        //{
        //    var currentUser = await RequireCurrentUserAsync();
        //    if (currentUser == null)
        //        return RedirectToAction("Login", "Account");

        //    var schedule = await _repository.GetScheduleByIdAsync(scheduleId);
        //    if (schedule == null) return NotFound();

        //    if (!await EnsureTenantEditAsync(currentUser, schedule.TenantID))
        //    {
        //        TempData["Error"] = "You do not have permission to edit this schedule.";
        //        return RedirectToAction(nameof(Details), new { id = scheduleId });
        //    }

        //    if (ModelState.IsValid)
        //    {
        //        // ✅ FIX: Handle unchecked checkboxes
        //        // When checkboxes are unchecked, they don't post any value
        //        // We need to check the Request.Form to see if they were present

        //        for (int i = 0; i < hours.Count; i++)
        //        {
        //            hours[i].ScheduleID = scheduleId;

        //            // ✅ FIX: Handle ClearCall checkbox
        //            // If the key exists in form, use its value; otherwise it's unchecked (false)
        //            var clearCallKey = $"hours[{i}].ClearCall";
        //            hours[i].ClearCall = Request.Form.ContainsKey(clearCallKey) &&
        //                                 Request.Form[clearCallKey].ToString().Contains("true");

        //            // ✅ FIX: Handle Closed1_ClearCall checkbox
        //            var closed1Key = $"hours[{i}].Closed1_ClearCall";
        //            if (Request.Form.ContainsKey(closed1Key))
        //            {
        //                hours[i].Closed1_ClearCall = Request.Form[closed1Key].ToString().Contains("true");
        //            }
        //            else
        //            {
        //                hours[i].Closed1_ClearCall = false; // or false if you prefer
        //            }

        //            // ✅ FIX: Handle Closed2_ClearCall checkbox
        //            var closed2Key = $"hours[{i}].Closed2_ClearCall";
        //            if (Request.Form.ContainsKey(closed2Key))
        //            {
        //                hours[i].Closed2_ClearCall = Request.Form[closed2Key].ToString().Contains("true");
        //            }
        //            else
        //            {
        //                hours[i].Closed2_ClearCall = false;
        //            }

        //            // ✅ FIX: Handle Closed3_ClearCall checkbox
        //            var closed3Key = $"hours[{i}].Closed3_ClearCall";
        //            if (Request.Form.ContainsKey(closed3Key))
        //            {
        //                hours[i].Closed3_ClearCall = Request.Form[closed3Key].ToString().Contains("true");
        //            }
        //            else
        //            {
        //                hours[i].Closed3_ClearCall = false;
        //            }
        //        }

        //        await _repository.SaveOpeningHoursAsync(scheduleId, hours);
        //        TempData["Success"] = "Opening hours updated successfully!";
        //        return RedirectToAction(nameof(Details), new { id = scheduleId });
        //    }

        //    return RedirectToAction(nameof(OpeningHours), new { id = scheduleId });
        //}


        //[HttpPost]
        //[ValidateAntiForgeryToken]
        //public async Task<IActionResult> SaveOpeningHours(int scheduleId, List<OpeningHours> hours)
        //{
        //    var currentUser = await RequireCurrentUserAsync();
        //    if (currentUser == null)
        //        return RedirectToAction("Login", "Account");

        //    var schedule = await _repository.GetScheduleByIdAsync(scheduleId);
        //    if (schedule == null) return NotFound();

        //    if (!await CanUserEditScheduleAsync(currentUser, scheduleId))
        //    {
        //        TempData["Error"] = "Du saknar behörighet att ändra detta schema.";
        //        return RedirectToAction(nameof(Details), new { id = scheduleId });
        //    }
        //    //if (!await EnsureTenantEditAsync(currentUser, schedule.TenantID))
        //    //{
        //    //    TempData["Error"] = "You do not have permission to edit this schedule.";
        //    //    return RedirectToAction(nameof(Details), new { id = scheduleId });
        //    //}

        //    if (ModelState.IsValid)
        //    {
        //        foreach (var hour in hours)
        //            hour.ScheduleID = scheduleId;

        //        //await _repository.SaveOpeningHoursAsync(scheduleId, hours);
        //        await _repository.SaveOpeningHoursAsync(scheduleId, hours, currentUser.Username);
        //        TempData["Success"] = "Öppettiderna har uppdaterats!";
        //        return RedirectToAction(nameof(Details), new { id = scheduleId });
        //    }

        //    return RedirectToAction(nameof(OpeningHours), new { id = scheduleId });
        //}

        // GET: Schedule/Status/5
        public async Task<IActionResult> Status(int id, DateTime? checkDateTime)
        {
            var currentUser = await RequireCurrentUserAsync();
            if (currentUser == null)
                return RedirectToAction("Login", "Account");

            var schedule = await _repository.GetScheduleByIdAsync(id);
            if (schedule == null) return NotFound();

            if (!await EnsureTenantAccessAsync(currentUser, schedule.TenantID))
            {
                TempData["Error"] = "Du saknar behörighet för det här schemat.";
                return RedirectToAction(nameof(Index));
            }

            var status = await _repository.GetScheduleStatusAsync(id, checkDateTime);

            ViewBag.Schedule = schedule;
            ViewBag.CheckDateTime = checkDateTime ?? DateTime.Now;

            HttpContext.Session.SetInt32("SelectedTenantID", schedule.TenantID);

            return View(status);
        }
    }
}






//using Microsoft.AspNetCore.Mvc;
//using SchedulerWeb.Data;
//using SchedulerWeb.Models;
//using SchedulerWeb.Models.ViewModels;
//using SchedulerWeb.Services;
//using Microsoft.AspNetCore.Authorization;

//namespace SchedulerWeb.Controllers
//{

//    [Authorize]
//    public class ScheduleController : Controller
//    {
//        private readonly IScheduleRepository _repository;
//        private readonly IUserService _userService;
//        private readonly ILogger<ScheduleController> _logger;

//        public ScheduleController(
//            IScheduleRepository repository,
//            IUserService userService,
//            ILogger<ScheduleController> logger)
//        {
//            _repository = repository;
//            _userService = userService;
//            _logger = logger;
//        }

//        // GET: Schedule

//        // GET: Schedule
//        public async Task<IActionResult> Index(int? tenantId)
//        {
//            // Get current user and their permissions
//            var currentUser = await _userService.GetCurrentUserAsync();

//            if (currentUser == null)
//            {
//                TempData["Error"] = "Your user account is not configured. Please contact an administrator.";
//                return View(new List<Schedule>());
//            }

//            // Get user's accessible tenants
//            var userTenants = currentUser.TenantAccess
//                .Where(ta => ta.Tenant != null)
//                .Select(ta => ta.Tenant!)
//                .ToList();

//            // If user has no tenant access
//            if (!userTenants.Any() && !currentUser.IsAdmin)
//            {
//                TempData["Error"] = "You do not have access to any tenants. Please contact an administrator.";
//                ViewBag.Tenants = new List<Tenant>();
//                ViewBag.CurrentUser = currentUser;
//                return View(new List<Schedule>());
//            }

//            // ✅ FIX 1: If tenantId not provided, try to reuse the previously selected tenant from Session
//            if (!tenantId.HasValue)
//            {
//                var sessionTenantId = HttpContext.Session.GetInt32("SelectedTenantID");
//                if (sessionTenantId.HasValue)
//                {
//                    tenantId = sessionTenantId.Value;
//                }
//            }

//            // Validate selected tenant
//            if (tenantId.HasValue)
//            {
//                // Check if user can access this tenant
//                if (!currentUser.IsAdmin && !userTenants.Any(t => t.TenantID == tenantId.Value))
//                {
//                    TempData["Error"] = "You do not have access to this tenant.";
//                    tenantId = currentUser.DefaultTenantID;
//                }
//            }
//            else
//            {
//                // Still no tenant even after session fallback -> ask user to select
//                TempData["Error"] = "Please select a tenant.";
//                ViewBag.Tenants = currentUser.IsAdmin
//                    ? await _repository.GetAllTenantsAsync()
//                    : userTenants;
//                ViewBag.SelectedTenantId = null;
//                ViewBag.CurrentUser = currentUser;

//                // Optional: clear any old selection
//                HttpContext.Session.Remove("SelectedTenantID");

//                return View(new List<Schedule>());
//            }

//            // Store selected tenant in session
//            if (tenantId.HasValue)
//            {
//                HttpContext.Session.SetInt32("SelectedTenantID", tenantId.Value);
//            }

//            // Get schedules filtered by tenant
//            var schedules = await _repository.GetAllSchedulesAsync(tenantId);

//            // For non-admin users, only show tenants they have access to
//            ViewBag.Tenants = currentUser.IsAdmin
//                ? await _repository.GetAllTenantsAsync()
//                : userTenants;
//            ViewBag.SelectedTenantId = tenantId;
//            ViewBag.CurrentUser = currentUser;

//            return View(schedules);
//        }

//        //public async Task<IActionResult> Index(int? tenantId)
//        //{
//        //    // Get current user and their permissions
//        //    var currentUser = await _userService.GetCurrentUserAsync();

//        //    if (currentUser == null)
//        //    {
//        //        // User not in database - could auto-create or show access denied
//        //        TempData["Error"] = "Your user account is not configured. Please contact an administrator.";
//        //        return View(new List<Schedule>());
//        //    }

//        //    // Get user's accessible tenants
//        //    var userTenants = currentUser.TenantAccess
//        //        .Where(ta => ta.Tenant != null)
//        //        .Select(ta => ta.Tenant!)
//        //        .ToList();

//        //    // If user has no tenant access
//        //    if (!userTenants.Any() && !currentUser.IsAdmin)
//        //    {
//        //        TempData["Error"] = "You do not have access to any tenants. Please contact an administrator.";
//        //        ViewBag.Tenants = new List<Tenant>();
//        //        ViewBag.CurrentUser = currentUser;
//        //        return View(new List<Schedule>());
//        //    }

//        //    // Validate selected tenant
//        //    if (tenantId.HasValue)
//        //    {
//        //        // Check if user can access this tenant
//        //        if (!currentUser.IsAdmin && !userTenants.Any(t => t.TenantID == tenantId.Value))
//        //        {
//        //            TempData["Error"] = "You do not have access to this tenant.";
//        //            tenantId = currentUser.DefaultTenantID;
//        //        }
//        //    }
//        //    else
//        //    {
//        //        // Default to user's default tenant (or first one)
//        //        if (!tenantId.HasValue)
//        //        {
//        //            TempData["Error"] = "Please select a tenant.";
//        //            ViewBag.Tenants = currentUser.IsAdmin
//        //                ? await _repository.GetAllTenantsAsync()
//        //                : userTenants;
//        //            ViewBag.SelectedTenantId = null;
//        //            ViewBag.CurrentUser = currentUser;

//        //            return View(new List<Schedule>());
//        //        }

//        //    }

//        //    // Store selected tenant in session
//        //    if (tenantId.HasValue)
//        //    {
//        //        HttpContext.Session.SetInt32("SelectedTenantID", tenantId.Value);
//        //    }

//        //    // Get schedules filtered by tenant
//        //    var schedules = await _repository.GetAllSchedulesAsync(tenantId);

//        //    // For non-admin users, only show tenants they have access to
//        //    ViewBag.Tenants = currentUser.IsAdmin
//        //        ? await _repository.GetAllTenantsAsync()
//        //        : userTenants;
//        //    ViewBag.SelectedTenantId = tenantId;
//        //    ViewBag.CurrentUser = currentUser;

//        //    return View(schedules);
//        //}

//        // GET: Schedule/Details/5
//        public async Task<IActionResult> Details(int id)
//        {
//            var currentUser = await _userService.GetCurrentUserAsync();
//            var schedule = await _repository.GetScheduleByIdAsync(id);

//            if (schedule == null)
//            {
//                return NotFound();
//            }

//            // Check tenant access
//            if (currentUser != null && !currentUser.IsAdmin)
//            {
//                if (!await _userService.CanUserAccessTenantAsync(currentUser.Username, schedule.TenantID))
//                {
//                    TempData["Error"] = "You do not have access to this schedule.";
//                    return RedirectToAction(nameof(Index));
//                }
//            }

//            var viewModel = new ScheduleViewModel
//            {
//                Schedule = schedule,
//                WeeklyHours = await _repository.GetOpeningHoursAsync(id),
//                UpcomingExceptions = await _repository.GetExceptionsAsync(id, DateTime.Now, DateTime.Now.AddMonths(3))
//            };

//            ViewBag.CanEdit = currentUser?.IsAdmin == true ||
//                              await _userService.CanUserEditTenantAsync(currentUser?.Username ?? "", schedule.TenantID);

//            return View(viewModel);
//        }

//        // GET: Schedule/Create
//        public async Task<IActionResult> Create()
//        {
//            var currentUser = await _userService.GetCurrentUserAsync();

//            if (currentUser == null)
//            {
//                TempData["Error"] = "You must be logged in to create schedules.";
//                return RedirectToAction(nameof(Index));
//            }

//            // Get tenants user can edit
//            List<Tenant> editableTenants;
//            if (currentUser.IsAdmin)
//            {
//                editableTenants = await _repository.GetAllTenantsAsync();
//            }
//            else
//            {
//                editableTenants = currentUser.TenantAccess
//                    .Where(ta => ta.CanEdit && ta.Tenant != null)
//                    .Select(ta => ta.Tenant!)
//                    .ToList();
//            }

//            if (!editableTenants.Any())
//            {
//                TempData["Error"] = "You do not have permission to create schedules in any tenant.";
//                return RedirectToAction(nameof(Index));
//            }

//            ViewBag.Tenants = editableTenants;
//            ViewBag.CurrentUser = currentUser;

//            // Pre-select tenant from session or default
//            var selectedTenantId = HttpContext.Session.GetInt32("SelectedTenantID") ?? currentUser.DefaultTenantID;
//            ViewBag.SelectedTenantId = selectedTenantId;

//            return View();
//        }

//        // POST: Schedule/Create
//        [HttpPost]
//        [ValidateAntiForgeryToken]
//        public async Task<IActionResult> Create(Schedule schedule)
//        {
//            var currentUser = await _userService.GetCurrentUserAsync();

//            if (currentUser == null)
//            {
//                TempData["Error"] = "You must be logged in to create schedules.";
//                return RedirectToAction(nameof(Index));
//            }

//            // Verify user can edit this tenant
//            if (!currentUser.IsAdmin && !await _userService.CanUserEditTenantAsync(currentUser.Username, schedule.TenantID))
//            {
//                TempData["Error"] = "You do not have permission to create schedules in this tenant.";
//                return RedirectToAction(nameof(Index));
//            }

//            if (ModelState.IsValid)
//            {
//                schedule.CreatedBy = currentUser.Username;
//                schedule.CreatedDate = DateTime.Now;
//                schedule.ModifiedDate = DateTime.Now;

//                var scheduleId = await _repository.CreateScheduleAsync(schedule);

//                // Create default opening hours (Monday-Friday 08:00-17:00, closed weekends)
//                var defaultHours = new List<OpeningHours>();
//                for (int day = 0; day <= 6; day++)
//                {
//                    if (day >= 1 && day <= 5) // Monday-Friday
//                    {
//                        defaultHours.Add(new OpeningHours
//                        {
//                            ScheduleID = scheduleId,
//                            DayOfWeek = day,
//                            Period1_StartTime = new TimeSpan(8, 0, 0),
//                            Period1_EndTime = new TimeSpan(17, 0, 0),
//                            Period2_StartTime = null,
//                            Period2_EndTime = null,
//                            IsClosed = false
//                        });
//                    }
//                    else // Weekend
//                    {
//                        defaultHours.Add(new OpeningHours
//                        {
//                            ScheduleID = scheduleId,
//                            DayOfWeek = day,
//                            IsClosed = true
//                        });
//                    }
//                }

//                await _repository.SaveOpeningHoursAsync(scheduleId, defaultHours);

//                TempData["Success"] = $"Schedule '{schedule.ScheduleName}' created successfully.";
//                return RedirectToAction(nameof(Details), new { id = scheduleId });
//            }

//            // Reload tenants for the form
//            ViewBag.Tenants = currentUser.IsAdmin
//                ? await _repository.GetAllTenantsAsync()
//                : currentUser.TenantAccess.Where(ta => ta.CanEdit && ta.Tenant != null).Select(ta => ta.Tenant!).ToList();
//            ViewBag.CurrentUser = currentUser;

//            return View(schedule);
//        }

//        // GET: Schedule/GetOpeningHoursJson/5
//        [HttpGet]
//        public async Task<IActionResult> GetOpeningHoursJson(int id)
//        {
//            var hours = await _repository.GetOpeningHoursAsync(id);

//            var result = hours.Select(h => new
//            {
//                dayOfWeek = h.DayOfWeek,
//                period1_StartTime = h.Period1_StartTime?.ToString(@"hh\:mm"),
//                period1_EndTime = h.Period1_EndTime?.ToString(@"hh\:mm"),
//                period2_StartTime = h.Period2_StartTime?.ToString(@"hh\:mm"),
//                period2_EndTime = h.Period2_EndTime?.ToString(@"hh\:mm"),
//                isClosed = h.IsClosed
//            });

//            return Json(result);
//        }

//        // GET: Schedule/Edit/5
//        public async Task<IActionResult> Edit(int id)
//        {
//            var currentUser = await _userService.GetCurrentUserAsync();
//            var schedule = await _repository.GetScheduleByIdAsync(id);

//            if (schedule == null)
//            {
//                return NotFound();
//            }

//            // Check edit permission
//            if (currentUser != null && !currentUser.IsAdmin)
//            {
//                if (!await _userService.CanUserEditTenantAsync(currentUser.Username, schedule.TenantID))
//                {
//                    TempData["Error"] = "You do not have permission to edit this schedule.";
//                    return RedirectToAction(nameof(Details), new { id });
//                }
//            }

//            ViewBag.Tenants = await _repository.GetAllTenantsAsync();
//            ViewBag.CurrentUser = currentUser;

//            return View(schedule);
//        }

//        // POST: Schedule/Edit/5
//        [HttpPost]
//        [ValidateAntiForgeryToken]
//        public async Task<IActionResult> Edit(int id, Schedule schedule)
//        {
//            if (id != schedule.ScheduleID)
//            {
//                return NotFound();
//            }

//            var currentUser = await _userService.GetCurrentUserAsync();
//            var existingSchedule = await _repository.GetScheduleByIdAsync(id);

//            if (existingSchedule == null)
//            {
//                return NotFound();
//            }

//            // Check edit permission
//            if (currentUser != null && !currentUser.IsAdmin)
//            {
//                if (!await _userService.CanUserEditTenantAsync(currentUser.Username, existingSchedule.TenantID))
//                {
//                    TempData["Error"] = "You do not have permission to edit this schedule.";
//                    return RedirectToAction(nameof(Details), new { id });
//                }
//            }

//            if (ModelState.IsValid)
//            {
//                schedule.ModifiedBy = currentUser?.Username ?? "System";
//                schedule.ModifiedDate = DateTime.Now;

//                await _repository.UpdateScheduleAsync(schedule);
//                TempData["Success"] = "Schedule updated successfully.";
//                return RedirectToAction(nameof(Details), new { id = schedule.ScheduleID });
//            }

//            ViewBag.Tenants = await _repository.GetAllTenantsAsync();
//            ViewBag.CurrentUser = currentUser;
//            return View(schedule);
//        }

//        // GET: Schedule/Delete/5
//        public async Task<IActionResult> Delete(int id)
//        {
//            var currentUser = await _userService.GetCurrentUserAsync();
//            var schedule = await _repository.GetScheduleByIdAsync(id);

//            if (schedule == null)
//            {
//                return NotFound();
//            }

//            // Check edit permission (delete requires edit rights)
//            if (currentUser != null && !currentUser.IsAdmin)
//            {
//                if (!await _userService.CanUserEditTenantAsync(currentUser.Username, schedule.TenantID))
//                {
//                    TempData["Error"] = "You do not have permission to delete this schedule.";
//                    return RedirectToAction(nameof(Details), new { id });
//                }
//            }

//            return View(schedule);
//        }

//        // POST: Schedule/Delete/5
//        [HttpPost, ActionName("Delete")]
//        [ValidateAntiForgeryToken]
//        public async Task<IActionResult> DeleteConfirmed(int id)
//        {
//            var currentUser = await _userService.GetCurrentUserAsync();
//            var schedule = await _repository.GetScheduleByIdAsync(id);

//            if (schedule == null)
//            {
//                return NotFound();
//            }

//            // Check edit permission
//            if (currentUser != null && !currentUser.IsAdmin)
//            {
//                if (!await _userService.CanUserEditTenantAsync(currentUser.Username, schedule.TenantID))
//                {
//                    TempData["Error"] = "You do not have permission to delete this schedule.";
//                    return RedirectToAction(nameof(Index));
//                }
//            }

//            await _repository.DeleteScheduleAsync(id);
//            TempData["Success"] = $"Schedule '{schedule.ScheduleName}' deleted successfully.";
//            return RedirectToAction(nameof(Index));
//        }

//        // GET: Schedule/Calendar/5
//        public async Task<IActionResult> Calendar(int id)
//        {
//            var currentUser = await _userService.GetCurrentUserAsync();
//            var schedule = await _repository.GetScheduleByIdAsync(id);

//            if (schedule == null)
//            {
//                return NotFound();
//            }

//            // Check access
//            if (currentUser != null && !currentUser.IsAdmin)
//            {
//                if (!await _userService.CanUserAccessTenantAsync(currentUser.Username, schedule.TenantID))
//                {
//                    TempData["Error"] = "You do not have access to this schedule.";
//                    return RedirectToAction(nameof(Index));
//                }
//            }

//            ViewBag.Schedule = schedule;
//            ViewBag.CanEdit = currentUser?.IsAdmin == true ||
//                              await _userService.CanUserEditTenantAsync(currentUser?.Username ?? "", schedule.TenantID);

//            return View();
//        }

//        // GET: Schedule/OpeningHours/5
//        public async Task<IActionResult> OpeningHours(int id)
//        {
//            var currentUser = await _userService.GetCurrentUserAsync();
//            var schedule = await _repository.GetScheduleByIdAsync(id);

//            if (schedule == null)
//            {
//                return NotFound();
//            }

//            // Check access
//            if (currentUser != null && !currentUser.IsAdmin)
//            {
//                if (!await _userService.CanUserAccessTenantAsync(currentUser.Username, schedule.TenantID))
//                {
//                    TempData["Error"] = "You do not have access to this schedule.";
//                    return RedirectToAction(nameof(Index));
//                }
//            }

//            var hours = await _repository.GetOpeningHoursAsync(id);

//            // Ensure all 7 days are present
//            for (int day = 0; day <= 6; day++)
//            {
//                if (!hours.Any(h => h.DayOfWeek == day))
//                {
//                    hours.Add(new OpeningHours
//                    {
//                        ScheduleID = id,
//                        DayOfWeek = day,
//                        IsClosed = true
//                    });
//                }
//            }

//            hours = hours.OrderBy(h => h.DayOfWeek).ToList();

//            ViewBag.Schedule = schedule;
//            ViewBag.CanEdit = currentUser?.IsAdmin == true ||
//                              await _userService.CanUserEditTenantAsync(currentUser?.Username ?? "", schedule.TenantID);

//            return View(hours);
//        }

//        // POST: Schedule/SaveOpeningHours
//        [HttpPost]
//        [ValidateAntiForgeryToken]
//        public async Task<IActionResult> SaveOpeningHours(int scheduleId, List<OpeningHours> hours)
//        {
//            var currentUser = await _userService.GetCurrentUserAsync();
//            var schedule = await _repository.GetScheduleByIdAsync(scheduleId);

//            if (schedule == null)
//            {
//                return NotFound();
//            }

//            // Check edit permission
//            if (currentUser != null && !currentUser.IsAdmin)
//            {
//                if (!await _userService.CanUserEditTenantAsync(currentUser.Username, schedule.TenantID))
//                {
//                    TempData["Error"] = "You do not have permission to edit this schedule.";
//                    return RedirectToAction(nameof(Details), new { id = scheduleId });
//                }
//            }

//            if (ModelState.IsValid)
//            {
//                foreach (var hour in hours)
//                {
//                    hour.ScheduleID = scheduleId;
//                }

//                await _repository.SaveOpeningHoursAsync(scheduleId, hours);
//                TempData["Success"] = "Opening hours updated successfully!";
//                return RedirectToAction(nameof(Details), new { id = scheduleId });
//            }

//            return RedirectToAction(nameof(OpeningHours), new { id = scheduleId });
//        }

//        // GET: Schedule/Status/5
//        public async Task<IActionResult> Status(int id, DateTime? checkDateTime)
//        {
//            var currentUser = await _userService.GetCurrentUserAsync();
//            var schedule = await _repository.GetScheduleByIdAsync(id);

//            if (schedule == null)
//            {
//                return NotFound();
//            }

//            // Check access
//            if (currentUser != null && !currentUser.IsAdmin)
//            {
//                if (!await _userService.CanUserAccessTenantAsync(currentUser.Username, schedule.TenantID))
//                {
//                    TempData["Error"] = "You do not have access to this schedule.";
//                    return RedirectToAction(nameof(Index));
//                }
//            }

//            var status = await _repository.GetScheduleStatusAsync(id, checkDateTime);

//            ViewBag.Schedule = schedule;
//            ViewBag.CheckDateTime = checkDateTime ?? DateTime.Now;

//            return View(status);
//        }
//    }
//}


//using Microsoft.AspNetCore.Mvc;
//using SchedulerWeb.Data;
//using SchedulerWeb.Models;
//using SchedulerWeb.Models.ViewModels;

//namespace SchedulerWeb.Controllers
//{
//    public class ScheduleController : Controller
//    {
//        private readonly IScheduleRepository _repository;
//        private readonly ILogger<ScheduleController> _logger;

//        public ScheduleController(IScheduleRepository repository, ILogger<ScheduleController> logger)
//        {
//            _repository = repository;
//            _logger = logger;
//        }

//        // GET: Schedule
//        public async Task<IActionResult> Index(int? tenantId)
//        {
//            var schedules = await _repository.GetAllSchedulesAsync(tenantId);
//            ViewBag.Tenants = await _repository.GetAllTenantsAsync();
//            ViewBag.SelectedTenantId = tenantId;
//            return View(schedules);
//        }

//        // GET: Schedule/Details/5
//        public async Task<IActionResult> Details(int id)
//        {
//            var schedule = await _repository.GetScheduleByIdAsync(id);
//            if (schedule == null)
//            {
//                return NotFound();
//            }

//            var viewModel = new ScheduleViewModel
//            {
//                Schedule = schedule,
//                WeeklyHours = await _repository.GetOpeningHoursAsync(id),
//                UpcomingExceptions = await _repository.GetExceptionsAsync(id, DateTime.Now, DateTime.Now.AddMonths(3))
//            };

//            return View(viewModel);
//        }

//        // GET: Schedule/Create
//        public async Task<IActionResult> Create()
//        {
//            ViewBag.Tenants = await _repository.GetAllTenantsAsync();
//            return View();
//        }

//        // POST: Schedule/Create
//        [HttpPost]
//        [ValidateAntiForgeryToken]
//        public async Task<IActionResult> Create(Schedule schedule)
//        {
//            if (ModelState.IsValid)
//            {
//                schedule.CreatedBy = User.Identity?.Name ?? "System";
//                schedule.CreatedDate = DateTime.Now;
//                schedule.ModifiedDate = DateTime.Now;

//                var scheduleId = await _repository.CreateScheduleAsync(schedule);


//                // Create default opening hours (Monday-Friday 08:00-17:00, closed weekends)
//                var defaultHours = new List<OpeningHours>();
//                for (int day = 0; day <= 6; day++)
//                {
//                    if (day >= 1 && day <= 5) // Monday-Friday
//                    {
//                        defaultHours.Add(new OpeningHours
//                        {
//                            ScheduleID = scheduleId,
//                            DayOfWeek = day,
//                            Period1_StartTime = new TimeSpan(8, 0, 0),   // 08:00
//                            Period1_EndTime = new TimeSpan(17, 0, 0),     // 17:00
//                            Period2_StartTime = null,                     // No second period
//                            Period2_EndTime = null,
//                            IsClosed = false
//                        });
//                    }
//                    else // Weekend
//                    {
//                        defaultHours.Add(new OpeningHours
//                        {
//                            ScheduleID = scheduleId,
//                            DayOfWeek = day,
//                            IsClosed = true
//                        });
//                    }
//                }
//                //var defaultHours = new List<OpeningHours>();
//                //for (int day = 0; day <= 6; day++)
//                //{
//                //    if (day >= 1 && day <= 5) // Monday-Friday
//                //    {
//                //        defaultHours.Add(new OpeningHours
//                //        {
//                //            ScheduleID = scheduleId,
//                //            DayOfWeek = day,
//                //            Period1_StartTime = new TimeSpan(8, 0, 0),
//                //            Period1_EndTime = new TimeSpan(12, 0, 0),
//                //            Period2_StartTime = new TimeSpan(13, 0, 0),
//                //            Period2_EndTime = new TimeSpan(17, 0, 0),
//                //            IsClosed = false
//                //        });
//                //    }
//                //    else // Weekend
//                //    {
//                //        defaultHours.Add(new OpeningHours
//                //        {
//                //            ScheduleID = scheduleId,
//                //            DayOfWeek = day,
//                //            IsClosed = true
//                //        });
//                //    }
//                //}

//                await _repository.SaveOpeningHoursAsync(scheduleId, defaultHours);

//                return RedirectToAction(nameof(Details), new { id = scheduleId });
//            }

//            ViewBag.Tenants = await _repository.GetAllTenantsAsync();
//            return View(schedule);
//        }

//        // GET: Schedule/GetOpeningHoursJson/5
//        [HttpGet]
//        public async Task<IActionResult> GetOpeningHoursJson(int id)
//        {
//            var hours = await _repository.GetOpeningHoursAsync(id);

//            var result = hours.Select(h => new
//            {
//                dayOfWeek = h.DayOfWeek,
//                period1_StartTime = h.Period1_StartTime?.ToString(@"hh\:mm"),
//                period1_EndTime = h.Period1_EndTime?.ToString(@"hh\:mm"),
//                period2_StartTime = h.Period2_StartTime?.ToString(@"hh\:mm"),
//                period2_EndTime = h.Period2_EndTime?.ToString(@"hh\:mm"),
//                isClosed = h.IsClosed
//            });

//            return Json(result);
//        }

//        // GET: Schedule/Edit/5
//        public async Task<IActionResult> Edit(int id)
//        {
//            var schedule = await _repository.GetScheduleByIdAsync(id);
//            if (schedule == null)
//            {
//                return NotFound();
//            }

//            ViewBag.Tenants = await _repository.GetAllTenantsAsync();
//            return View(schedule);
//        }

//        // POST: Schedule/Edit/5
//        [HttpPost]
//        [ValidateAntiForgeryToken]
//        public async Task<IActionResult> Edit(int id, Schedule schedule)
//        {
//            if (id != schedule.ScheduleID)
//            {
//                return NotFound();
//            }

//            if (ModelState.IsValid)
//            {
//                schedule.ModifiedBy = User.Identity?.Name ?? "System";
//                schedule.ModifiedDate = DateTime.Now;

//                await _repository.UpdateScheduleAsync(schedule);
//                return RedirectToAction(nameof(Details), new { id = schedule.ScheduleID });
//            }

//            ViewBag.Tenants = await _repository.GetAllTenantsAsync();
//            return View(schedule);
//        }

//        // GET: Schedule/Delete/5
//        public async Task<IActionResult> Delete(int id)
//        {
//            var schedule = await _repository.GetScheduleByIdAsync(id);
//            if (schedule == null)
//            {
//                return NotFound();
//            }

//            return View(schedule);
//        }

//        // POST: Schedule/Delete/5
//        [HttpPost, ActionName("Delete")]
//        [ValidateAntiForgeryToken]
//        public async Task<IActionResult> DeleteConfirmed(int id)
//        {
//            await _repository.DeleteScheduleAsync(id);
//            return RedirectToAction(nameof(Index));
//        }

//        // GET: Schedule/Calendar/5
//        public async Task<IActionResult> Calendar(int id)
//        {
//            var schedule = await _repository.GetScheduleByIdAsync(id);
//            if (schedule == null)
//            {
//                return NotFound();
//            }

//            ViewBag.Schedule = schedule;
//            return View();
//        }

//        // GET: Schedule/OpeningHours/5
//        public async Task<IActionResult> OpeningHours(int id)
//        {
//            var schedule = await _repository.GetScheduleByIdAsync(id);
//            if (schedule == null)
//            {
//                return NotFound();
//            }

//            var hours = await _repository.GetOpeningHoursAsync(id);

//            // Ensure all 7 days are present
//            for (int day = 0; day <= 6; day++)
//            {
//                if (!hours.Any(h => h.DayOfWeek == day))
//                {
//                    hours.Add(new OpeningHours
//                    {
//                        ScheduleID = id,
//                        DayOfWeek = day,
//                        IsClosed = true
//                    });
//                }
//            }

//            hours = hours.OrderBy(h => h.DayOfWeek).ToList();

//            ViewBag.Schedule = schedule;
//            return View(hours);
//        }

//        // POST: Schedule/SaveOpeningHours
//        [HttpPost]
//        [ValidateAntiForgeryToken]
//        public async Task<IActionResult> SaveOpeningHours(int scheduleId, List<OpeningHours> hours)
//        {
//            if (ModelState.IsValid)
//            {
//                // Set ScheduleID for all hours
//                foreach (var hour in hours)
//                {
//                    hour.ScheduleID = scheduleId;
//                }

//                await _repository.SaveOpeningHoursAsync(scheduleId, hours);
//                TempData["Success"] = "Opening hours updated successfully!";
//                return RedirectToAction(nameof(Details), new { id = scheduleId });
//            }

//            return RedirectToAction(nameof(OpeningHours), new { id = scheduleId });
//        }

//        // GET: Schedule/Status/5
//        public async Task<IActionResult> Status(int id, DateTime? checkDateTime)
//        {
//            var schedule = await _repository.GetScheduleByIdAsync(id);
//            if (schedule == null)
//            {
//                return NotFound();
//            }

//            var status = await _repository.GetScheduleStatusAsync(id, checkDateTime);

//            ViewBag.Schedule = schedule;
//            ViewBag.CheckDateTime = checkDateTime ?? DateTime.Now;

//            return View(status);
//        }
//    }
//}



//using Microsoft.AspNetCore.Authorization;
//using Microsoft.AspNetCore.Mvc;
//using SchedulerWeb.Data;
//using SchedulerWeb.Models;
//using SchedulerWeb.Models.ViewModels;
//using SchedulerWeb.Services;

//namespace SchedulerWeb.Controllers
//{
//    [Authorize]
//    public class ScheduleController : Controller
//    {
//        private readonly IScheduleRepository _repository;
//        private readonly IUserService _userService;
//        private readonly ILogger<ScheduleController> _logger;

//        public ScheduleController(
//            IScheduleRepository repository,
//            IUserService userService,
//            ILogger<ScheduleController> logger)
//        {
//            _repository = repository;
//            _userService = userService;
//            _logger = logger;
//        }

//        // Helper: require that an authenticated cookie user also exists in your local DB
//        private async Task<AppUser?> RequireCurrentUserAsync()
//        {
//            var currentUser = await _userService.GetCurrentUserAsync();
//            if (currentUser == null)
//            {
//                TempData["Error"] = "Your user account is not configured. Please contact an administrator.";
//                // cookie exists but no local user row / mapping -> force logout-ish behavior
//                return null;
//            }
//            return currentUser;
//        }

//        private async Task<bool> EnsureTenantAccessAsync(AppUser currentUser, int tenantId)
//        {
//            if (currentUser.IsAdmin) return true;
//            return await _userService.CanUserAccessTenantAsync(currentUser.Username, tenantId);
//        }


//        private async Task<bool> EnsureTenantEditAsync(AppUser currentUser, int tenantId)
//        {
//            if (currentUser.IsAdmin) return true;
//            return await _userService.CanUserEditTenantAsync(currentUser.Username, tenantId);
//        }

//        // GET: Schedule

//        // GET: Schedule
//        public async Task<IActionResult> Index(int? tenantId)
//        {
//            var currentUser = await RequireCurrentUserAsync();
//            if (currentUser == null)
//                return RedirectToAction("Login", "Account");

//            // Get user's accessible tenants
//            var userTenants = currentUser.TenantAccess
//                .Where(ta => ta.Tenant != null)
//                .Select(ta => ta.Tenant!)
//                .ToList();

//            if (!userTenants.Any() && !currentUser.IsAdmin)
//            {
//                TempData["Error"] = "You do not have access to any tenants. Please contact an administrator.";
//                ViewBag.Tenants = new List<Tenant>();
//                ViewBag.CurrentUser = currentUser;
//                return View(new List<Schedule>());
//            }

//            // Reuse last selected tenant from Session if not provided
//            if (!tenantId.HasValue)
//            {
//                var sessionTenantId = HttpContext.Session.GetInt32("SelectedTenantID");
//                if (sessionTenantId.HasValue)
//                    tenantId = sessionTenantId.Value;
//            }

//            // If still no tenant selected -> show select tenant UI
//            if (!tenantId.HasValue)
//            {
//                // Try to use default tenant
//                tenantId = currentUser.DefaultTenantID;

//                // If still no tenant, use first available tenant
//                if (!tenantId.HasValue && userTenants.Any())
//                {
//                    tenantId = userTenants.First().TenantID;
//                }

//                // If admin and no tenant selected, get first tenant from all tenants
//                if (!tenantId.HasValue && currentUser.IsAdmin)
//                {
//                    var allTenants = await _repository.GetAllTenantsAsync();
//                    if (allTenants.Any())
//                    {
//                        tenantId = allTenants.First().TenantID;
//                    }
//                }
//            }

//            // Validate selected tenant against permissions
//            if (!currentUser.IsAdmin && tenantId.HasValue && !userTenants.Any(t => t.TenantID == tenantId.Value))
//            {
//                TempData["Error"] = "You do not have access to this tenant.";
//                tenantId = currentUser.DefaultTenantID;

//                // If still not valid, fallback to first tenant
//                if (tenantId == null || !userTenants.Any(t => t.TenantID == tenantId.Value))
//                    tenantId = userTenants.FirstOrDefault()?.TenantID;
//            }

//            if (!tenantId.HasValue)
//            {
//                TempData["Info"] = "Please select a tenant to view schedules.";
//                ViewBag.Tenants = currentUser.IsAdmin
//                    ? await _repository.GetAllTenantsAsync()
//                    : userTenants;
//                ViewBag.SelectedTenantId = null;
//                ViewBag.CurrentUser = currentUser;
//                HttpContext.Session.Remove("SelectedTenantID");
//                return View(new List<Schedule>());
//            }

//            // Store selected tenant in session
//            HttpContext.Session.SetInt32("SelectedTenantID", tenantId.Value);

//            var schedules = await _repository.GetAllSchedulesAsync(tenantId);

//            // Filter inactive schedules based on user preference
//            //if (!currentUser.ShowInactiveSchedules)
//            //{
//            //    schedules = schedules.Where(s => s.IsActive);
//            //}

//            ViewBag.Tenants = currentUser.IsAdmin
//                ? await _repository.GetAllTenantsAsync()
//                : userTenants;
//            ViewBag.SelectedTenantId = tenantId;
//            ViewBag.CurrentUser = currentUser;

//            return View(schedules);
//        }
//        //public async Task<IActionResult> Index(int? tenantId)
//        //{
//        //    var currentUser = await RequireCurrentUserAsync();
//        //    if (currentUser == null)
//        //        return RedirectToAction("Login", "Account");

//        //    // Get user's accessible tenants
//        //    var userTenants = currentUser.TenantAccess
//        //        .Where(ta => ta.Tenant != null)
//        //        .Select(ta => ta.Tenant!)
//        //        .ToList();

//        //    if (!userTenants.Any() && !currentUser.IsAdmin)
//        //    {
//        //        TempData["Error"] = "You do not have access to any tenants. Please contact an administrator.";
//        //        ViewBag.Tenants = new List<Tenant>();
//        //        ViewBag.CurrentUser = currentUser;
//        //        return View(new List<Schedule>());
//        //    }

//        //    // Reuse last selected tenant from Session if not provided
//        //    if (!tenantId.HasValue)
//        //    {
//        //        var sessionTenantId = HttpContext.Session.GetInt32("SelectedTenantID");
//        //        if (sessionTenantId.HasValue)
//        //            tenantId = sessionTenantId.Value;
//        //    }

//        //    // If still no tenant selected -> show select tenant UI
//        //    if (!tenantId.HasValue)
//        //    {
//        //        // Try to use default tenant
//        //        tenantId = currentUser.DefaultTenantID;

//        //        // If still no tenant, use first available tenant
//        //        if (!tenantId.HasValue && userTenants.Any())
//        //        {
//        //            tenantId = userTenants.First().TenantID;
//        //        }

//        //        // If admin and no tenant selected, get first tenant from all tenants
//        //        if (!tenantId.HasValue && currentUser.IsAdmin)
//        //        {
//        //            var allTenants = await _repository.GetAllTenantsAsync();
//        //            if (allTenants.Any())
//        //            {
//        //                tenantId = allTenants.First().TenantID;
//        //            }
//        //        }
//        //    }

//        //    // Validate selected tenant against permissions
//        //    if (!currentUser.IsAdmin && tenantId.HasValue && !userTenants.Any(t => t.TenantID == tenantId.Value))
//        //    {
//        //        TempData["Error"] = "You do not have access to this tenant.";
//        //        tenantId = currentUser.DefaultTenantID;

//        //        // If still not valid, fallback to first tenant
//        //        if (tenantId == null || !userTenants.Any(t => t.TenantID == tenantId.Value))
//        //            tenantId = userTenants.FirstOrDefault()?.TenantID;
//        //    }

//        //    if (!tenantId.HasValue)
//        //    {
//        //        TempData["Info"] = "Please select a tenant to view schedules.";
//        //        ViewBag.Tenants = currentUser.IsAdmin
//        //            ? await _repository.GetAllTenantsAsync()
//        //            : userTenants;
//        //        ViewBag.SelectedTenantId = null;
//        //        ViewBag.CurrentUser = currentUser;
//        //        HttpContext.Session.Remove("SelectedTenantID");
//        //        return View(new List<Schedule>());
//        //    }

//        //    // Store selected tenant in session
//        //    HttpContext.Session.SetInt32("SelectedTenantID", tenantId.Value);

//        //    var schedules = await _repository.GetAllSchedulesAsync(tenantId);

//        //    ViewBag.Tenants = currentUser.IsAdmin
//        //        ? await _repository.GetAllTenantsAsync()
//        //        : userTenants;
//        //    ViewBag.SelectedTenantId = tenantId;
//        //    ViewBag.CurrentUser = currentUser;

//        //    return View(schedules);
//        //}

//        // GET: Schedule/Details/5
//        public async Task<IActionResult> Details(int id)
//        {
//            var currentUser = await RequireCurrentUserAsync();
//            if (currentUser == null)
//                return RedirectToAction("Login", "Account");

//            var schedule = await _repository.GetScheduleByIdAsync(id);
//            if (schedule == null) return NotFound();

//            // ALWAYS enforce tenant access (even if user lookup changes later)
//            if (!await EnsureTenantAccessAsync(currentUser, schedule.TenantID))
//            {
//                TempData["Error"] = "You do not have access to this schedule.";
//                return RedirectToAction(nameof(Index));
//            }

//            var viewModel = new ScheduleViewModel
//            {
//                Schedule = schedule,
//                WeeklyHours = await _repository.GetOpeningHoursAsync(id),
//                UpcomingExceptions = await _repository.GetExceptionsAsync(id, DateTime.Now, DateTime.Now.AddMonths(3))
//            };

//            ViewBag.CanEdit = await EnsureTenantEditAsync(currentUser, schedule.TenantID);

//            // Optional: keep tenant sticky when browsing details
//            HttpContext.Session.SetInt32("SelectedTenantID", schedule.TenantID);

//            return View(viewModel);
//        }

//        // GET: Schedule/Create
//        public async Task<IActionResult> Create()
//        {
//            var currentUser = await RequireCurrentUserAsync();
//            if (currentUser == null)
//                return RedirectToAction("Login", "Account");

//            List<Tenant> editableTenants;
//            if (currentUser.IsAdmin)
//            {
//                editableTenants = await _repository.GetAllTenantsAsync();
//            }
//            else
//            {
//                editableTenants = currentUser.TenantAccess
//                    .Where(ta => ta.CanEdit && ta.Tenant != null)
//                    .Select(ta => ta.Tenant!)
//                    .ToList();
//            }

//            if (!editableTenants.Any())
//            {
//                TempData["Error"] = "You do not have permission to create schedules in any tenant.";
//                return RedirectToAction(nameof(Index));
//            }

//            ViewBag.Tenants = editableTenants;
//            ViewBag.CurrentUser = currentUser;

//            var selectedTenantId = HttpContext.Session.GetInt32("SelectedTenantID") ?? currentUser.DefaultTenantID;
//            ViewBag.SelectedTenantId = selectedTenantId;

//            return View();
//        }

//        // POST: Schedule/Create
//        [HttpPost]
//        [ValidateAntiForgeryToken]
//        public async Task<IActionResult> Create(Schedule schedule)
//        {
//            var currentUser = await RequireCurrentUserAsync();
//            if (currentUser == null)
//                return RedirectToAction("Login", "Account");

//            if (!await EnsureTenantEditAsync(currentUser, schedule.TenantID))
//            {
//                TempData["Error"] = "You do not have permission to create schedules in this tenant.";
//                return RedirectToAction(nameof(Index));
//            }

//            if (ModelState.IsValid)
//            {
//                schedule.CreatedBy = currentUser.Username;
//                schedule.CreatedDate = DateTime.Now;
//                schedule.ModifiedDate = DateTime.Now;

//                var scheduleId = await _repository.CreateScheduleAsync(schedule);

//                var defaultHours = new List<OpeningHours>();
//                for (int day = 0; day <= 6; day++)
//                {
//                    if (day >= 1 && day <= 5)
//                    {
//                        defaultHours.Add(new OpeningHours
//                        {
//                            ScheduleID = scheduleId,
//                            DayOfWeek = day,
//                            Period1_StartTime = new TimeSpan(8, 0, 0),
//                            Period1_EndTime = new TimeSpan(17, 0, 0),
//                            Period2_StartTime = null,
//                            Period2_EndTime = null,
//                            IsClosed = false
//                        });
//                    }
//                    else
//                    {
//                        defaultHours.Add(new OpeningHours
//                        {
//                            ScheduleID = scheduleId,
//                            DayOfWeek = day,
//                            IsClosed = true
//                        });
//                    }
//                }

//                await _repository.SaveOpeningHoursAsync(scheduleId, defaultHours);

//                TempData["Success"] = $"Schedule '{schedule.ScheduleName}' created successfully.";
//                return RedirectToAction(nameof(Details), new { id = scheduleId });
//            }

//            ViewBag.Tenants = currentUser.IsAdmin
//                ? await _repository.GetAllTenantsAsync()
//                : currentUser.TenantAccess.Where(ta => ta.CanEdit && ta.Tenant != null).Select(ta => ta.Tenant!).ToList();

//            ViewBag.CurrentUser = currentUser;

//            return View(schedule);
//        }

//        // GET: Schedule/GetOpeningHoursJson/5
//        [HttpGet]
//        public async Task<IActionResult> GetOpeningHoursJson(int id)
//        {
//            var currentUser = await RequireCurrentUserAsync();
//            if (currentUser == null)
//                return Unauthorized();

//            var schedule = await _repository.GetScheduleByIdAsync(id);
//            if (schedule == null) return NotFound();

//            if (!await EnsureTenantAccessAsync(currentUser, schedule.TenantID))
//                return Forbid();

//            var hours = await _repository.GetOpeningHoursAsync(id);

//            var result = hours.Select(h => new
//            {
//                dayOfWeek = h.DayOfWeek,
//                period1_StartTime = h.Period1_StartTime?.ToString(@"hh\:mm"),
//                period1_EndTime = h.Period1_EndTime?.ToString(@"hh\:mm"),
//                period2_StartTime = h.Period2_StartTime?.ToString(@"hh\:mm"),
//                period2_EndTime = h.Period2_EndTime?.ToString(@"hh\:mm"),
//                isClosed = h.IsClosed
//            });

//            return Json(result);
//        }

//        // GET: Schedule/Edit/5
//        public async Task<IActionResult> Edit(int id)
//        {
//            var currentUser = await RequireCurrentUserAsync();
//            if (currentUser == null)
//                return RedirectToAction("Login", "Account");

//            var schedule = await _repository.GetScheduleByIdAsync(id);
//            if (schedule == null) return NotFound();

//            if (!await EnsureTenantEditAsync(currentUser, schedule.TenantID))
//            {
//                TempData["Error"] = "You do not have permission to edit this schedule.";
//                return RedirectToAction(nameof(Details), new { id });
//            }

//            ViewBag.Tenants = await _repository.GetAllTenantsAsync();
//            ViewBag.CurrentUser = currentUser;

//            return View(schedule);
//        }

//        // POST: Schedule/Edit/5
//        [HttpPost]
//        [ValidateAntiForgeryToken]
//        public async Task<IActionResult> Edit(int id, Schedule schedule)
//        {
//            if (id != schedule.ScheduleID) return NotFound();

//            var currentUser = await RequireCurrentUserAsync();
//            if (currentUser == null)
//                return RedirectToAction("Login", "Account");

//            var existingSchedule = await _repository.GetScheduleByIdAsync(id);
//            if (existingSchedule == null) return NotFound();

//            if (!await EnsureTenantEditAsync(currentUser, existingSchedule.TenantID))
//            {
//                TempData["Error"] = "You do not have permission to edit this schedule.";
//                return RedirectToAction(nameof(Details), new { id });
//            }

//            if (ModelState.IsValid)
//            {
//                schedule.ModifiedBy = currentUser.Username;
//                schedule.ModifiedDate = DateTime.Now;

//                await _repository.UpdateScheduleAsync(schedule);
//                TempData["Success"] = "Schedule updated successfully.";
//                return RedirectToAction(nameof(Details), new { id = schedule.ScheduleID });
//            }

//            ViewBag.Tenants = await _repository.GetAllTenantsAsync();
//            ViewBag.CurrentUser = currentUser;
//            return View(schedule);
//        }

//        // GET: Schedule/Delete/5
//        public async Task<IActionResult> Delete(int id)
//        {
//            var currentUser = await RequireCurrentUserAsync();
//            if (currentUser == null)
//                return RedirectToAction("Login", "Account");

//            var schedule = await _repository.GetScheduleByIdAsync(id);
//            if (schedule == null) return NotFound();

//            if (!await EnsureTenantEditAsync(currentUser, schedule.TenantID))
//            {
//                TempData["Error"] = "You do not have permission to delete this schedule.";
//                return RedirectToAction(nameof(Details), new { id });
//            }

//            return View(schedule);
//        }

//        // POST: Schedule/Delete/5
//        [HttpPost, ActionName("Delete")]
//        [ValidateAntiForgeryToken]
//        public async Task<IActionResult> DeleteConfirmed(int id)
//        {
//            var currentUser = await RequireCurrentUserAsync();
//            if (currentUser == null)
//                return RedirectToAction("Login", "Account");

//            var schedule = await _repository.GetScheduleByIdAsync(id);
//            if (schedule == null) return NotFound();

//            if (!await EnsureTenantEditAsync(currentUser, schedule.TenantID))
//            {
//                TempData["Error"] = "You do not have permission to delete this schedule.";
//                return RedirectToAction(nameof(Index));
//            }

//            await _repository.DeleteScheduleAsync(id);
//            TempData["Success"] = $"Schedule '{schedule.ScheduleName}' deleted successfully.";
//            return RedirectToAction(nameof(Index));
//        }

//        // GET: Schedule/Calendar/5
//        public async Task<IActionResult> Calendar(int id)
//        {
//            var currentUser = await RequireCurrentUserAsync();
//            if (currentUser == null)
//                return RedirectToAction("Login", "Account");

//            var schedule = await _repository.GetScheduleByIdAsync(id);
//            if (schedule == null) return NotFound();

//            if (!await EnsureTenantAccessAsync(currentUser, schedule.TenantID))
//            {
//                TempData["Error"] = "You do not have access to this schedule.";
//                return RedirectToAction(nameof(Index));
//            }

//            ViewBag.Schedule = schedule;
//            ViewBag.CanEdit = await EnsureTenantEditAsync(currentUser, schedule.TenantID);

//            HttpContext.Session.SetInt32("SelectedTenantID", schedule.TenantID);

//            return View();
//        }

//        // Add this method to your ScheduleController.cs

//        // GET: Schedule/GetScheduleStatusJson/5
//        [HttpGet]
//        public async Task<IActionResult> GetScheduleStatusJson(int id)
//        {
//            var currentUser = await RequireCurrentUserAsync();
//            if (currentUser == null)
//                return Unauthorized();

//            var schedule = await _repository.GetScheduleByIdAsync(id);
//            if (schedule == null) return NotFound();

//            if (!await EnsureTenantAccessAsync(currentUser, schedule.TenantID))
//                return Forbid();

//            var status = await _repository.GetScheduleStatusAsync(id, DateTime.Now);

//            return Json(new
//            {
//                status = status.Status,
//                message = status.Message,
//                checkedDateTime = status.CheckedDateTime.ToString("yyyy-MM-dd HH:mm:ss")
//            });
//        }

//        // GET: Schedule/OpeningHours/5
//        public async Task<IActionResult> OpeningHours(int id)
//        {
//            var currentUser = await RequireCurrentUserAsync();
//            if (currentUser == null)
//                return RedirectToAction("Login", "Account");

//            var schedule = await _repository.GetScheduleByIdAsync(id);
//            if (schedule == null) return NotFound();

//            if (!await EnsureTenantAccessAsync(currentUser, schedule.TenantID))
//            {
//                TempData["Error"] = "You do not have access to this schedule.";
//                return RedirectToAction(nameof(Index));
//            }

//            var hours = await _repository.GetOpeningHoursAsync(id);

//            for (int day = 0; day <= 6; day++)
//            {
//                if (!hours.Any(h => h.DayOfWeek == day))
//                {
//                    hours.Add(new OpeningHours
//                    {
//                        ScheduleID = id,
//                        DayOfWeek = day,
//                        IsClosed = true
//                    });
//                }
//            }

//            hours = hours.OrderBy(h => h.DayOfWeek).ToList();

//            ViewBag.Schedule = schedule;
//            ViewBag.CanEdit = await EnsureTenantEditAsync(currentUser, schedule.TenantID);

//            HttpContext.Session.SetInt32("SelectedTenantID", schedule.TenantID);

//            return View(hours);
//        }

//        // POST: Schedule/SaveOpeningHours
//        [HttpPost]
//        [ValidateAntiForgeryToken]
//        public async Task<IActionResult> SaveOpeningHours(int scheduleId, List<OpeningHours> hours)
//        {
//            var currentUser = await RequireCurrentUserAsync();
//            if (currentUser == null)
//                return RedirectToAction("Login", "Account");

//            var schedule = await _repository.GetScheduleByIdAsync(scheduleId);
//            if (schedule == null) return NotFound();

//            if (!await EnsureTenantEditAsync(currentUser, schedule.TenantID))
//            {
//                TempData["Error"] = "You do not have permission to edit this schedule.";
//                return RedirectToAction(nameof(Details), new { id = scheduleId });
//            }

//            if (ModelState.IsValid)
//            {
//                foreach (var hour in hours)
//                    hour.ScheduleID = scheduleId;

//                await _repository.SaveOpeningHoursAsync(scheduleId, hours);
//                TempData["Success"] = "Opening hours updated successfully!";
//                return RedirectToAction(nameof(Details), new { id = scheduleId });
//            }

//            return RedirectToAction(nameof(OpeningHours), new { id = scheduleId });
//        }

//        // GET: Schedule/Status/5
//        public async Task<IActionResult> Status(int id, DateTime? checkDateTime)
//        {
//            var currentUser = await RequireCurrentUserAsync();
//            if (currentUser == null)
//                return RedirectToAction("Login", "Account");

//            var schedule = await _repository.GetScheduleByIdAsync(id);
//            if (schedule == null) return NotFound();

//            if (!await EnsureTenantAccessAsync(currentUser, schedule.TenantID))
//            {
//                TempData["Error"] = "You do not have access to this schedule.";
//                return RedirectToAction(nameof(Index));
//            }

//            var status = await _repository.GetScheduleStatusAsync(id, checkDateTime);

//            ViewBag.Schedule = schedule;
//            ViewBag.CheckDateTime = checkDateTime ?? DateTime.Now;

//            HttpContext.Session.SetInt32("SelectedTenantID", schedule.TenantID);

//            return View(status);
//        }
//    }
//}






////using Microsoft.AspNetCore.Mvc;
////using SchedulerWeb.Data;
////using SchedulerWeb.Models;
////using SchedulerWeb.Models.ViewModels;
////using SchedulerWeb.Services;
////using Microsoft.AspNetCore.Authorization;

////namespace SchedulerWeb.Controllers
////{

////    [Authorize]
////    public class ScheduleController : Controller
////    {
////        private readonly IScheduleRepository _repository;
////        private readonly IUserService _userService;
////        private readonly ILogger<ScheduleController> _logger;

////        public ScheduleController(
////            IScheduleRepository repository,
////            IUserService userService,
////            ILogger<ScheduleController> logger)
////        {
////            _repository = repository;
////            _userService = userService;
////            _logger = logger;
////        }

////        // GET: Schedule

////        // GET: Schedule
////        public async Task<IActionResult> Index(int? tenantId)
////        {
////            // Get current user and their permissions
////            var currentUser = await _userService.GetCurrentUserAsync();

////            if (currentUser == null)
////            {
////                TempData["Error"] = "Your user account is not configured. Please contact an administrator.";
////                return View(new List<Schedule>());
////            }

////            // Get user's accessible tenants
////            var userTenants = currentUser.TenantAccess
////                .Where(ta => ta.Tenant != null)
////                .Select(ta => ta.Tenant!)
////                .ToList();

////            // If user has no tenant access
////            if (!userTenants.Any() && !currentUser.IsAdmin)
////            {
////                TempData["Error"] = "You do not have access to any tenants. Please contact an administrator.";
////                ViewBag.Tenants = new List<Tenant>();
////                ViewBag.CurrentUser = currentUser;
////                return View(new List<Schedule>());
////            }

////            // ✅ FIX 1: If tenantId not provided, try to reuse the previously selected tenant from Session
////            if (!tenantId.HasValue)
////            {
////                var sessionTenantId = HttpContext.Session.GetInt32("SelectedTenantID");
////                if (sessionTenantId.HasValue)
////                {
////                    tenantId = sessionTenantId.Value;
////                }
////            }

////            // Validate selected tenant
////            if (tenantId.HasValue)
////            {
////                // Check if user can access this tenant
////                if (!currentUser.IsAdmin && !userTenants.Any(t => t.TenantID == tenantId.Value))
////                {
////                    TempData["Error"] = "You do not have access to this tenant.";
////                    tenantId = currentUser.DefaultTenantID;
////                }
////            }
////            else
////            {
////                // Still no tenant even after session fallback -> ask user to select
////                TempData["Error"] = "Please select a tenant.";
////                ViewBag.Tenants = currentUser.IsAdmin
////                    ? await _repository.GetAllTenantsAsync()
////                    : userTenants;
////                ViewBag.SelectedTenantId = null;
////                ViewBag.CurrentUser = currentUser;

////                // Optional: clear any old selection
////                HttpContext.Session.Remove("SelectedTenantID");

////                return View(new List<Schedule>());
////            }

////            // Store selected tenant in session
////            if (tenantId.HasValue)
////            {
////                HttpContext.Session.SetInt32("SelectedTenantID", tenantId.Value);
////            }

////            // Get schedules filtered by tenant
////            var schedules = await _repository.GetAllSchedulesAsync(tenantId);

////            // For non-admin users, only show tenants they have access to
////            ViewBag.Tenants = currentUser.IsAdmin
////                ? await _repository.GetAllTenantsAsync()
////                : userTenants;
////            ViewBag.SelectedTenantId = tenantId;
////            ViewBag.CurrentUser = currentUser;

////            return View(schedules);
////        }

////        //public async Task<IActionResult> Index(int? tenantId)
////        //{
////        //    // Get current user and their permissions
////        //    var currentUser = await _userService.GetCurrentUserAsync();

////        //    if (currentUser == null)
////        //    {
////        //        // User not in database - could auto-create or show access denied
////        //        TempData["Error"] = "Your user account is not configured. Please contact an administrator.";
////        //        return View(new List<Schedule>());
////        //    }

////        //    // Get user's accessible tenants
////        //    var userTenants = currentUser.TenantAccess
////        //        .Where(ta => ta.Tenant != null)
////        //        .Select(ta => ta.Tenant!)
////        //        .ToList();

////        //    // If user has no tenant access
////        //    if (!userTenants.Any() && !currentUser.IsAdmin)
////        //    {
////        //        TempData["Error"] = "You do not have access to any tenants. Please contact an administrator.";
////        //        ViewBag.Tenants = new List<Tenant>();
////        //        ViewBag.CurrentUser = currentUser;
////        //        return View(new List<Schedule>());
////        //    }

////        //    // Validate selected tenant
////        //    if (tenantId.HasValue)
////        //    {
////        //        // Check if user can access this tenant
////        //        if (!currentUser.IsAdmin && !userTenants.Any(t => t.TenantID == tenantId.Value))
////        //        {
////        //            TempData["Error"] = "You do not have access to this tenant.";
////        //            tenantId = currentUser.DefaultTenantID;
////        //        }
////        //    }
////        //    else
////        //    {
////        //        // Default to user's default tenant (or first one)
////        //        if (!tenantId.HasValue)
////        //        {
////        //            TempData["Error"] = "Please select a tenant.";
////        //            ViewBag.Tenants = currentUser.IsAdmin
////        //                ? await _repository.GetAllTenantsAsync()
////        //                : userTenants;
////        //            ViewBag.SelectedTenantId = null;
////        //            ViewBag.CurrentUser = currentUser;

////        //            return View(new List<Schedule>());
////        //        }

////        //    }

////        //    // Store selected tenant in session
////        //    if (tenantId.HasValue)
////        //    {
////        //        HttpContext.Session.SetInt32("SelectedTenantID", tenantId.Value);
////        //    }

////        //    // Get schedules filtered by tenant
////        //    var schedules = await _repository.GetAllSchedulesAsync(tenantId);

////        //    // For non-admin users, only show tenants they have access to
////        //    ViewBag.Tenants = currentUser.IsAdmin
////        //        ? await _repository.GetAllTenantsAsync()
////        //        : userTenants;
////        //    ViewBag.SelectedTenantId = tenantId;
////        //    ViewBag.CurrentUser = currentUser;

////        //    return View(schedules);
////        //}

////        // GET: Schedule/Details/5
////        public async Task<IActionResult> Details(int id)
////        {
////            var currentUser = await _userService.GetCurrentUserAsync();
////            var schedule = await _repository.GetScheduleByIdAsync(id);

////            if (schedule == null)
////            {
////                return NotFound();
////            }

////            // Check tenant access
////            if (currentUser != null && !currentUser.IsAdmin)
////            {
////                if (!await _userService.CanUserAccessTenantAsync(currentUser.Username, schedule.TenantID))
////                {
////                    TempData["Error"] = "You do not have access to this schedule.";
////                    return RedirectToAction(nameof(Index));
////                }
////            }

////            var viewModel = new ScheduleViewModel
////            {
////                Schedule = schedule,
////                WeeklyHours = await _repository.GetOpeningHoursAsync(id),
////                UpcomingExceptions = await _repository.GetExceptionsAsync(id, DateTime.Now, DateTime.Now.AddMonths(3))
////            };

////            ViewBag.CanEdit = currentUser?.IsAdmin == true ||
////                              await _userService.CanUserEditTenantAsync(currentUser?.Username ?? "", schedule.TenantID);

////            return View(viewModel);
////        }

////        // GET: Schedule/Create
////        public async Task<IActionResult> Create()
////        {
////            var currentUser = await _userService.GetCurrentUserAsync();

////            if (currentUser == null)
////            {
////                TempData["Error"] = "You must be logged in to create schedules.";
////                return RedirectToAction(nameof(Index));
////            }

////            // Get tenants user can edit
////            List<Tenant> editableTenants;
////            if (currentUser.IsAdmin)
////            {
////                editableTenants = await _repository.GetAllTenantsAsync();
////            }
////            else
////            {
////                editableTenants = currentUser.TenantAccess
////                    .Where(ta => ta.CanEdit && ta.Tenant != null)
////                    .Select(ta => ta.Tenant!)
////                    .ToList();
////            }

////            if (!editableTenants.Any())
////            {
////                TempData["Error"] = "You do not have permission to create schedules in any tenant.";
////                return RedirectToAction(nameof(Index));
////            }

////            ViewBag.Tenants = editableTenants;
////            ViewBag.CurrentUser = currentUser;

////            // Pre-select tenant from session or default
////            var selectedTenantId = HttpContext.Session.GetInt32("SelectedTenantID") ?? currentUser.DefaultTenantID;
////            ViewBag.SelectedTenantId = selectedTenantId;

////            return View();
////        }

////        // POST: Schedule/Create
////        [HttpPost]
////        [ValidateAntiForgeryToken]
////        public async Task<IActionResult> Create(Schedule schedule)
////        {
////            var currentUser = await _userService.GetCurrentUserAsync();

////            if (currentUser == null)
////            {
////                TempData["Error"] = "You must be logged in to create schedules.";
////                return RedirectToAction(nameof(Index));
////            }

////            // Verify user can edit this tenant
////            if (!currentUser.IsAdmin && !await _userService.CanUserEditTenantAsync(currentUser.Username, schedule.TenantID))
////            {
////                TempData["Error"] = "You do not have permission to create schedules in this tenant.";
////                return RedirectToAction(nameof(Index));
////            }

////            if (ModelState.IsValid)
////            {
////                schedule.CreatedBy = currentUser.Username;
////                schedule.CreatedDate = DateTime.Now;
////                schedule.ModifiedDate = DateTime.Now;

////                var scheduleId = await _repository.CreateScheduleAsync(schedule);

////                // Create default opening hours (Monday-Friday 08:00-17:00, closed weekends)
////                var defaultHours = new List<OpeningHours>();
////                for (int day = 0; day <= 6; day++)
////                {
////                    if (day >= 1 && day <= 5) // Monday-Friday
////                    {
////                        defaultHours.Add(new OpeningHours
////                        {
////                            ScheduleID = scheduleId,
////                            DayOfWeek = day,
////                            Period1_StartTime = new TimeSpan(8, 0, 0),
////                            Period1_EndTime = new TimeSpan(17, 0, 0),
////                            Period2_StartTime = null,
////                            Period2_EndTime = null,
////                            IsClosed = false
////                        });
////                    }
////                    else // Weekend
////                    {
////                        defaultHours.Add(new OpeningHours
////                        {
////                            ScheduleID = scheduleId,
////                            DayOfWeek = day,
////                            IsClosed = true
////                        });
////                    }
////                }

////                await _repository.SaveOpeningHoursAsync(scheduleId, defaultHours);

////                TempData["Success"] = $"Schedule '{schedule.ScheduleName}' created successfully.";
////                return RedirectToAction(nameof(Details), new { id = scheduleId });
////            }

////            // Reload tenants for the form
////            ViewBag.Tenants = currentUser.IsAdmin
////                ? await _repository.GetAllTenantsAsync()
////                : currentUser.TenantAccess.Where(ta => ta.CanEdit && ta.Tenant != null).Select(ta => ta.Tenant!).ToList();
////            ViewBag.CurrentUser = currentUser;

////            return View(schedule);
////        }

////        // GET: Schedule/GetOpeningHoursJson/5
////        [HttpGet]
////        public async Task<IActionResult> GetOpeningHoursJson(int id)
////        {
////            var hours = await _repository.GetOpeningHoursAsync(id);

////            var result = hours.Select(h => new
////            {
////                dayOfWeek = h.DayOfWeek,
////                period1_StartTime = h.Period1_StartTime?.ToString(@"hh\:mm"),
////                period1_EndTime = h.Period1_EndTime?.ToString(@"hh\:mm"),
////                period2_StartTime = h.Period2_StartTime?.ToString(@"hh\:mm"),
////                period2_EndTime = h.Period2_EndTime?.ToString(@"hh\:mm"),
////                isClosed = h.IsClosed
////            });

////            return Json(result);
////        }

////        // GET: Schedule/Edit/5
////        public async Task<IActionResult> Edit(int id)
////        {
////            var currentUser = await _userService.GetCurrentUserAsync();
////            var schedule = await _repository.GetScheduleByIdAsync(id);

////            if (schedule == null)
////            {
////                return NotFound();
////            }

////            // Check edit permission
////            if (currentUser != null && !currentUser.IsAdmin)
////            {
////                if (!await _userService.CanUserEditTenantAsync(currentUser.Username, schedule.TenantID))
////                {
////                    TempData["Error"] = "You do not have permission to edit this schedule.";
////                    return RedirectToAction(nameof(Details), new { id });
////                }
////            }

////            ViewBag.Tenants = await _repository.GetAllTenantsAsync();
////            ViewBag.CurrentUser = currentUser;

////            return View(schedule);
////        }

////        // POST: Schedule/Edit/5
////        [HttpPost]
////        [ValidateAntiForgeryToken]
////        public async Task<IActionResult> Edit(int id, Schedule schedule)
////        {
////            if (id != schedule.ScheduleID)
////            {
////                return NotFound();
////            }

////            var currentUser = await _userService.GetCurrentUserAsync();
////            var existingSchedule = await _repository.GetScheduleByIdAsync(id);

////            if (existingSchedule == null)
////            {
////                return NotFound();
////            }

////            // Check edit permission
////            if (currentUser != null && !currentUser.IsAdmin)
////            {
////                if (!await _userService.CanUserEditTenantAsync(currentUser.Username, existingSchedule.TenantID))
////                {
////                    TempData["Error"] = "You do not have permission to edit this schedule.";
////                    return RedirectToAction(nameof(Details), new { id });
////                }
////            }

////            if (ModelState.IsValid)
////            {
////                schedule.ModifiedBy = currentUser?.Username ?? "System";
////                schedule.ModifiedDate = DateTime.Now;

////                await _repository.UpdateScheduleAsync(schedule);
////                TempData["Success"] = "Schedule updated successfully.";
////                return RedirectToAction(nameof(Details), new { id = schedule.ScheduleID });
////            }

////            ViewBag.Tenants = await _repository.GetAllTenantsAsync();
////            ViewBag.CurrentUser = currentUser;
////            return View(schedule);
////        }

////        // GET: Schedule/Delete/5
////        public async Task<IActionResult> Delete(int id)
////        {
////            var currentUser = await _userService.GetCurrentUserAsync();
////            var schedule = await _repository.GetScheduleByIdAsync(id);

////            if (schedule == null)
////            {
////                return NotFound();
////            }

////            // Check edit permission (delete requires edit rights)
////            if (currentUser != null && !currentUser.IsAdmin)
////            {
////                if (!await _userService.CanUserEditTenantAsync(currentUser.Username, schedule.TenantID))
////                {
////                    TempData["Error"] = "You do not have permission to delete this schedule.";
////                    return RedirectToAction(nameof(Details), new { id });
////                }
////            }

////            return View(schedule);
////        }

////        // POST: Schedule/Delete/5
////        [HttpPost, ActionName("Delete")]
////        [ValidateAntiForgeryToken]
////        public async Task<IActionResult> DeleteConfirmed(int id)
////        {
////            var currentUser = await _userService.GetCurrentUserAsync();
////            var schedule = await _repository.GetScheduleByIdAsync(id);

////            if (schedule == null)
////            {
////                return NotFound();
////            }

////            // Check edit permission
////            if (currentUser != null && !currentUser.IsAdmin)
////            {
////                if (!await _userService.CanUserEditTenantAsync(currentUser.Username, schedule.TenantID))
////                {
////                    TempData["Error"] = "You do not have permission to delete this schedule.";
////                    return RedirectToAction(nameof(Index));
////                }
////            }

////            await _repository.DeleteScheduleAsync(id);
////            TempData["Success"] = $"Schedule '{schedule.ScheduleName}' deleted successfully.";
////            return RedirectToAction(nameof(Index));
////        }

////        // GET: Schedule/Calendar/5
////        public async Task<IActionResult> Calendar(int id)
////        {
////            var currentUser = await _userService.GetCurrentUserAsync();
////            var schedule = await _repository.GetScheduleByIdAsync(id);

////            if (schedule == null)
////            {
////                return NotFound();
////            }

////            // Check access
////            if (currentUser != null && !currentUser.IsAdmin)
////            {
////                if (!await _userService.CanUserAccessTenantAsync(currentUser.Username, schedule.TenantID))
////                {
////                    TempData["Error"] = "You do not have access to this schedule.";
////                    return RedirectToAction(nameof(Index));
////                }
////            }

////            ViewBag.Schedule = schedule;
////            ViewBag.CanEdit = currentUser?.IsAdmin == true ||
////                              await _userService.CanUserEditTenantAsync(currentUser?.Username ?? "", schedule.TenantID);

////            return View();
////        }

////        // GET: Schedule/OpeningHours/5
////        public async Task<IActionResult> OpeningHours(int id)
////        {
////            var currentUser = await _userService.GetCurrentUserAsync();
////            var schedule = await _repository.GetScheduleByIdAsync(id);

////            if (schedule == null)
////            {
////                return NotFound();
////            }

////            // Check access
////            if (currentUser != null && !currentUser.IsAdmin)
////            {
////                if (!await _userService.CanUserAccessTenantAsync(currentUser.Username, schedule.TenantID))
////                {
////                    TempData["Error"] = "You do not have access to this schedule.";
////                    return RedirectToAction(nameof(Index));
////                }
////            }

////            var hours = await _repository.GetOpeningHoursAsync(id);

////            // Ensure all 7 days are present
////            for (int day = 0; day <= 6; day++)
////            {
////                if (!hours.Any(h => h.DayOfWeek == day))
////                {
////                    hours.Add(new OpeningHours
////                    {
////                        ScheduleID = id,
////                        DayOfWeek = day,
////                        IsClosed = true
////                    });
////                }
////            }

////            hours = hours.OrderBy(h => h.DayOfWeek).ToList();

////            ViewBag.Schedule = schedule;
////            ViewBag.CanEdit = currentUser?.IsAdmin == true ||
////                              await _userService.CanUserEditTenantAsync(currentUser?.Username ?? "", schedule.TenantID);

////            return View(hours);
////        }

////        // POST: Schedule/SaveOpeningHours
////        [HttpPost]
////        [ValidateAntiForgeryToken]
////        public async Task<IActionResult> SaveOpeningHours(int scheduleId, List<OpeningHours> hours)
////        {
////            var currentUser = await _userService.GetCurrentUserAsync();
////            var schedule = await _repository.GetScheduleByIdAsync(scheduleId);

////            if (schedule == null)
////            {
////                return NotFound();
////            }

////            // Check edit permission
////            if (currentUser != null && !currentUser.IsAdmin)
////            {
////                if (!await _userService.CanUserEditTenantAsync(currentUser.Username, schedule.TenantID))
////                {
////                    TempData["Error"] = "You do not have permission to edit this schedule.";
////                    return RedirectToAction(nameof(Details), new { id = scheduleId });
////                }
////            }

////            if (ModelState.IsValid)
////            {
////                foreach (var hour in hours)
////                {
////                    hour.ScheduleID = scheduleId;
////                }

////                await _repository.SaveOpeningHoursAsync(scheduleId, hours);
////                TempData["Success"] = "Opening hours updated successfully!";
////                return RedirectToAction(nameof(Details), new { id = scheduleId });
////            }

////            return RedirectToAction(nameof(OpeningHours), new { id = scheduleId });
////        }

////        // GET: Schedule/Status/5
////        public async Task<IActionResult> Status(int id, DateTime? checkDateTime)
////        {
////            var currentUser = await _userService.GetCurrentUserAsync();
////            var schedule = await _repository.GetScheduleByIdAsync(id);

////            if (schedule == null)
////            {
////                return NotFound();
////            }

////            // Check access
////            if (currentUser != null && !currentUser.IsAdmin)
////            {
////                if (!await _userService.CanUserAccessTenantAsync(currentUser.Username, schedule.TenantID))
////                {
////                    TempData["Error"] = "You do not have access to this schedule.";
////                    return RedirectToAction(nameof(Index));
////                }
////            }

////            var status = await _repository.GetScheduleStatusAsync(id, checkDateTime);

////            ViewBag.Schedule = schedule;
////            ViewBag.CheckDateTime = checkDateTime ?? DateTime.Now;

////            return View(status);
////        }
////    }
////}


////using Microsoft.AspNetCore.Mvc;
////using SchedulerWeb.Data;
////using SchedulerWeb.Models;
////using SchedulerWeb.Models.ViewModels;

////namespace SchedulerWeb.Controllers
////{
////    public class ScheduleController : Controller
////    {
////        private readonly IScheduleRepository _repository;
////        private readonly ILogger<ScheduleController> _logger;

////        public ScheduleController(IScheduleRepository repository, ILogger<ScheduleController> logger)
////        {
////            _repository = repository;
////            _logger = logger;
////        }

////        // GET: Schedule
////        public async Task<IActionResult> Index(int? tenantId)
////        {
////            var schedules = await _repository.GetAllSchedulesAsync(tenantId);
////            ViewBag.Tenants = await _repository.GetAllTenantsAsync();
////            ViewBag.SelectedTenantId = tenantId;
////            return View(schedules);
////        }

////        // GET: Schedule/Details/5
////        public async Task<IActionResult> Details(int id)
////        {
////            var schedule = await _repository.GetScheduleByIdAsync(id);
////            if (schedule == null)
////            {
////                return NotFound();
////            }

////            var viewModel = new ScheduleViewModel
////            {
////                Schedule = schedule,
////                WeeklyHours = await _repository.GetOpeningHoursAsync(id),
////                UpcomingExceptions = await _repository.GetExceptionsAsync(id, DateTime.Now, DateTime.Now.AddMonths(3))
////            };

////            return View(viewModel);
////        }

////        // GET: Schedule/Create
////        public async Task<IActionResult> Create()
////        {
////            ViewBag.Tenants = await _repository.GetAllTenantsAsync();
////            return View();
////        }

////        // POST: Schedule/Create
////        [HttpPost]
////        [ValidateAntiForgeryToken]
////        public async Task<IActionResult> Create(Schedule schedule)
////        {
////            if (ModelState.IsValid)
////            {
////                schedule.CreatedBy = User.Identity?.Name ?? "System";
////                schedule.CreatedDate = DateTime.Now;
////                schedule.ModifiedDate = DateTime.Now;

////                var scheduleId = await _repository.CreateScheduleAsync(schedule);


////                // Create default opening hours (Monday-Friday 08:00-17:00, closed weekends)
////                var defaultHours = new List<OpeningHours>();
////                for (int day = 0; day <= 6; day++)
////                {
////                    if (day >= 1 && day <= 5) // Monday-Friday
////                    {
////                        defaultHours.Add(new OpeningHours
////                        {
////                            ScheduleID = scheduleId,
////                            DayOfWeek = day,
////                            Period1_StartTime = new TimeSpan(8, 0, 0),   // 08:00
////                            Period1_EndTime = new TimeSpan(17, 0, 0),     // 17:00
////                            Period2_StartTime = null,                     // No second period
////                            Period2_EndTime = null,
////                            IsClosed = false
////                        });
////                    }
////                    else // Weekend
////                    {
////                        defaultHours.Add(new OpeningHours
////                        {
////                            ScheduleID = scheduleId,
////                            DayOfWeek = day,
////                            IsClosed = true
////                        });
////                    }
////                }
////                //var defaultHours = new List<OpeningHours>();
////                //for (int day = 0; day <= 6; day++)
////                //{
////                //    if (day >= 1 && day <= 5) // Monday-Friday
////                //    {
////                //        defaultHours.Add(new OpeningHours
////                //        {
////                //            ScheduleID = scheduleId,
////                //            DayOfWeek = day,
////                //            Period1_StartTime = new TimeSpan(8, 0, 0),
////                //            Period1_EndTime = new TimeSpan(12, 0, 0),
////                //            Period2_StartTime = new TimeSpan(13, 0, 0),
////                //            Period2_EndTime = new TimeSpan(17, 0, 0),
////                //            IsClosed = false
////                //        });
////                //    }
////                //    else // Weekend
////                //    {
////                //        defaultHours.Add(new OpeningHours
////                //        {
////                //            ScheduleID = scheduleId,
////                //            DayOfWeek = day,
////                //            IsClosed = true
////                //        });
////                //    }
////                //}

////                await _repository.SaveOpeningHoursAsync(scheduleId, defaultHours);

////                return RedirectToAction(nameof(Details), new { id = scheduleId });
////            }

////            ViewBag.Tenants = await _repository.GetAllTenantsAsync();
////            return View(schedule);
////        }

////        // GET: Schedule/GetOpeningHoursJson/5
////        [HttpGet]
////        public async Task<IActionResult> GetOpeningHoursJson(int id)
////        {
////            var hours = await _repository.GetOpeningHoursAsync(id);

////            var result = hours.Select(h => new
////            {
////                dayOfWeek = h.DayOfWeek,
////                period1_StartTime = h.Period1_StartTime?.ToString(@"hh\:mm"),
////                period1_EndTime = h.Period1_EndTime?.ToString(@"hh\:mm"),
////                period2_StartTime = h.Period2_StartTime?.ToString(@"hh\:mm"),
////                period2_EndTime = h.Period2_EndTime?.ToString(@"hh\:mm"),
////                isClosed = h.IsClosed
////            });

////            return Json(result);
////        }

////        // GET: Schedule/Edit/5
////        public async Task<IActionResult> Edit(int id)
////        {
////            var schedule = await _repository.GetScheduleByIdAsync(id);
////            if (schedule == null)
////            {
////                return NotFound();
////            }

////            ViewBag.Tenants = await _repository.GetAllTenantsAsync();
////            return View(schedule);
////        }

////        // POST: Schedule/Edit/5
////        [HttpPost]
////        [ValidateAntiForgeryToken]
////        public async Task<IActionResult> Edit(int id, Schedule schedule)
////        {
////            if (id != schedule.ScheduleID)
////            {
////                return NotFound();
////            }

////            if (ModelState.IsValid)
////            {
////                schedule.ModifiedBy = User.Identity?.Name ?? "System";
////                schedule.ModifiedDate = DateTime.Now;

////                await _repository.UpdateScheduleAsync(schedule);
////                return RedirectToAction(nameof(Details), new { id = schedule.ScheduleID });
////            }

////            ViewBag.Tenants = await _repository.GetAllTenantsAsync();
////            return View(schedule);
////        }

////        // GET: Schedule/Delete/5
////        public async Task<IActionResult> Delete(int id)
////        {
////            var schedule = await _repository.GetScheduleByIdAsync(id);
////            if (schedule == null)
////            {
////                return NotFound();
////            }

////            return View(schedule);
////        }

////        // POST: Schedule/Delete/5
////        [HttpPost, ActionName("Delete")]
////        [ValidateAntiForgeryToken]
////        public async Task<IActionResult> DeleteConfirmed(int id)
////        {
////            await _repository.DeleteScheduleAsync(id);
////            return RedirectToAction(nameof(Index));
////        }

////        // GET: Schedule/Calendar/5
////        public async Task<IActionResult> Calendar(int id)
////        {
////            var schedule = await _repository.GetScheduleByIdAsync(id);
////            if (schedule == null)
////            {
////                return NotFound();
////            }

////            ViewBag.Schedule = schedule;
////            return View();
////        }

////        // GET: Schedule/OpeningHours/5
////        public async Task<IActionResult> OpeningHours(int id)
////        {
////            var schedule = await _repository.GetScheduleByIdAsync(id);
////            if (schedule == null)
////            {
////                return NotFound();
////            }

////            var hours = await _repository.GetOpeningHoursAsync(id);

////            // Ensure all 7 days are present
////            for (int day = 0; day <= 6; day++)
////            {
////                if (!hours.Any(h => h.DayOfWeek == day))
////                {
////                    hours.Add(new OpeningHours
////                    {
////                        ScheduleID = id,
////                        DayOfWeek = day,
////                        IsClosed = true
////                    });
////                }
////            }

////            hours = hours.OrderBy(h => h.DayOfWeek).ToList();

////            ViewBag.Schedule = schedule;
////            return View(hours);
////        }

////        // POST: Schedule/SaveOpeningHours
////        [HttpPost]
////        [ValidateAntiForgeryToken]
////        public async Task<IActionResult> SaveOpeningHours(int scheduleId, List<OpeningHours> hours)
////        {
////            if (ModelState.IsValid)
////            {
////                // Set ScheduleID for all hours
////                foreach (var hour in hours)
////                {
////                    hour.ScheduleID = scheduleId;
////                }

////                await _repository.SaveOpeningHoursAsync(scheduleId, hours);
////                TempData["Success"] = "Opening hours updated successfully!";
////                return RedirectToAction(nameof(Details), new { id = scheduleId });
////            }

////            return RedirectToAction(nameof(OpeningHours), new { id = scheduleId });
////        }

////        // GET: Schedule/Status/5
////        public async Task<IActionResult> Status(int id, DateTime? checkDateTime)
////        {
////            var schedule = await _repository.GetScheduleByIdAsync(id);
////            if (schedule == null)
////            {
////                return NotFound();
////            }

////            var status = await _repository.GetScheduleStatusAsync(id, checkDateTime);

////            ViewBag.Schedule = schedule;
////            ViewBag.CheckDateTime = checkDateTime ?? DateTime.Now;

////            return View(status);
////        }
////    }
////}
