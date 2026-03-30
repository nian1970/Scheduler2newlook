using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using SchedulerWeb.Data;
using SchedulerWeb.Models;
using SchedulerWeb.Services;

namespace SchedulerWeb.Controllers
{
    [Authorize]
    public class ExceptionController : Controller
    {
        private readonly IScheduleRepository _repository;
        private readonly IUserService _userService;
        private readonly ILogger<ExceptionController> _logger;
        private readonly IOptions<SystemSettings> _systemSettings;

        public ExceptionController(
            IScheduleRepository repository,
            IUserService userService,
            ILogger<ExceptionController> logger,
            IOptions<SystemSettings> systemSettings)
        {
            _repository = repository;
            _userService = userService;
            _logger = logger;
            _systemSettings = systemSettings;
        }

        #region Helper Methods

        /// <summary>
        /// Validates if current user can access (read) the schedule's tenant
        /// </summary>
        private async Task<(bool canAccess, AppUser? user, Schedule? schedule)> ValidateTenantAccessAsync(int scheduleId)
        {
            var schedule = await _repository.GetScheduleByIdAsync(scheduleId);
            if (schedule == null)
                return (false, null, null);

            var currentUser = await _userService.GetCurrentUserAsync();
            if (currentUser == null)
                return (false, null, schedule);

            if (currentUser.UserRole != UserRole.BasicUser)
                return (true, currentUser, schedule);

            var canAccess = await _userService.CanUserAccessTenantAsync(
                //currentUser.Username,
                currentUser.UserID,
                schedule.TenantID
            );

            return (canAccess, currentUser, schedule);
        }

        /// <summary>
        /// Validates if current user can edit the schedule (via tenant OR group access)
        /// </summary>
        /// 

        private async Task<(bool canEdit, AppUser? user, Schedule? schedule)> ValidateTenantEditAsync(int scheduleId)
        {
            var schedule = await _repository.GetScheduleByIdAsync(scheduleId);
            if (schedule == null)
                return (false, null, null);

            var currentUser = await _userService.GetCurrentUserAsync();
            if (currentUser == null)
                return (false, null, schedule);

            // Admin can do everything
            if (currentUser.UserRole != UserRole.BasicUser)
                return (true, currentUser, schedule);

            // Ungrouped schedule — any tenant CanEdit user has full access
            var isGrouped = await _repository.IsScheduleInAnyGroupAsync(scheduleId);
            if (!isGrouped)
                return (await _userService.CanUserEditTenantAsync(currentUser.UserID, schedule.TenantID), currentUser, schedule);

            // Grouped schedule — must have Edit or Admin level on the group
            var canEditViaGroup = await _repository.CanUserEditScheduleViaGroupAsync(currentUser.UserID, scheduleId);
            return (canEditViaGroup, currentUser, schedule);
        }
        //private async Task<(bool canEdit, AppUser? user, Schedule? schedule)> ValidateTenantEditAsync(int scheduleId)
        //{
        //    var schedule = await _repository.GetScheduleByIdAsync(scheduleId);
        //    if (schedule == null)
        //        return (false, null, null);

        //    var currentUser = await _userService.GetCurrentUserAsync();
        //    if (currentUser == null)
        //        return (false, null, schedule);

        //    if (currentUser.UserRole != UserRole.BasicUser)
        //        return (true, currentUser, schedule);

        //    // Check 1: tenant-level CanEdit — if yes, full access
        //    var canEditTenant = await _userService.CanUserEditTenantAsync(
        //        currentUser.UserID,
        //        schedule.TenantID
        //    );

        //    if (canEditTenant)
        //        return (true, currentUser, schedule);

        //    // Check 2: group-level edit permission — fallback for non-CanEdit tenant users
        //    var canEditViaGroup = await _repository.CanUserEditScheduleViaGroupAsync(
        //        currentUser.UserID,
        //        scheduleId
        //    );

        //    return (canEditViaGroup, currentUser, schedule);
        //}
        //private async Task<(bool canEdit, AppUser? user, Schedule? schedule)> ValidateTenantEditAsync(int scheduleId)
        //{
        //    var schedule = await _repository.GetScheduleByIdAsync(scheduleId);
        //    if (schedule == null)
        //        return (false, null, null);

        //    var currentUser = await _userService.GetCurrentUserAsync();
        //    if (currentUser == null)
        //        return (false, null, schedule);

        //    if (currentUser.UserRole != UserRole.BasicUser)
        //        return (true, currentUser, schedule);

        //    // Check tenant-level edit permission
        //    var canEditTenant = await _userService.CanUserEditTenantAsync(
        //        //currentUser.Username,
        //        currentUser.UserID,
        //        schedule.TenantID
        //    );

        //    if (!canEditTenant)
        //        return (false, currentUser, schedule);

        //    // Check group-level edit permission (NEW!)
        //    var canEditViaGroup = await _repository.CanUserEditScheduleViaGroupAsync(
        //        //currentUser.Username,
        //        currentUser.UserID,
        //        scheduleId
        //    );

