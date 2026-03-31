using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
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
        private readonly IAuditService _auditService;
        private readonly IOptions<SystemSettings> _systemSettings;

        public ScheduleController(
            IScheduleRepository repository,
            IUserService userService,
            ILogger<ScheduleController> logger,
            IAuditService auditService,
            IOptions<SystemSettings> systemSettings)
        {
            _repository = repository;
            _userService = userService;
            _logger = logger;
            _auditService = auditService;
            _systemSettings = systemSettings;
        }

        // ── Helpers ───────────────────────────────────────────────────────────

        private async Task<AppUser?> RequireCurrentUserAsync()
        {
            var currentUser = await _userService.GetCurrentUserAsync();
            if (currentUser == null)
            {
                TempData["Error"] = "Användarkontot saknar konfiguration. Kontakta administratör.";
                return null;
            }
            return currentUser;
        }

        private async Task<bool> EnsureTenantAccessAsync(AppUser currentUser, int tenantId)
        {
            if (currentUser.UserRole != UserRole.BasicUser) return true;
            return await _userService.CanUserAccessTenantAsync(currentUser.UserID, tenantId);
        }

        private async Task<bool> EnsureTenantEditAsync(AppUser currentUser, int tenantId)
        {
            if (currentUser.UserRole != UserRole.BasicUser) return true;
            return await _userService.CanUserEditTenantAsync(currentUser.UserID, tenantId);
        }

        private async Task<bool> CanUserEditScheduleAsync(AppUser currentUser, int scheduleId)
        {
            if (currentUser.UserRole != UserRole.BasicUser)
                return true;

            var schedule = await _repository.GetScheduleByIdAsync(scheduleId);
            if (schedule == null)
                return false;

            var isGrouped = await _repository.IsScheduleInAnyGroupAsync(scheduleId);
            if (!isGrouped)
                return await _userService.CanUserEditTenantAsync(currentUser.UserID, schedule.TenantID);

            return await _repository.CanUserEditScheduleViaGroupAsync(currentUser.UserID, scheduleId);
        }

        // ── GET: Schedule/Index ───────────────────────────────────────────────

        public async Task<IActionResult> Index(int? tenantId, string sortBy = "ScheduleName", string sortOrder = "asc")
        {
            var currentUser = await RequireCurrentUserAsync();
            if (currentUser == null)
                return RedirectToAction("Login", "Account");

            var userTenants = currentUser.TenantAccess
                .Where(ta => ta.Tenant != null)
                .Select(ta => ta.Tenant!)
                .ToList();

            if (!userTenants.Any() && currentUser.UserRole == UserRole.BasicUser)
            {
                TempData["Error"] = "Du har inte åtkomst till några tenants. Vänligen kontakta en administratör.";
                ViewBag.Tenants = new List<Tenant>();
                ViewBag.CurrentUser = currentUser;
                ViewBag.SortBy = sortBy;
                ViewBag.SortOrder = sortOrder;
                return View(new List<ScheduleListItemViewModel>());
            }

            if (!tenantId.HasValue)
            {
                var sessionTenantId = HttpContext.Session.GetInt32("SelectedTenantID");
                if (sessionTenantId.HasValue)
                    tenantId = sessionTenantId.Value;
            }

            if (!tenantId.HasValue)
            {
                tenantId = currentUser.DefaultTenantID;

                if (!tenantId.HasValue && userTenants.Any())
                    tenantId = userTenants.First().TenantID;

                if (!tenantId.HasValue && currentUser.UserRole != UserRole.BasicUser)
                {
                    var allTenants = await _repository.GetAllTenantsAsync();
                    if (allTenants.Any())
                        tenantId = allTenants.First().TenantID;
                }
            }

            if (currentUser.UserRole == UserRole.BasicUser && tenantId.HasValue && !userTenants.Any(t => t.TenantID == tenantId.Value))
            {
                TempData["Error"] = "Du saknar behörighet för denna tenant.";
                tenantId = currentUser.DefaultTenantID;

                if (tenantId == null || !userTenants.Any(t => t.TenantID == tenantId.Value))
                    tenantId = userTenants.FirstOrDefault()?.TenantID;
            }

            if (!tenantId.HasValue)
            {
                TempData["Info"] = "Vänligen välj en tenant för att visa scheman.";
                ViewBag.Tenants = currentUser.UserRole.IsGlobalAdmin()
                    ? await _repository.GetAllTenantsAsync()
                    : userTenants;
                ViewBag.SelectedTenantId = null;
                ViewBag.CurrentUser = currentUser;
                ViewBag.SortBy = sortBy;
                ViewBag.SortOrder = sortOrder;
                HttpContext.Session.Remove("SelectedTenantID");
                return View(new List<ScheduleListItemViewModel>());
            }

            HttpContext.Session.SetInt32("SelectedTenantID", tenantId.Value);

            List<Schedule> schedules;
            if (currentUser.UserRole != UserRole.BasicUser)
                schedules = (await _repository.GetAllSchedulesAsync(tenantId)).ToList();
            else
                schedules = (await _repository.GetUserAccessibleSchedulesAsync(currentUser.UserID, tenantId.Value)).ToList();

            var scheduleIds = schedules.Select(s => s.ScheduleID).ToList();

            var groupsTask = _repository.GetScheduleGroupNamesBulkAsync(scheduleIds);
            var statusesTask = _repository.GetScheduleStatusesBulkAsync(scheduleIds, DateTime.Now);
            await Task.WhenAll(groupsTask, statusesTask);

            var groupsDict = await groupsTask;
            var statusesDict = await statusesTask;

            var viewModels = schedules.Select(s => new ScheduleListItemViewModel
            {
                Schedule = s,
                GroupNames = groupsDict.ContainsKey(s.ScheduleID) ? groupsDict[s.ScheduleID] : new List<string>(),
                Status = statusesDict.ContainsKey(s.ScheduleID) ? statusesDict[s.ScheduleID] : "Unknown"
            }).ToList();

            viewModels = sortBy.ToLower() switch
            {
                "scheduleid" => sortOrder == "desc" ? viewModels.OrderByDescending(s => s.Schedule.ScheduleID).ToList() : viewModels.OrderBy(s => s.Schedule.ScheduleID).ToList(),
                "schedulename" => sortOrder == "desc" ? viewModels.OrderByDescending(s => s.Schedule.ScheduleName).ToList() : viewModels.OrderBy(s => s.Schedule.ScheduleName).ToList(),
                "description" => sortOrder == "desc" ? viewModels.OrderByDescending(s => s.Schedule.Description ?? "").ToList() : viewModels.OrderBy(s => s.Schedule.Description ?? "").ToList(),
                "status" => sortOrder == "desc" ? viewModels.OrderByDescending(s => s.Status).ToList() : viewModels.OrderBy(s => s.Status).ToList(),
                "modifieddate" => sortOrder == "desc" ? viewModels.OrderByDescending(s => s.Schedule.ModifiedDate).ToList() : viewModels.OrderBy(s => s.Schedule.ModifiedDate).ToList(),
                "groups" => sortOrder == "desc" ? viewModels.OrderByDescending(s => s.GroupsDisplay).ToList() : viewModels.OrderBy(s => s.GroupsDisplay).ToList(),
                _ => viewModels.OrderBy(s => s.Schedule.ScheduleName).ToList()
            };

            ViewBag.Tenants = currentUser.UserRole.IsGlobalAdmin()
                ? await _repository.GetAllTenantsAsync()
                : userTenants;
            ViewBag.SelectedTenantId = tenantId;
            ViewBag.CurrentUser = currentUser;
            ViewBag.SortBy = sortBy;
            ViewBag.SortOrder = sortOrder;

            return View(viewModels);
        }

        // ── GET: Schedule/Details/5 ───────────────────────────────────────────

        public async Task<IActionResult> Details(int id)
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

            var viewModel = new ScheduleViewModel
            {
                Schedule = schedule,
                WeeklyHours = await _repository.GetOpeningHoursAsync(id),
                UpcomingExceptions = await _repository.GetExceptionsAsync(id, DateTime.Now, DateTime.Now.AddMonths(12))
            };

            ViewBag.CurrentStatus = await _repository.GetScheduleStatusAsync(id, DateTime.Now);
            ViewBag.CanEdit = await CanUserEditScheduleAsync(currentUser, id);
            HttpContext.Session.SetInt32("SelectedTenantID", schedule.TenantID);

            if (!_systemSettings.Value.IsOAS)
                ViewBag.PlayMessages = await _repository.GetPlayMessagesForTenantAsync(schedule.TenantID);

            return View(viewModel);
        }

        // ── GET: Schedule/Create ──────────────────────────────────────────────

        public async Task<IActionResult> Create()
        {
            var currentUser = await RequireCurrentUserAsync();
            if (currentUser == null)
                return RedirectToAction("Login", "Account");

            if (currentUser.UserRole == UserRole.BasicUser)
            {
                TempData["Error"] = "Du har inte behörighet att skapa scheman.";
                return RedirectToAction(nameof(Index));
            }

            List<Tenant> editableTenants;
            if (currentUser.UserRole.IsGlobalAdmin())
                editableTenants = await _repository.GetAllTenantsAsync();
            else
                editableTenants = currentUser.TenantAccess
                    .Where(ta => ta.CanEdit && ta.Tenant != null)
                    .Select(ta => ta.Tenant!)
                    .ToList();

            ViewBag.Tenants = editableTenants;
            ViewBag.CurrentUser = currentUser;
            ViewBag.SelectedTenantId = HttpContext.Session.GetInt32("SelectedTenantID") ?? currentUser.DefaultTenantID;

            return View();
        }

        // ── POST: Schedule/Create ─────────────────────────────────────────────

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

            if (await _repository.ScheduleNameExistsAsync(schedule.TenantID, schedule.ScheduleName, null))
                ModelState.AddModelError("ScheduleName", "Ett schema med detta namn finns redan för vald klient.");

            if (ModelState.IsValid)
            {
                schedule.CreatedBy = currentUser.Username;
                schedule.CreatedDate = DateTime.Now;
                schedule.ModifiedDate = DateTime.Now;

                var scheduleId = await _repository.CreateScheduleAsync(schedule);
                schedule.ScheduleID = scheduleId;

                await _auditService.LogScheduleCreatedAsync(currentUser.Username, schedule);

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

                var success = await _repository.SaveOpeningHoursAsync(scheduleId, defaultHours, currentUser.Username);

                if (success)
                {
                    TempData["Success"] = $"Schema '{schedule.ScheduleName}' skapades.";
                    return RedirectToAction(nameof(Details), new { id = scheduleId });
                }
                else
                {
                    TempData["Error"] = "Perioderna överlappar varandra. Kontrollera tiderna och försök igen.";

                    var reloadedSchedule = await _repository.GetScheduleByIdAsync(scheduleId);
                    ViewBag.Schedule = reloadedSchedule;
                    ViewBag.CanEdit = await CanUserEditScheduleAsync(currentUser, scheduleId);

                    if (!_systemSettings.Value.IsOAS && reloadedSchedule != null)
                        ViewBag.PlayMessages = await _repository.GetPlayMessagesForTenantAsync(reloadedSchedule.TenantID);

                    return View("OpeningHours", defaultHours);
                }
            }

            ViewBag.Tenants = currentUser.UserRole.IsGlobalAdmin()
                ? await _repository.GetAllTenantsAsync()
                : currentUser.TenantAccess.Where(ta => ta.CanEdit && ta.Tenant != null).Select(ta => ta.Tenant!).ToList();
            ViewBag.CurrentUser = currentUser;

            return View(schedule);
        }

        // ── GET: Schedule/GetOpeningHoursJson/5 ──────────────────────────────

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

        // ── GET: Schedule/Edit/5 ──────────────────────────────────────────────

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

            ViewBag.Tenants = currentUser.UserRole.IsGlobalAdmin()
                ? await _repository.GetAllTenantsAsync()
                : currentUser.TenantAccess.Where(ta => ta.Tenant != null).Select(ta => ta.Tenant!).ToList();
            ViewBag.CurrentUser = currentUser;

            return View(schedule);
        }

        // ── POST: Schedule/Edit/5 ─────────────────────────────────────────────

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

            if (await _repository.ScheduleNameExistsAsync(schedule.TenantID, schedule.ScheduleName, schedule.ScheduleID))
                ModelState.AddModelError("ScheduleName", "Ett annat schema har redan detta namn för den här klienten.");

            if (ModelState.IsValid)
            {
                schedule.ModifiedBy = currentUser.Username;
                schedule.ModifiedDate = DateTime.Now;

                await _repository.UpdateScheduleAsync(schedule);
                await _auditService.LogScheduleEditedAsync(currentUser.Username, existingSchedule, schedule);

                TempData["Success"] = "Schemat uppdaterades.";
                return RedirectToAction(nameof(Details), new { id = schedule.ScheduleID });
            }

            ViewBag.Tenants = currentUser.UserRole.IsGlobalAdmin()
                ? await _repository.GetAllTenantsAsync()
                : currentUser.TenantAccess.Where(ta => ta.Tenant != null).Select(ta => ta.Tenant!).ToList();
            ViewBag.CurrentUser = currentUser;

            return View(schedule);
        }

        // ── GET: Schedule/Delete/5 ────────────────────────────────────────────

        public async Task<IActionResult> Delete(int id)
        {
            var currentUser = await RequireCurrentUserAsync();
            if (currentUser == null)
                return RedirectToAction("Login", "Account");

            var schedule = await _repository.GetScheduleByIdAsync(id);
            if (schedule == null) return NotFound();

            if (currentUser.UserRole == UserRole.BasicUser)
            {
                TempData["Error"] = "Du har inte behörighet att ta bort scheman.";
                return RedirectToAction(nameof(Details), new { id });
            }

            ViewBag.CurrentUser = currentUser;

            return View(schedule);
        }

        // ── POST: Schedule/Delete/5 ───────────────────────────────────────────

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

            await _auditService.LogScheduleDeletedAsync(currentUser.Username, schedule);
            await _repository.DeleteScheduleAsync(id);

            TempData["Success"] = $"Schema '{schedule.ScheduleName}' borttaget.";
            return RedirectToAction(nameof(Index));
        }

        // ── GET: Schedule/Calendar/5 ──────────────────────────────────────────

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
            ViewBag.CanEdit = await CanUserEditScheduleAsync(currentUser, id);

            if (!_systemSettings.Value.IsOAS)
                ViewBag.PlayMessages = await _repository.GetPlayMessagesForTenantAsync(schedule.TenantID);

            HttpContext.Session.SetInt32("SelectedTenantID", schedule.TenantID);

            return View();
        }

        // ── GET: Schedule/GetScheduleStatusJson/5 ────────────────────────────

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

            var avalancheEnabled = _systemSettings.Value.AvalancheEnabled;
            return Json(new
            {
                status = status.Status,
                message = status.Message,
                audioFile = status.AudioFile,
                redirectNumber = status.RedirectNumber,
                clearCall = status.ClearCall,
                checkedDateTime = status.CheckedDateTime.ToString("yyyy-MM-dd HH:mm:ss"),
                isAvalancheActive = avalancheEnabled && status.IsAvalancheActive,
                avalancheAudioFile = avalancheEnabled ? status.AvalancheAudioFile : null
            });
        }

        // ── GET: Schedule/OpeningHours/5 ──────────────────────────────────────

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

            hours = hours.OrderBy(h => h.DayOfWeek == 0 ? 7 : h.DayOfWeek).ToList();

            ViewBag.Schedule = schedule;
            ViewBag.CanEdit = await CanUserEditScheduleAsync(currentUser, id);

            if (!_systemSettings.Value.IsOAS)
                ViewBag.PlayMessages = await _repository.GetPlayMessagesForTenantAsync(schedule.TenantID);

            HttpContext.Session.SetInt32("SelectedTenantID", schedule.TenantID);

            return View(hours);
        }

        // ── POST: Schedule/SaveOpeningHours ───────────────────────────────────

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
                TempData["Error"] = "Du har inte behörighet att ändra öppettiderna för det här schemat.";
                return RedirectToAction(nameof(Details), new { id = scheduleId });
            }

            if (ModelState.IsValid)
            {
                // Handle unchecked checkboxes — they don't post a value so must be read from form directly
                for (int i = 0; i < hours.Count; i++)
                {
                    hours[i].ScheduleID = scheduleId;

                    var clearCallKey = $"hours[{i}].ClearCall";
                    hours[i].ClearCall = Request.Form.ContainsKey(clearCallKey) &&
                                         Request.Form[clearCallKey].ToString().Contains("true");

                    var closed1Key = $"hours[{i}].Closed1_ClearCall";
                    hours[i].Closed1_ClearCall = Request.Form.ContainsKey(closed1Key)
                        ? Request.Form[closed1Key].ToString().Contains("true")
                        : false;

                    var closed2Key = $"hours[{i}].Closed2_ClearCall";
                    hours[i].Closed2_ClearCall = Request.Form.ContainsKey(closed2Key)
                        ? Request.Form[closed2Key].ToString().Contains("true")
                        : false;

                    var closed3Key = $"hours[{i}].Closed3_ClearCall";
                    hours[i].Closed3_ClearCall = Request.Form.ContainsKey(closed3Key)
                        ? Request.Form[closed3Key].ToString().Contains("true")
                        : false;
                }

                // Capture state before saving for the audit diff
                var oldHours = await _repository.GetOpeningHoursAsync(scheduleId);

                var success = await _repository.SaveOpeningHoursAsync(scheduleId, hours, currentUser.Username);

                if (success)
                {
                    await _auditService.LogOpeningHoursSavedAsync(
                        currentUser.Username, scheduleId, schedule.ScheduleName, oldHours, hours);

                    TempData["Success"] = "Öppettider uppdaterade!";
                    return RedirectToAction(nameof(Details), new { id = scheduleId });
                }
                else
                {
                    TempData["Error"] = "Perioderna överlappar varandra. Kontrollera tiderna och försök igen.";

                    ViewBag.Schedule = schedule;
                    ViewBag.CanEdit = await CanUserEditScheduleAsync(currentUser, scheduleId);

                    if (!_systemSettings.Value.IsOAS)
                        ViewBag.PlayMessages = await _repository.GetPlayMessagesForTenantAsync(schedule.TenantID);

                    return View("OpeningHours", hours);
                }
            }

            return RedirectToAction(nameof(OpeningHours), new { id = scheduleId });
        }

        // ── GET: Schedule/Status/5 ────────────────────────────────────────────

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

            if (!_systemSettings.Value.IsOAS)
                ViewBag.PlayMessages = await _repository.GetPlayMessagesForTenantAsync(schedule.TenantID);

            HttpContext.Session.SetInt32("SelectedTenantID", schedule.TenantID);

            return View(status);
        }
    }
}