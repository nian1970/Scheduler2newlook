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

            // 1. Security Check
            if (!await EnsureTenantEditAsync(currentUser, schedule.TenantID))
            {
                TempData["Error"] = "Du har inte behörighet att skapa schema i det här tenanten.";
                return RedirectToAction(nameof(Index));
            }

            // 2. Business Rule: Redirection vs ClearCall (Saved Info requirement)
            //if (!string.IsNullOrWhiteSpace(schedule.RedirectToNumber))
            //{
            //    schedule.ClearCall = false;
            //}

            // 3. Duplicate Name Check
            if (await _repository.ScheduleNameExistsAsync(schedule.TenantID, schedule.ScheduleName, null))
            {
                ModelState.AddModelError("ScheduleName", "Ett schema med detta namn finns redan för vald klient.");
            }

            if (ModelState.IsValid)
            {
                schedule.CreatedBy = currentUser.Username;
                schedule.CreatedDate = DateTime.Now;
                schedule.ModifiedDate = DateTime.Now;

                // Save the Schedule first to get the ID
                var scheduleId = await _repository.CreateScheduleAsync(schedule);

                // 4. Generate Default Template (The "Long" part)
                var defaultHours = new List<OpeningHours>();
                for (int day = 0; day <= 6; day++)
                {
                    if (day >= 1 && day <= 5) // Weekdays
                    {
                        defaultHours.Add(new OpeningHours
                        {
                            ScheduleID = scheduleId,
                            DayOfWeek = day,
                            Period1_StartTime = new TimeSpan(8, 0, 0),
                            Period1_EndTime = new TimeSpan(17, 0, 0),
                            IsClosed = false
                        });
                    }
                    else // Weekends
                    {
                        defaultHours.Add(new OpeningHours
                        {
                            ScheduleID = scheduleId,
                            DayOfWeek = day,
                            IsClosed = true
                        });
                    }
                }

                await _repository.SaveOpeningHoursAsync(scheduleId, defaultHours, currentUser.Username);

                TempData["Success"] = $"Schema '{schedule.ScheduleName}' Skapades.";
                return RedirectToAction(nameof(Details), new { id = scheduleId });
            }

            // Validation failed: Reload view data
            ViewBag.Tenants = currentUser.IsAdmin
                ? await _repository.GetAllTenantsAsync()
                : currentUser.TenantAccess.Where(ta => ta.CanEdit && ta.Tenant != null).Select(ta => ta.Tenant!).ToList();

            ViewBag.CurrentUser = currentUser;
            return View(schedule);
        }
        //[HttpPost]
        //[ValidateAntiForgeryToken]
        //public async Task<IActionResult> Create(Schedule schedule)
        //{
        //    var currentUser = await RequireCurrentUserAsync();
        //    if (currentUser == null)
        //        return RedirectToAction("Login", "Account");

        //    if (!await EnsureTenantEditAsync(currentUser, schedule.TenantID))
        //    {
        //        TempData["Error"] = "Du har inte behörighet att skapa schema i det här tenanten.";
        //        return RedirectToAction(nameof(Index));
        //    }

        //    if (ModelState.IsValid)
        //    {
        //        schedule.CreatedBy = currentUser.Username;
        //        schedule.CreatedDate = DateTime.Now;
        //        schedule.ModifiedDate = DateTime.Now;

        //        var scheduleId = await _repository.CreateScheduleAsync(schedule);

        //        var defaultHours = new List<OpeningHours>();
        //        for (int day = 0; day <= 6; day++)
        //        {
        //            if (day >= 1 && day <= 5)
        //            {
        //                defaultHours.Add(new OpeningHours
        //                {
        //                    ScheduleID = scheduleId,
        //                    DayOfWeek = day,
        //                    Period1_StartTime = new TimeSpan(8, 0, 0),
        //                    Period1_EndTime = new TimeSpan(17, 0, 0),
        //                    Period2_StartTime = null,
        //                    Period2_EndTime = null,
        //                    IsClosed = false
        //                });
        //            }
        //            else
        //            {
        //                defaultHours.Add(new OpeningHours
        //                {
        //                    ScheduleID = scheduleId,
        //                    DayOfWeek = day,
        //                    IsClosed = true
        //                });
        //            }
        //        }

        //        await _repository.SaveOpeningHoursAsync(scheduleId, defaultHours);

        //        TempData["Success"] = $"Schema '{schedule.ScheduleName}' Skapades.";
        //        return RedirectToAction(nameof(Details), new { id = scheduleId });
        //    }

        //    ViewBag.Tenants = currentUser.IsAdmin
        //        ? await _repository.GetAllTenantsAsync()
        //        : currentUser.TenantAccess.Where(ta => ta.CanEdit && ta.Tenant != null).Select(ta => ta.Tenant!).ToList();

        //    ViewBag.CurrentUser = currentUser;

        //    return View(schedule);
        //}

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

            // 1. Fetch existing to verify it exists
            var existingSchedule = await _repository.GetScheduleByIdAsync(id);
            if (existingSchedule == null) return NotFound();

            // 2. Security Check
            if (!await CanUserEditScheduleAsync(currentUser, id))
            {
                TempData["Error"] = "Du har inte behörighet att ändra det här schemat.";
                return RedirectToAction(nameof(Details), new { id });
            }

            // 3. Business Rule: Redirection vs ClearCall (Saved Info requirement)
            // If a redirectionNumber is set, clearcall should not be 1.
            //if (!string.IsNullOrWhiteSpace(schedule.RedirectToNumber))
            //{
            //    schedule.ClearCall = false;
            //}

            // 4. Duplicate Name Check 
            // We pass schedule.ScheduleID so it ignores 'this' specific record in the DB
            if (await _repository.ScheduleNameExistsAsync(schedule.TenantID, schedule.ScheduleName, schedule.ScheduleID))
            {
                ModelState.AddModelError("ScheduleName", "Ett annat schema har redan detta namn för den här klienten.");
            }

            if (ModelState.IsValid)
            {
                schedule.ModifiedBy = currentUser.Username;
                schedule.ModifiedDate = DateTime.Now;

                await _repository.UpdateScheduleAsync(schedule);
                TempData["Success"] = "Schemat uppdaterades.";
                return RedirectToAction(nameof(Details), new { id = schedule.ScheduleID });
            }

            // Validation failed: Reload view data
            ViewBag.Tenants = await _repository.GetAllTenantsAsync();
            ViewBag.CurrentUser = currentUser;
            return View(schedule);
        }
        //[HttpPost]
        //[ValidateAntiForgeryToken]
        //public async Task<IActionResult> Edit(int id, Schedule schedule)
        //{
        //    if (id != schedule.ScheduleID) return NotFound();

        //    var currentUser = await RequireCurrentUserAsync();
        //    if (currentUser == null)
        //        return RedirectToAction("Login", "Account");

        //    var existingSchedule = await _repository.GetScheduleByIdAsync(id);
        //    if (existingSchedule == null) return NotFound();

        //    if (!await CanUserEditScheduleAsync(currentUser, id))
        //    {
        //        TempData["Error"] = "Du har inte behörighet att ändra det här schemat.";
        //        return RedirectToAction(nameof(Details), new { id });
        //    }
        //    //if (!await EnsureTenantEditAsync(currentUser, existingSchedule.TenantID))
        //    //{
        //    //    TempData["Error"] = "You do not have permission to edit this schedule.";
        //    //    return RedirectToAction(nameof(Details), new { id });
        //    //}

        //    if (ModelState.IsValid)
        //    {
        //        schedule.ModifiedBy = currentUser.Username;
        //        schedule.ModifiedDate = DateTime.Now;

        //        await _repository.UpdateScheduleAsync(schedule);
        //        TempData["Success"] = "Schemat updaterades.";
        //        return RedirectToAction(nameof(Details), new { id = schedule.ScheduleID });
        //    }

        //    ViewBag.Tenants = await _repository.GetAllTenantsAsync();
        //    ViewBag.CurrentUser = currentUser;
        //    return View(schedule);
        //}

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