        //    return (canEditViaGroup, currentUser, schedule);
        //}

        #endregion

        #region Get Events (Read-Only)

        // GET: Exception/GetEvents/5 (for FullCalendar AJAX)
        [HttpGet]
        public async Task<IActionResult> GetEvents(int scheduleId, DateTime? start, DateTime? end)
        {
            try
            {
                // Validate access
                var (canAccess, user, schedule) = await ValidateTenantAccessAsync(scheduleId);
                if (!canAccess)
                {
                    _logger.LogWarning(
                        "User {Username} attempted to access exceptions for schedule {ScheduleId} without permission",
                        user?.Username ?? "Unknown",
                        scheduleId
                    );
                    return Forbid();
                }

                var exceptions = await _repository.GetExceptionsAsync(scheduleId, start, end);

                var events = exceptions.Select(e => new
                {
                    id = e.ExceptionID,
                    title = e.ExceptionName,
                    start = e.StartDateTime.ToString("yyyy-MM-ddTHH:mm:ss"),
                    end = e.EndDateTime.ToString("yyyy-MM-ddTHH:mm:ss"),
                    color = e.IsAvalanche ? "#fd7e14" : (e.Status == "Open" ? "#28a745" : "#dc3545"),
                    extendedProps = new
                    {
                        type = e.ExceptionType,  // Keep for backward compatibility
                        exceptionTypeId = e.ExceptionTypeID,
                        status = e.Status,
                        audioFile = e.ClosedMessageAudioFile,
                        redirectNumber = e.RedirectToNumber,
                        clearCall = e.ClearCall,
                        isAvalanche = e.IsAvalanche,
                        isRecurring = e.IsRecurring,
                        recurrencePattern = e.RecurrencePattern,
                        recurrenceEndDate = e.RecurrenceEndDate?.ToString("yyyy-MM-dd"),
                        recurrenceGroupId = e.RecurrenceGroupID
                    }
                });

                return Json(events);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error loading calendar events for schedule {ScheduleId}", scheduleId);
                return StatusCode(500, "Error loading events");
            }
        }

        [HttpGet]
        public async Task<JsonResult> GetExceptionTypes(int scheduleId, int? currentExceptionTypeId = null)
        {
            try
            {
                var schedule = await _repository.GetScheduleByIdAsync(scheduleId);
                if (schedule == null)
                {
                    return new JsonResult(new { success = false, message = "Schedule not found" });
                }

                var types = await _repository.GetExceptionTypesForDropdownAsync(
                    schedule.TenantID,
                    currentExceptionTypeId
                );

                var dropdownItems = types.Select(t => new
                {
                    id = t.ExceptionTypeID,
                    name = t.DisplayName,  // Uses "TypeName -Deleted-" for inactive types
                    isActive = t.IsActive,
                    isSystem = t.IsSystem  // ← add this
                }).ToList();

                return new JsonResult(new { success = true, types = dropdownItems });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error loading exception types for schedule {ScheduleId}", scheduleId);
                return new JsonResult(new { success = false, message = "Error loading exception types" });
            }
        }

        // GET: Exception/Details/5
        [HttpGet]
        public async Task<IActionResult> Details(int id)
        {
            var exception = await _repository.GetExceptionByIdAsync(id);
            if (exception == null)
            {
                return NotFound();
            }

            // Validate access
            var (canAccess, user, schedule) = await ValidateTenantAccessAsync(exception.ScheduleID);
            if (!canAccess)
            {
                _logger.LogWarning(
                    "User {Username} attempted to view exception {ExceptionId} without permission",
                    user?.Username ?? "Unknown",
                    id
                );
                return Forbid();
            }

            return Json(exception);
        }

        #endregion

        #region Create Exception

        // GET: Exception/Create
        public async Task<IActionResult> Create(int scheduleId, DateTime? start, DateTime? end)
        {
            // Validate edit permission
            var (canEdit, user, schedule) = await ValidateTenantEditAsync(scheduleId);
            if (!canEdit)
            {
                TempData["Error"] = "You do not have permission to create exceptions for this schedule.";
                return RedirectToAction("Calendar", "Schedule", new { id = scheduleId });
            }

            if (schedule == null)
            {
                return NotFound();
            }

            var model = new ExceptionFormModel
            {
                ScheduleID = scheduleId,
                StartDateTime = start ?? DateTime.Now,
                EndDateTime = end ?? DateTime.Now.AddHours(1)
            };

            ViewBag.Schedule = schedule;
            return View(model);
        }

        // POST: Exception/Create
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(ExceptionFormModel model)
        {
            // Validate edit permission
            var (canEdit, user, schedule) = await ValidateTenantEditAsync(model.ScheduleID);
            if (!canEdit)
            {
                TempData["Error"] = "You do not have permission to create exceptions for this schedule.";
                return RedirectToAction("Calendar", "Schedule", new { id = model.ScheduleID });
            }

            if (ModelState.IsValid)
            {
                var exception = new ScheduleException
                {
                    ScheduleID = model.ScheduleID,
                    ExceptionName = model.ExceptionName,
                    StartDateTime = model.StartDateTime,
                    EndDateTime = model.EndDateTime,
                    ExceptionType = model.ExceptionType,
                    ExceptionTypeID = model.ExceptionTypeID,
                    Status = model.Status,
                    ClosedMessageAudioFile = model.ClosedMessageAudioFile,
                    RedirectToNumber = model.RedirectToNumber,
                    ClearCall = model.ClearCall,
                    IsRecurring = model.IsRecurring,
                    CreatedBy = user?.Username ?? "System",
                    CreatedDate = DateTime.Now,
                    ModifiedDate = DateTime.Now,
                    IsActive = true
                };

                await _repository.CreateExceptionAsync(exception);

                _logger.LogInformation(
                    "User {Username} created exception {ExceptionId} for schedule {ScheduleId}",
                    user?.Username,
                    exception.ExceptionID,
                    model.ScheduleID
                );

                return RedirectToAction("Calendar", "Schedule", new { id = model.ScheduleID });
            }

            ViewBag.Schedule = schedule;
            return View(model);
        }

        // POST: Exception/CreateAjax (for calendar drag/drop)
        [HttpPost]
        public async Task<IActionResult> CreateAjax([FromBody] ExceptionFormModel model)
        {
            try
            {
                // Validate edit permission
                var (canEdit, user, schedule) = await ValidateTenantEditAsync(model.ScheduleID);
                if (!canEdit)
                {
                    _logger.LogWarning(
                        "User {Username} attempted to create exception for schedule {ScheduleId} without permission",
                        user?.Username ?? "Unknown",
                        model.ScheduleID
                    );
                    return Json(new { success = false, message = "Access denied" });
                }

                if (schedule == null)
                {
                    return Json(new { success = false, message = "Schedule not found" });
                }

                if (string.IsNullOrWhiteSpace(model.ExceptionName))
                {
                    model.ExceptionName = "New Exception";
                }

                if (model.IsAvalanche && !_systemSettings.Value.AvalancheEnabled)
                {
                    return Json(new { success = false, message = "Lavin-funktionen är inte aktiverad" });
                }

                if (model.IsAvalanche && string.IsNullOrWhiteSpace(model.ClosedMessageAudioFile))
                {
                    return Json(new { success = false, message = "Lavin-avvikelser kräver ett meddelande" });
                }

                _logger.LogInformation("Received ExceptionTypeID: {TypeId}, ExceptionType: {Type}",
                model.ExceptionTypeID, model.ExceptionType);

                // ✅ CHECK FOR OVERLAPS
                var hasOverlap = await _repository.CheckExceptionOverlapAsync(
                    model.ScheduleID,
                    model.StartDateTime,
                    model.EndDateTime,
                    null,  // No exclusion for new exceptions
                    model.IsAvalanche
                );

                if (hasOverlap)
                {
                    _logger.LogWarning(
                        "User {Username} attempted to create overlapping exception for schedule {ScheduleId}",
                        user?.Username ?? "Unknown",
                        model.ScheduleID
                    );
                    return Json(new { success = false, message = "Händelsen överlappar med en befintlig händelse" });
                }

                var template = new ScheduleException
                {
                    ScheduleID = model.ScheduleID,
                    ExceptionName = model.ExceptionName,
                    StartDateTime = model.StartDateTime,
                    EndDateTime = model.EndDateTime,
                    ExceptionType = model.ExceptionType,
                    ExceptionTypeID = model.ExceptionTypeID,
                    Status = model.Status,
                    ClosedMessageAudioFile = model.ClosedMessageAudioFile,
                    RedirectToNumber = model.RedirectToNumber,
                    ClearCall = model.ClearCall,
                    IsAvalanche = model.IsAvalanche,
                    IsRecurring = model.IsRecurring,
                    RecurrencePattern = model.RecurrencePattern,
                    RecurrenceEndDate = model.RecurrenceEndDate,
                    CreatedBy = user?.Username ?? "System",
                    CreatedDate = DateTime.Now,
                    ModifiedDate = DateTime.Now,
                    IsActive = true
                };

                //// ✅ ADD THIS
                //_logger.LogInformation("=== CREATEAJAX DEBUG ===");
                //_logger.LogInformation("Model.RecurrenceEndDate: {EndDate}", model.RecurrenceEndDate);
                //_logger.LogInformation("Template.RecurrenceEndDate: {TemplateEndDate}", template.RecurrenceEndDate);

                if (model.IsRecurring && !string.IsNullOrEmpty(model.RecurrencePattern))
                {
                    // Generate recurring exceptions (skip closed days + skip time overlaps)
                    var openingHours = await _repository.GetOpeningHoursAsync(model.ScheduleID);
                    var recurrenceEnd = model.RecurrenceEndDate ?? template.StartDateTime.AddYears(5);
                    var existingExceptions = await _repository.GetExceptionsAsync(model.ScheduleID, template.StartDateTime, recurrenceEnd);
                    var recurrenceService = new RecurrenceService();
                    var exceptions = recurrenceService.GenerateRecurringExceptions(template, openingHours: openingHours, existingExceptions: existingExceptions);

                    int createdCount = 0;
                    foreach (var exception in exceptions)
                    {
                        await _repository.CreateExceptionAsync(exception);
                        createdCount++;
                    }

                    _logger.LogInformation(
                        "User {Username} created {Count} recurring exceptions for schedule {ScheduleId}",
                        user?.Username,
                        createdCount,
                        model.ScheduleID
                    );

                    return Json(new { success = true, count = createdCount, message = $"Skapade {createdCount} återkommande händerlser" });
                }
                else
                {
                    // Single exception
                    var id = await _repository.CreateExceptionAsync(template);

                    _logger.LogInformation(
                        "User {Username} created exception {ExceptionId} for schedule {ScheduleId}",
                        user?.Username,
                        id,
                        model.ScheduleID
                    );

                    return Json(new { success = true, id = id });
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error creating exception");
                return Json(new { success = false, message = ex.Message });
            }
        }

        #endregion

        #region Edit Exception

        // GET: Exception/Edit/5
        public async Task<IActionResult> Edit(int id)
        {
            var exception = await _repository.GetExceptionByIdAsync(id);
            if (exception == null)
            {
                return NotFound();
            }

            // Validate edit permission
            var (canEdit, user, schedule) = await ValidateTenantEditAsync(exception.ScheduleID);
            if (!canEdit)
            {
                TempData["Error"] = "You do not have permission to edit this exception.";
                return RedirectToAction("Calendar", "Schedule", new { id = exception.ScheduleID });
            }

            var model = new ExceptionFormModel
            {
                ExceptionID = exception.ExceptionID,
                ScheduleID = exception.ScheduleID,
                ExceptionName = exception.ExceptionName,
                StartDateTime = exception.StartDateTime,
                EndDateTime = exception.EndDateTime,
                ExceptionType = exception.ExceptionType,
                ExceptionTypeID = exception.ExceptionTypeID,
                Status = exception.Status,
                ClosedMessageAudioFile = exception.ClosedMessageAudioFile,
                RedirectToNumber = exception.RedirectToNumber,
                ClearCall = exception.ClearCall,
                IsRecurring = exception.IsRecurring
            };

            ViewBag.Schedule = schedule;
            return View(model);
        }

        // POST: Exception/Edit/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(int id, ExceptionFormModel model)
        {
            if (id != model.ExceptionID)
            {
                return NotFound();
            }

            var existingException = await _repository.GetExceptionByIdAsync(id);
            if (existingException == null)
            {
                return NotFound();
            }

            // Validate edit permission
            var (canEdit, user, schedule) = await ValidateTenantEditAsync(existingException.ScheduleID);
            if (!canEdit)
            {
                TempData["Error"] = "You do not have permission to edit this exception.";
                return RedirectToAction("Calendar", "Schedule", new { id = existingException.ScheduleID });
            }

            // ✅ DEBUG: Log what we received from the form
            _logger.LogInformation(
                "Edit Exception - Received from form: IsRecurring={IsRecurring}, Pattern={Pattern}, EndDate={EndDate}",
                model.IsRecurring,
                model.RecurrencePattern,
                model.RecurrenceEndDate
            );

            if (ModelState.IsValid)
            {
                var exception = new ScheduleException
                {
                    ExceptionID = model.ExceptionID,
                    ScheduleID = model.ScheduleID,
                    ExceptionName = model.ExceptionName,
                    StartDateTime = model.StartDateTime,
                    EndDateTime = model.EndDateTime,
                    ExceptionType = model.ExceptionType,
                    ExceptionTypeID = model.ExceptionTypeID,
                    Status = model.Status,
                    ClosedMessageAudioFile = model.ClosedMessageAudioFile,
                    RedirectToNumber = model.RedirectToNumber,
                    ClearCall = model.ClearCall,

                    // ✅ FIXED: Proper recurring logic
                    IsRecurring = model.IsRecurring,
                    RecurrencePattern = model.IsRecurring ? model.RecurrencePattern : null,
                    RecurrenceEndDate = model.IsRecurring ? model.RecurrenceEndDate : null,
                    RecurrenceGroupID = model.IsRecurring
                        ? (existingException.RecurrenceGroupID ?? Guid.NewGuid())
                        : null,

                    ModifiedBy = user?.Username ?? "System",
                    ModifiedDate = DateTime.Now
                };

                // ✅ DEBUG: Log what we're about to save
                _logger.LogInformation(
                    "Edit Exception - Saving to DB: ExceptionID={Id}, IsRecurring={IsRecurring}, Pattern={Pattern}, GroupID={GroupId}, EndDate={EndDate}",
                    exception.ExceptionID,
                    exception.IsRecurring,
                    exception.RecurrencePattern,
                    exception.RecurrenceGroupID,
                    exception.RecurrenceEndDate
                );

                await _repository.UpdateExceptionAsync(exception);

                // ✅ DEBUG: Verify what was saved
                var savedException = await _repository.GetExceptionByIdAsync(id);
                _logger.LogInformation(
                    "Edit Exception - Verified in DB: ExceptionID={Id}, IsRecurring={IsRecurring}, Pattern={Pattern}, GroupID={GroupId}",
                    savedException?.ExceptionID,
                    savedException?.IsRecurring,
                    savedException?.RecurrencePattern,
                    savedException?.RecurrenceGroupID
                );

                _logger.LogInformation(
                    "User {Username} updated exception {ExceptionId}",
                    user?.Username,
                    id
                );

                return RedirectToAction("Calendar", "Schedule", new { id = model.ScheduleID });
            }
            // ✅ DEBUG: Log ModelState errors if not valid
            if (!ModelState.IsValid)
            {
                foreach (var error in ModelState.Values.SelectMany(v => v.Errors))
                {
                    _logger.LogWarning("ModelState Error: {Error}", error.ErrorMessage);
                }
            }

            ViewBag.Schedule = schedule;
            return View(model);
        }



        
        // POST: Exception/UpdateAjax (for calendar drag/drop)
        [HttpPost]
        public async Task<IActionResult> UpdateAjax([FromBody] ExceptionUpdateModel model)
        {
            try
            {
                var exception = await _repository.GetExceptionByIdAsync(model.Id);
                if (exception == null)
                {
                    return Json(new { success = false, message = "Exception not found" });
                }

                //// Validate edit permission
                //var (canEdit, user, schedule) = await ValidateTenantEditAsync(exception.ScheduleID);
                //if (!canEdit)
                //{
                //    _logger.LogWarning(
                //        "User {Username} attempted to update exception {ExceptionId} without permission",
                //        user?.Username ?? "Unknown",
                //        model.Id
                //    );
                //    return Json(new { success = false, message = "Access denied" });
                //}
                // Validate edit permission
                var (canEdit, user, schedule) = await ValidateTenantEditAsync(exception.ScheduleID);
                if (!canEdit)
                {
                    _logger.LogWarning(
                        "User {Username} attempted to update exception {ExceptionId} without permission",
                        user?.Username ?? "Unknown",
                        model.Id
                    );
                    return Json(new { success = false, message = "Access denied" });
                }

                // ✅ CHECK FOR OVERLAPS (exclude current exception)
                var hasOverlap = await _repository.CheckExceptionOverlapAsync(
                    exception.ScheduleID,
                    model.Start,
                    model.End,
                    model.Id,  // Exclude self
                    exception.IsAvalanche
                );

                if (hasOverlap)
                {
                    _logger.LogWarning(
                        "User {Username} attempted to drag exception {ExceptionId} causing overlap",
                        user?.Username ?? "Unknown",
                        model.Id
                    );
                    return Json(new { success = false, message = "Händelsen överlappar med en befintlig händelse" });
                }
                exception.StartDateTime = model.Start;
                exception.EndDateTime = model.End;
                exception.ModifiedBy = user?.Username ?? "System";
                exception.ModifiedDate = DateTime.Now;

                var result = await _repository.UpdateExceptionAsync(exception);

                if (result)
                {
                    _logger.LogInformation(
                        "User {Username} moved exception {ExceptionId} (drag/drop)",
                        user?.Username,
                        model.Id
                    );

                    return Json(new { success = true });
                }
                else
                {
                    return Json(new { success = false, message = "Kunde inte uppdatera händelsen" });
                }
            }
            //    exception.StartDateTime = model.Start;
            //    exception.EndDateTime = model.End;
            //    exception.ModifiedBy = user?.Username ?? "System";
            //    exception.ModifiedDate = DateTime.Now;

            //    await _repository.UpdateExceptionAsync(exception);

            //    _logger.LogInformation(
            //        "User {Username} moved exception {ExceptionId} (drag/drop)",
            //        user?.Username,
            //        model.Id
            //    );

            //    return Json(new { success = true });
            //}
            //catch (Exception ex)
            //{
            //    _logger.LogError(ex, "Error updating exception via drag/drop");
            //    return Json(new { success = false, message = ex.Message });
            //}
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error updating exception via drag/drop. ExceptionId: {ExceptionId}, Message: {Message}", model.Id, ex.Message);
                return Json(new
                {
                    success = false,
                    message = !string.IsNullOrEmpty(ex.Message) ? ex.Message : "Ett oväntat fel uppstod vid uppdatering"
                });
            }
        }

        // POST: Exception/EditAjax (for calendar inline editing)
        [HttpPost]

        public async Task<IActionResult> EditAjax([FromBody] ExceptionFormModel model)
        {
            try
            {
                if (string.IsNullOrWhiteSpace(model.ExceptionName))
                {
                    return Json(new { success = false, message = "Exception name is required" });
                }

                if (model.IsAvalanche && !_systemSettings.Value.AvalancheEnabled)
                {
                    return Json(new { success = false, message = "Lavin-funktionen är inte aktiverad" });
                }

                if (model.IsAvalanche && string.IsNullOrWhiteSpace(model.ClosedMessageAudioFile))
                {
                    return Json(new { success = false, message = "Lavin-avvikelser kräver ett meddelande" });
                }

                var existingException = await _repository.GetExceptionByIdAsync(model.ExceptionID);
                if (existingException == null)
                {
                    return Json(new { success = false, message = "Exception not found" });
                }

                // Validate edit permission
                var (canEdit, user, schedule) = await ValidateTenantEditAsync(existingException.ScheduleID);
                if (!canEdit)
                {
                    _logger.LogWarning(
                        "User {Username} attempted to edit exception {ExceptionId} without permission",
                        user?.Username ?? "Unknown",
                        model.ExceptionID
                    );
                    return Json(new { success = false, message = "Access denied" });
                }

                // ✅ CHECK: Is user converting a one-time exception to recurring?
                bool convertingToRecurring = model.IsRecurring &&
                                             !existingException.IsRecurring &&
                                             !string.IsNullOrEmpty(model.RecurrencePattern);

                if (convertingToRecurring)
                {
                    // ✅ CONVERTING TO RECURRING - Use same approach as CreateAjax

                    // Create template for recurring series
                    var template = new ScheduleException
                    {
                        ScheduleID = model.ScheduleID,
                        ExceptionName = model.ExceptionName,
                        StartDateTime = model.StartDateTime,
                        EndDateTime = model.EndDateTime,
                        ExceptionType = model.ExceptionType,
                        ExceptionTypeID = model.ExceptionTypeID,
                        Status = model.Status,
                        ClosedMessageAudioFile = model.ClosedMessageAudioFile,
                        RedirectToNumber = model.RedirectToNumber,
                        ClearCall = model.ClearCall,
                        IsAvalanche = model.IsAvalanche,
                        IsRecurring = true,
                        RecurrencePattern = model.RecurrencePattern,
                        RecurrenceEndDate = model.RecurrenceEndDate,
                        CreatedBy = user?.Username ?? "System",
                        CreatedDate = DateTime.Now,
                        ModifiedDate = DateTime.Now,
                        IsActive = true
                    };

                    // Generate BEFORE touching the database so the original is safe if generation fails.
                    // Exclude the original row from the conflict list — it becomes the first occurrence.
                    var openingHours = await _repository.GetOpeningHoursAsync(model.ScheduleID);
                    var recurrenceEnd = model.RecurrenceEndDate ?? template.StartDateTime.AddYears(5);
                    var existingExceptions = (await _repository.GetExceptionsAsync(model.ScheduleID, template.StartDateTime, recurrenceEnd))
                        .Where(e => e.ExceptionID != model.ExceptionID)
                        .ToList();
                    var recurrenceService = new RecurrenceService();
                    var exceptions = recurrenceService.GenerateRecurringExceptions(template, openingHours: openingHours, existingExceptions: existingExceptions);

                    if (exceptions.Count == 0)
                    {
                        return Json(new { success = false, message = "Inga återkommande tillfällen kunde genereras för det valda mönstret" });
                    }

                    // Atomic: soft-delete original + insert all new rows in one transaction.
                    // If any insert fails the original is rolled back and stays intact.
                    var createdCount = await _repository.ConvertToRecurringAsync(model.ExceptionID, exceptions);

                    _logger.LogInformation(
                        "User {Username} converted exception {ExceptionId} to recurring series with {Count} occurrences",
                        user?.Username,
                        model.ExceptionID,
                        createdCount
                    );

                    return Json(new
                    {
                        success = true,
                        count = createdCount,
                        message = $"Converted to recurring with {createdCount} occurrences"
                    });
                }
                else
                {
                    // ✅ REGULAR EDIT (not converting to recurring)

                    // ✅ CHECK FOR OVERLAPS (exclude current exception)
                    var hasOverlap = await _repository.CheckExceptionOverlapAsync(
                        model.ScheduleID,
                        model.StartDateTime,
                        model.EndDateTime,
                        model.ExceptionID,  // Exclude self when editing
                        model.IsAvalanche
                    );

                    if (hasOverlap)
                    {
                        _logger.LogWarning(
                            "User {Username} attempted to edit exception {ExceptionId} causing overlap",
                            user?.Username ?? "Unknown",
                            model.ExceptionID
                        );
                        return Json(new { success = false, message = "Händelsen överlappar med en befintlig händelse" });
                    }

                    var exception = new ScheduleException
                    {
                        ExceptionID = model.ExceptionID,
                        ScheduleID = model.ScheduleID,
                        ExceptionName = model.ExceptionName,
                        StartDateTime = model.StartDateTime,
                        EndDateTime = model.EndDateTime,
                        ExceptionType = model.ExceptionType,
                        ExceptionTypeID = model.ExceptionTypeID,
                        Status = model.Status,
                        ClosedMessageAudioFile = model.ClosedMessageAudioFile,
                        RedirectToNumber = model.RedirectToNumber,
                        ClearCall = model.ClearCall,
                        IsAvalanche = model.IsAvalanche,
                        IsRecurring = model.IsRecurring,
                        RecurrencePattern = model.IsRecurring ? model.RecurrencePattern : null,
                        RecurrenceEndDate = model.IsRecurring ? model.RecurrenceEndDate : null,
                        RecurrenceGroupID = model.IsRecurring
                            ? (existingException.RecurrenceGroupID ?? Guid.NewGuid())
                            : null,
                        ModifiedBy = user?.Username ?? "System",
                        ModifiedDate = DateTime.Now
                    };

                    var result = await _repository.UpdateExceptionAsync(exception);

                    if (result)
                    {
                        _logger.LogInformation(
                            "User {Username} updated exception {ExceptionId} (inline edit)",
                            user?.Username,
                            model.ExceptionID
                        );

                        return Json(new { success = true });
                    }
                    else
                    {
                        return Json(new { success = false, message = "Update failed" });
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error updating exception inline");
                return Json(new { success = false, message = "An error occurred" });
            }
        }

        #endregion


        // POST: Exception/EditRecurringSeries
        [HttpPost]
        public async Task<IActionResult> EditRecurringSeries([FromBody] EditRecurringSeriesModel model)
        {
            try
            {
                if (!ModelState.IsValid)
                {
                    return Json(new { success = false, message = "Invalid data" });
                }

                if (!Guid.TryParse(model.RecurrenceGroupId, out var recurrenceGroupId))
                {
                    return Json(new { success = false, message = "Invalid recurrence group ID" });
                }

                // Parse start and end times
                if (!DateTime.TryParse(model.StartDateTime, out var startDateTime))
                {
                    return Json(new { success = false, message = "Invalid start date/time" });
                }

                if (!DateTime.TryParse(model.EndDateTime, out var endDateTime))
                {
                    return Json(new { success = false, message = "Invalid end date/time" });
                }

                // Extract time of day (ignore date part)
                var newStartTime = startDateTime.TimeOfDay;
                var newEndTime = endDateTime.TimeOfDay;

                // Get one exception from the series to check permissions
                var sampleException = await _repository.GetExceptionByRecurrenceGroupAsync(recurrenceGroupId);

                if (sampleException == null)
                {
                    return Json(new { success = false, message = "Series not found" });
                }

                // Validate edit permission
                var (canEdit, user, schedule) = await ValidateTenantEditAsync(sampleException.ScheduleID);
                if (!canEdit)
                {
                    _logger.LogWarning(
                        "User {Username} attempted to edit recurring series {GroupId} without permission",
                        user?.Username ?? "Unknown",
                        model.RecurrenceGroupId
                    );
                    return Json(new { success = false, message = "Access denied" });
                }

                // Update all exceptions in the series
                var rowsAffected = await _repository.UpdateRecurringSeriesAsync(
                    recurrenceGroupId,
                    model.ExceptionName,
                    model.ExceptionType,
                    model.ExceptionTypeId,
                    model.Status,
                    model.ClosedMessageAudioFile,
                    model.RedirectToNumber,
                    model.ClearCall,
                    newStartTime,      // NEW: Pass time of day
                    newEndTime,        // NEW: Pass time of day
                    user?.Username ?? "System"
                );

                _logger.LogInformation(
                    "User {Username} updated recurring series {GroupId} ({Count} exceptions, '{ExceptionName}', time: {Start}-{End})",
                    user?.Username,
                    model.RecurrenceGroupId,
                    rowsAffected,
                    model.ExceptionName,
                    newStartTime.ToString(@"hh\:mm"),
                    newEndTime.ToString(@"hh\:mm")
                );

                return Json(new
                {
                    success = true,
                    count = rowsAffected,
                    message = $"Updated {rowsAffected} occurrences in the series"
                });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error editing recurring series {GroupId}", model.RecurrenceGroupId);
                return Json(new { success = false, message = ex.Message });
            }
        }



        #region Delete Exception

        // POST: Exception/Delete/5
        [HttpPost]
        public async Task<IActionResult> Delete(int id)
        {
            try
            {
                var exception = await _repository.GetExceptionByIdAsync(id);
                if (exception == null)
                {
                    return Json(new { success = false, message = "Exception not found" });
                }

                // Validate edit permission
                var (canEdit, user, schedule) = await ValidateTenantEditAsync(exception.ScheduleID);
                if (!canEdit)
                {
                    _logger.LogWarning(
                        "User {Username} attempted to delete exception {ExceptionId} without permission",
                        user?.Username ?? "Unknown",
                        id
                    );
                    return Json(new { success = false, message = "Access denied" });
                }

                await _repository.DeleteExceptionAsync(id);

                _logger.LogInformation(
                    "User {Username} deleted exception {ExceptionId} ({ExceptionName})",
                    user?.Username,
                    id,
                    exception.ExceptionName
                );

                return Json(new { success = true });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Fel vid borttagning av händelse {ExceptionId}", id);
                return Json(new { success = false, message = ex.Message });
            }
        }

        // POST: Exception/DeleteSeries

        [HttpPost]
        public async Task<IActionResult> DeleteSeries(string groupId)
        {
            try
            {
                if (!Guid.TryParse(groupId, out var recurrenceGroupId))
                {
                    return Json(new { success = false, message = "Invalid group ID" });
                }

                // ✅ FIXED: Get one exception directly by RecurrenceGroupID
                var sampleException = await _repository.GetExceptionByRecurrenceGroupAsync(recurrenceGroupId);

                if (sampleException == null)
                {
                    return Json(new { success = false, message = "Series not found" });
                }

                // Validate edit permission
                var (canEdit, user, schedule) = await ValidateTenantEditAsync(sampleException.ScheduleID);
                if (!canEdit)
                {
                    _logger.LogWarning(
                        "User {Username} attempted to delete recurring series {GroupId} without permission",
                        user?.Username ?? "Unknown",
                        groupId
                    );
                    return Json(new { success = false, message = "Access denied" });
                }

                var count = await _repository.GetRecurringSeriesCountAsync(recurrenceGroupId);
                await _repository.DeleteRecurringSeriesAsync(recurrenceGroupId);

                _logger.LogInformation(
                    "User {Username} deleted recurring series {GroupId} ({Count} exceptions, '{ExceptionName}')",
                    user?.Username,
                    groupId,
                    count,
                    sampleException.ExceptionName
                );

                return Json(new { success = true, count = count, message = $"Tog bort {count} återkommande händelser" });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Fel vid borttagande av händerlser {GroupId}", groupId);
                return Json(new { success = false, message = ex.Message });
            }
        }


        // POST: Exception/RemoveHolidays
        [HttpPost]
        public async Task<IActionResult> RemoveHolidays(int scheduleId)
        {
            try
            {
                var currentUser = await _userService.GetCurrentUserAsync();
                if (currentUser == null)
                    return Json(new { success = false, message = "Unauthorized" });

                var schedule = await _repository.GetScheduleByIdAsync(scheduleId);
                if (schedule == null)
                    return Json(new { success = false, message = "Schedule not found" });

                // Validate edit permission
                var (canEdit, user, _) = await ValidateTenantEditAsync(scheduleId);
                if (!canEdit)
                {
                    return Json(new { success = false, message = "Access denied" });
                }

                var count = await _repository.RemoveHolidaysAsync(scheduleId);

                _logger.LogInformation(
                    "User {Username} removed {Count} holidays from schedule {ScheduleId}",
                    user?.Username,
                    count,
                    scheduleId
                );

                return Json(new { success = true, count = count });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error removing holidays from schedule {ScheduleId}", scheduleId);
                return Json(new { success = false, message = ex.Message });
            }
        }



        #endregion
    }

    public class ExceptionUpdateModel
    {
        public int Id { get; set; }
        public DateTime Start { get; set; }
        public DateTime End { get; set; }
    }

    public class EditRecurringSeriesModel
    {
        public string RecurrenceGroupId { get; set; } = string.Empty;
        public string ExceptionName { get; set; } = string.Empty;
        public string ExceptionType { get; set; } = "Custom";
        public int? ExceptionTypeId { get; set; }
        public string Status { get; set; } = "Closed";
        public string? ClosedMessageAudioFile { get; set; }
        public string? RedirectToNumber { get; set; }
        public bool ClearCall { get; set; } = true;

        // NEW: Add date/time fields
        public string StartDateTime { get; set; } = string.Empty;  // ISO format: "2026-02-03T14:00"
        public string EndDateTime { get; set; } = string.Empty;    // ISO format: "2026-02-03T15:00"
    }
    public class ExceptionFormModel
    {
        public int ExceptionID { get; set; }
        public int ScheduleID { get; set; }
        public string ExceptionName { get; set; } = string.Empty;
        public DateTime StartDateTime { get; set; }
        public DateTime EndDateTime { get; set; }

        // OLD: Keep for backward compatibility
        public string ExceptionType { get; set; } = "Custom";

        // NEW: Add this property
        public int? ExceptionTypeID { get; set; }  // ← ADD THIS

        public string Status { get; set; } = "Closed";
        public string? ClosedMessageAudioFile { get; set; }
        public string? RedirectToNumber { get; set; }
        public bool ClearCall { get; set; } = true;
        public bool IsRecurring { get; set; }
        public string? RecurrencePattern { get; set; }
        public DateTime? RecurrenceEndDate { get; set; }
        public bool IsAvalanche { get; set; } = false;
    }

}


