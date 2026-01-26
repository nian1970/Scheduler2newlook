using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SchedulerWeb.Data;
using SchedulerWeb.Models;
using SchedulerWeb.Models.ViewModels;
using SchedulerWeb.Services;

namespace SchedulerWeb.Controllers
{
    [Authorize]
    public class ExceptionController : Controller
    {
        private readonly IScheduleRepository _repository;
        private readonly IUserService _userService;
        private readonly ILogger<ExceptionController> _logger;

        public ExceptionController(
            IScheduleRepository repository,
            IUserService userService,
            ILogger<ExceptionController> logger)
        {
            _repository = repository;
            _userService = userService;
            _logger = logger;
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

            if (currentUser.IsAdmin)
                return (true, currentUser, schedule);

            var canAccess = await _userService.CanUserAccessTenantAsync(
                currentUser.Username,
                schedule.TenantID
            );

            return (canAccess, currentUser, schedule);
        }

        /// <summary>
        /// Validates if current user can edit the schedule (via tenant OR group access)
        /// </summary>
        private async Task<(bool canEdit, AppUser? user, Schedule? schedule)> ValidateTenantEditAsync(int scheduleId)
        {
            var schedule = await _repository.GetScheduleByIdAsync(scheduleId);
            if (schedule == null)
                return (false, null, null);

            var currentUser = await _userService.GetCurrentUserAsync();
            if (currentUser == null)
                return (false, null, schedule);

            if (currentUser.IsAdmin)
                return (true, currentUser, schedule);

            // Check tenant-level edit permission
            var canEditTenant = await _userService.CanUserEditTenantAsync(
                currentUser.Username,
                schedule.TenantID
            );

            if (canEditTenant)
                return (true, currentUser, schedule);

            // Check group-level edit permission (NEW!)
            var canEditViaGroup = await _repository.CanUserEditScheduleViaGroupAsync(
                currentUser.Username,
                scheduleId
            );

            return (canEditViaGroup, currentUser, schedule);
        }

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
                    color = e.Status == "Open" ? "#28a745" : "#dc3545",
                    extendedProps = new
                    {
                        type = e.ExceptionType,
                        status = e.Status,
                        audioFile = e.ClosedMessageAudioFile,
                        redirectNumber = e.RedirectToNumber,
                        clearCall = e.ClearCall,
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

                var template = new ScheduleException
                {
                    ScheduleID = model.ScheduleID,
                    ExceptionName = model.ExceptionName,
                    StartDateTime = model.StartDateTime,
                    EndDateTime = model.EndDateTime,
                    ExceptionType = model.ExceptionType,
                    Status = model.Status,
                    ClosedMessageAudioFile = model.ClosedMessageAudioFile,
                    RedirectToNumber = model.RedirectToNumber,
                    ClearCall = model.ClearCall,
                    IsRecurring = model.IsRecurring,
                    RecurrencePattern = model.RecurrencePattern,
                    RecurrenceEndDate = model.RecurrenceEndDate,
                    CreatedBy = user?.Username ?? "System",
                    CreatedDate = DateTime.Now,
                    ModifiedDate = DateTime.Now,
                    IsActive = true
                };

                if (model.IsRecurring && !string.IsNullOrEmpty(model.RecurrencePattern))
                {
                    // Generate recurring exceptions
                    var recurrenceService = new RecurrenceService();
                    var exceptions = recurrenceService.GenerateRecurringExceptions(template);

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

                    return Json(new { success = true, count = createdCount, message = $"Created {createdCount} recurring exceptions" });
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
                    Status = model.Status,
                    ClosedMessageAudioFile = model.ClosedMessageAudioFile,
                    RedirectToNumber = model.RedirectToNumber,
                    ClearCall = model.ClearCall,
                    IsRecurring = model.IsRecurring,
                    ModifiedBy = user?.Username ?? "System",
                    ModifiedDate = DateTime.Now
                };

                await _repository.UpdateExceptionAsync(exception);

                _logger.LogInformation(
                    "User {Username} updated exception {ExceptionId}",
                    user?.Username,
                    id
                );

                return RedirectToAction("Calendar", "Schedule", new { id = model.ScheduleID });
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

                exception.StartDateTime = model.Start;
                exception.EndDateTime = model.End;
                exception.ModifiedBy = user?.Username ?? "System";
                exception.ModifiedDate = DateTime.Now;

                await _repository.UpdateExceptionAsync(exception);

                _logger.LogInformation(
                    "User {Username} moved exception {ExceptionId} (drag/drop)",
                    user?.Username,
                    model.Id
                );

                return Json(new { success = true });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error updating exception via drag/drop");
                return Json(new { success = false, message = ex.Message });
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

                var exception = new ScheduleException
                {
                    ExceptionID = model.ExceptionID,
                    ScheduleID = model.ScheduleID,
                    ExceptionName = model.ExceptionName,
                    StartDateTime = model.StartDateTime,
                    EndDateTime = model.EndDateTime,
                    ExceptionType = model.ExceptionType,
                    Status = model.Status,
                    ClosedMessageAudioFile = model.ClosedMessageAudioFile,
                    RedirectToNumber = model.RedirectToNumber,
                    ClearCall = model.ClearCall,
                    IsRecurring = model.IsRecurring,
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
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error updating exception inline");
                return Json(new { success = false, message = ex.Message });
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
        //public async Task<IActionResult> EditRecurringSeries([FromBody] EditRecurringSeriesModel model)
        //{
        //    try
        //    {
        //        if (!ModelState.IsValid)
        //        {
        //            return Json(new { success = false, message = "Invalid data" });
        //        }

        //        if (!Guid.TryParse(model.RecurrenceGroupId, out var recurrenceGroupId))
        //        {
        //            return Json(new { success = false, message = "Invalid recurrence group ID" });
        //        }

        //        // Get one exception from the series to check permissions
        //        var sampleException = await _repository.GetExceptionByRecurrenceGroupAsync(recurrenceGroupId);

        //        if (sampleException == null)
        //        {
        //            return Json(new { success = false, message = "Series not found" });
        //        }

        //        // Validate edit permission
        //        var (canEdit, user, schedule) = await ValidateTenantEditAsync(sampleException.ScheduleID);
        //        if (!canEdit)
        //        {
        //            _logger.LogWarning(
        //                "User {Username} attempted to edit recurring series {GroupId} without permission",
        //                user?.Username ?? "Unknown",
        //                model.RecurrenceGroupId
        //            );
        //            return Json(new { success = false, message = "Access denied" });
        //        }

        //        // Update all exceptions in the series
        //        var rowsAffected = await _repository.UpdateRecurringSeriesAsync(
        //            recurrenceGroupId,
        //            model.ExceptionName,
        //            model.ExceptionType,
        //            model.Status,
        //            model.ClosedMessageAudioFile,
        //            model.RedirectToNumber,
        //            model.ClearCall,
        //            user?.Username ?? "System"
        //        );

        //        _logger.LogInformation(
        //            "User {Username} updated recurring series {GroupId} ({Count} exceptions, '{ExceptionName}')",
        //            user?.Username,
        //            model.RecurrenceGroupId,
        //            rowsAffected,
        //            model.ExceptionName
        //        );

        //        return Json(new
        //        {
        //            success = true,
        //            count = rowsAffected,
        //            message = $"Updated {rowsAffected} occurrences in the series"
        //        });
        //    }
        //    catch (Exception ex)
        //    {
        //        _logger.LogError(ex, "Error editing recurring series {GroupId}", model.RecurrenceGroupId);
        //        return Json(new { success = false, message = ex.Message });
        //    }
        //}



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
                _logger.LogError(ex, "Error deleting exception {ExceptionId}", id);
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

                return Json(new { success = true, count = count, message = $"Deleted {count} recurring exceptions" });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error deleting recurring series {GroupId}", groupId);
                return Json(new { success = false, message = ex.Message });
            }
        }
        //[HttpPost]
        //public async Task<IActionResult> DeleteSeries(string groupId)
        //{
        //    try
        //    {
        //        if (!Guid.TryParse(groupId, out var recurrenceGroupId))
        //        {
        //            return Json(new { success = false, message = "Invalid group ID" });
        //        }

        //        // Get one exception from the series to check permissions
        //        var allExceptions = await _repository.GetExceptionsAsync(
        //            0,
        //            DateTime.Now.AddYears(-1),
        //            DateTime.Now.AddYears(5)
        //        );

        //        var sampleException = allExceptions
        //            .FirstOrDefault(e => e.RecurrenceGroupID == recurrenceGroupId);

        //        if (sampleException == null)
        //        {
        //            return Json(new { success = false, message = "Series not found" });
        //        }

        //        // Validate edit permission
        //        var (canEdit, user, schedule) = await ValidateTenantEditAsync(sampleException.ScheduleID);
        //        if (!canEdit)
        //        {
        //            _logger.LogWarning(
        //                "User {Username} attempted to delete recurring series {GroupId} without permission",
        //                user?.Username ?? "Unknown",
        //                groupId
        //            );
        //            return Json(new { success = false, message = "Access denied" });
        //        }

        //        var count = await _repository.GetRecurringSeriesCountAsync(recurrenceGroupId);
        //        await _repository.DeleteRecurringSeriesAsync(recurrenceGroupId);

        //        _logger.LogInformation(
        //            "User {Username} deleted recurring series {GroupId} ({Count} exceptions, '{ExceptionName}')",
        //            user?.Username,
        //            groupId,
        //            count,
        //            sampleException.ExceptionName
        //        );

        //        return Json(new { success = true, count = count, message = $"Deleted {count} recurring exceptions" });
        //    }
        //    catch (Exception ex)
        //    {
        //        _logger.LogError(ex, "Error deleting recurring series {GroupId}", groupId);
        //        return Json(new { success = false, message = ex.Message });
        //    }
        //}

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
        public string Status { get; set; } = "Closed";
        public string? ClosedMessageAudioFile { get; set; }
        public string? RedirectToNumber { get; set; }
        public bool ClearCall { get; set; } = true;

        // NEW: Add date/time fields
        public string StartDateTime { get; set; } = string.Empty;  // ISO format: "2026-02-03T14:00"
        public string EndDateTime { get; set; } = string.Empty;    // ISO format: "2026-02-03T15:00"
    }
}


//using Microsoft.AspNetCore.Authorization;
//using Microsoft.AspNetCore.Mvc;
//using SchedulerWeb.Data;
//using SchedulerWeb.Models;
//using SchedulerWeb.Models.ViewModels;
//using SchedulerWeb.Services;

//namespace SchedulerWeb.Controllers
//{
//    [Authorize]
//    public class ExceptionController : Controller
//    {
//        private readonly IScheduleRepository _repository;
//        private readonly IUserService _userService;
//        private readonly ILogger<ExceptionController> _logger;
//        private readonly IScheduleRepository _scheduleRepository;

//        public ExceptionController(
//            IScheduleRepository repository,
//            IUserService userService,
//            ILogger<ExceptionController> logger)
//        {
//            _repository = repository;
//            _userService = userService;
//            _logger = logger;
//        }

//        #region Helper Methods

//        /// <summary>
//        /// Validates if current user can access (read) the schedule's tenant
//        /// </summary>
//        private async Task<(bool canAccess, AppUser? user, Schedule? schedule)> ValidateTenantAccessAsync(int scheduleId)
//        {
//            var schedule = await _repository.GetScheduleByIdAsync(scheduleId);
//            if (schedule == null)
//                return (false, null, null);

//            var currentUser = await _userService.GetCurrentUserAsync();
//            if (currentUser == null)
//                return (false, null, schedule);

//            if (currentUser.IsAdmin)
//                return (true, currentUser, schedule);

//            var canAccess = await _userService.CanUserAccessTenantAsync(
//                currentUser.Username,
//                schedule.TenantID
//            );

//            return (canAccess, currentUser, schedule);
//        }

//        /// <summary>
//        /// Validates if current user can edit the schedule's tenant
//        /// </summary>
//        private async Task<(bool canEdit, AppUser? user, Schedule? schedule)> ValidateTenantEditAsync(int scheduleId)
//        {
//            var schedule = await _repository.GetScheduleByIdAsync(scheduleId);
//            if (schedule == null)
//                return (false, null, null);

//            var currentUser = await _userService.GetCurrentUserAsync();
//            if (currentUser == null)
//                return (false, null, schedule);

//            if (currentUser.IsAdmin)
//                return (true, currentUser, schedule);

//            var canEdit = await _userService.CanUserEditTenantAsync(
//                currentUser.Username,
//                schedule.TenantID
//            );

//            return (canEdit, currentUser, schedule);
//        }

//        #endregion

//        #region Get Events (Read-Only)

//        // GET: Exception/GetEvents/5 (for FullCalendar AJAX)
//        [HttpGet]
//        public async Task<IActionResult> GetEvents(int scheduleId, DateTime? start, DateTime? end)
//        {
//            try
//            {
//                // Validate access
//                var (canAccess, user, schedule) = await ValidateTenantAccessAsync(scheduleId);
//                if (!canAccess)
//                {
//                    _logger.LogWarning(
//                        "User {Username} attempted to access exceptions for schedule {ScheduleId} without permission",
//                        user?.Username ?? "Unknown",
//                        scheduleId
//                    );
//                    return Forbid();
//                }

//                var exceptions = await _repository.GetExceptionsAsync(scheduleId, start, end);

//                var events = exceptions.Select(e => new
//                {
//                    id = e.ExceptionID,
//                    title = e.ExceptionName,
//                    start = e.StartDateTime.ToString("yyyy-MM-ddTHH:mm:ss"),
//                    end = e.EndDateTime.ToString("yyyy-MM-ddTHH:mm:ss"),
//                    color = e.Status == "Open" ? "#28a745" : "#dc3545",
//                    extendedProps = new
//                    {
//                        type = e.ExceptionType,
//                        status = e.Status,
//                        audioFile = e.ClosedMessageAudioFile,
//                        redirectNumber = e.RedirectToNumber,
//                        clearCall = e.ClearCall,
//                        isRecurring = e.IsRecurring,
//                        recurrencePattern = e.RecurrencePattern,
//                        recurrenceEndDate = e.RecurrenceEndDate?.ToString("yyyy-MM-dd"),
//                        recurrenceGroupId = e.RecurrenceGroupID
//                    }
//                });

//                return Json(events);
//            }
//            catch (Exception ex)
//            {
//                _logger.LogError(ex, "Error loading calendar events for schedule {ScheduleId}", scheduleId);
//                return StatusCode(500, "Error loading events");
//            }
//        }

//        // GET: Exception/Details/5
//        [HttpGet]
//        public async Task<IActionResult> Details(int id)
//        {
//            var exception = await _repository.GetExceptionByIdAsync(id);
//            if (exception == null)
//            {
//                return NotFound();
//            }

//            // Validate access
//            var (canAccess, user, schedule) = await ValidateTenantAccessAsync(exception.ScheduleID);
//            if (!canAccess)
//            {
//                _logger.LogWarning(
//                    "User {Username} attempted to view exception {ExceptionId} without permission",
//                    user?.Username ?? "Unknown",
//                    id
//                );
//                return Forbid();
//            }

//            return Json(exception);
//        }

//        #endregion

//        #region Create Exception

//        // GET: Exception/Create
//        public async Task<IActionResult> Create(int scheduleId, DateTime? start, DateTime? end)
//        {
//            // Validate edit permission
//            var (canEdit, user, schedule) = await ValidateTenantEditAsync(scheduleId);
//            if (!canEdit)
//            {
//                TempData["Error"] = "You do not have permission to create exceptions for this schedule.";
//                return RedirectToAction("Calendar", "Schedule", new { id = scheduleId });
//            }

//            if (schedule == null)
//            {
//                return NotFound();
//            }

//            var model = new ExceptionFormModel
//            {
//                ScheduleID = scheduleId,
//                StartDateTime = start ?? DateTime.Now,
//                EndDateTime = end ?? DateTime.Now.AddHours(1)
//            };

//            ViewBag.Schedule = schedule;
//            return View(model);
//        }

//        // POST: Exception/Create
//        [HttpPost]
//        [ValidateAntiForgeryToken]
//        public async Task<IActionResult> Create(ExceptionFormModel model)
//        {
//            // Validate edit permission
//            var (canEdit, user, schedule) = await ValidateTenantEditAsync(model.ScheduleID);
//            if (!canEdit)
//            {
//                TempData["Error"] = "You do not have permission to create exceptions for this schedule.";
//                return RedirectToAction("Calendar", "Schedule", new { id = model.ScheduleID });
//            }

//            if (ModelState.IsValid)
//            {
//                var exception = new ScheduleException
//                {
//                    ScheduleID = model.ScheduleID,
//                    ExceptionName = model.ExceptionName,
//                    StartDateTime = model.StartDateTime,
//                    EndDateTime = model.EndDateTime,
//                    ExceptionType = model.ExceptionType,
//                    Status = model.Status,
//                    ClosedMessageAudioFile = model.ClosedMessageAudioFile,
//                    RedirectToNumber = model.RedirectToNumber,
//                    ClearCall = model.ClearCall,
//                    IsRecurring = model.IsRecurring,
//                    CreatedBy = user?.Username ?? "System",
//                    CreatedDate = DateTime.Now,
//                    ModifiedDate = DateTime.Now,
//                    IsActive = true
//                };

//                await _repository.CreateExceptionAsync(exception);

//                _logger.LogInformation(
//                    "User {Username} created exception {ExceptionId} for schedule {ScheduleId}",
//                    user?.Username,
//                    exception.ExceptionID,
//                    model.ScheduleID
//                );

//                return RedirectToAction("Calendar", "Schedule", new { id = model.ScheduleID });
//            }

//            ViewBag.Schedule = schedule;
//            return View(model);
//        }

//        // POST: Exception/CreateAjax (for calendar drag/drop)
//        [HttpPost]
//        public async Task<IActionResult> CreateAjax([FromBody] ExceptionFormModel model)
//        {
//            try
//            {
//                // Validate edit permission
//                var (canEdit, user, schedule) = await ValidateTenantEditAsync(model.ScheduleID);
//                if (!canEdit)
//                {
//                    _logger.LogWarning(
//                        "User {Username} attempted to create exception for schedule {ScheduleId} without permission",
//                        user?.Username ?? "Unknown",
//                        model.ScheduleID
//                    );
//                    return Json(new { success = false, message = "Access denied" });
//                }

//                if (schedule == null)
//                {
//                    return Json(new { success = false, message = "Schedule not found" });
//                }

//                if (string.IsNullOrWhiteSpace(model.ExceptionName))
//                {
//                    model.ExceptionName = "New Exception";
//                }

//                var template = new ScheduleException
//                {
//                    ScheduleID = model.ScheduleID,
//                    ExceptionName = model.ExceptionName,
//                    StartDateTime = model.StartDateTime,
//                    EndDateTime = model.EndDateTime,
//                    ExceptionType = model.ExceptionType,
//                    Status = model.Status,
//                    ClosedMessageAudioFile = model.ClosedMessageAudioFile,
//                    RedirectToNumber = model.RedirectToNumber,
//                    ClearCall = model.ClearCall,
//                    IsRecurring = model.IsRecurring,
//                    RecurrencePattern = model.RecurrencePattern,
//                    RecurrenceEndDate = model.RecurrenceEndDate,
//                    CreatedBy = user?.Username ?? "System",
//                    CreatedDate = DateTime.Now,
//                    ModifiedDate = DateTime.Now,
//                    IsActive = true
//                };

//                if (model.IsRecurring && !string.IsNullOrEmpty(model.RecurrencePattern))
//                {
//                    // Generate recurring exceptions
//                    var recurrenceService = new RecurrenceService();
//                    var exceptions = recurrenceService.GenerateRecurringExceptions(template);

//                    int createdCount = 0;
//                    foreach (var exception in exceptions)
//                    {
//                        await _repository.CreateExceptionAsync(exception);
//                        createdCount++;
//                    }

//                    _logger.LogInformation(
//                        "User {Username} created {Count} recurring exceptions for schedule {ScheduleId}",
//                        user?.Username,
//                        createdCount,
//                        model.ScheduleID
//                    );

//                    return Json(new { success = true, count = createdCount, message = $"Created {createdCount} recurring exceptions" });
//                }
//                else
//                {
//                    // Single exception
//                    var id = await _repository.CreateExceptionAsync(template);

//                    _logger.LogInformation(
//                        "User {Username} created exception {ExceptionId} for schedule {ScheduleId}",
//                        user?.Username,
//                        id,
//                        model.ScheduleID
//                    );

//                    return Json(new { success = true, id = id });
//                }
//            }
//            catch (Exception ex)
//            {
//                _logger.LogError(ex, "Error creating exception");
//                return Json(new { success = false, message = ex.Message });
//            }
//        }

//        #endregion

//        #region Edit Exception

//        // GET: Exception/Edit/5
//        public async Task<IActionResult> Edit(int id)
//        {
//            var exception = await _repository.GetExceptionByIdAsync(id);
//            if (exception == null)
//            {
//                return NotFound();
//            }

//            // Validate edit permission
//            var (canEdit, user, schedule) = await ValidateTenantEditAsync(exception.ScheduleID);
//            if (!canEdit)
//            {
//                TempData["Error"] = "You do not have permission to edit this exception.";
//                return RedirectToAction("Calendar", "Schedule", new { id = exception.ScheduleID });
//            }

//            var model = new ExceptionFormModel
//            {
//                ExceptionID = exception.ExceptionID,
//                ScheduleID = exception.ScheduleID,
//                ExceptionName = exception.ExceptionName,
//                StartDateTime = exception.StartDateTime,
//                EndDateTime = exception.EndDateTime,
//                ExceptionType = exception.ExceptionType,
//                Status = exception.Status,
//                ClosedMessageAudioFile = exception.ClosedMessageAudioFile,
//                RedirectToNumber = exception.RedirectToNumber,
//                ClearCall = exception.ClearCall,
//                IsRecurring = exception.IsRecurring
//            };

//            ViewBag.Schedule = schedule;
//            return View(model);
//        }

//        // POST: Exception/Edit/5
//        [HttpPost]
//        [ValidateAntiForgeryToken]
//        public async Task<IActionResult> Edit(int id, ExceptionFormModel model)
//        {
//            if (id != model.ExceptionID)
//            {
//                return NotFound();
//            }

//            var existingException = await _repository.GetExceptionByIdAsync(id);
//            if (existingException == null)
//            {
//                return NotFound();
//            }

//            // Validate edit permission
//            var (canEdit, user, schedule) = await ValidateTenantEditAsync(existingException.ScheduleID);
//            if (!canEdit)
//            {
//                TempData["Error"] = "You do not have permission to edit this exception.";
//                return RedirectToAction("Calendar", "Schedule", new { id = existingException.ScheduleID });
//            }

//            if (ModelState.IsValid)
//            {
//                var exception = new ScheduleException
//                {
//                    ExceptionID = model.ExceptionID,
//                    ScheduleID = model.ScheduleID,
//                    ExceptionName = model.ExceptionName,
//                    StartDateTime = model.StartDateTime,
//                    EndDateTime = model.EndDateTime,
//                    ExceptionType = model.ExceptionType,
//                    Status = model.Status,
//                    ClosedMessageAudioFile = model.ClosedMessageAudioFile,
//                    RedirectToNumber = model.RedirectToNumber,
//                    ClearCall = model.ClearCall,
//                    IsRecurring = model.IsRecurring,
//                    ModifiedBy = user?.Username ?? "System",
//                    ModifiedDate = DateTime.Now
//                };

//                await _repository.UpdateExceptionAsync(exception);

//                _logger.LogInformation(
//                    "User {Username} updated exception {ExceptionId}",
//                    user?.Username,
//                    id
//                );

//                return RedirectToAction("Calendar", "Schedule", new { id = model.ScheduleID });
//            }

//            ViewBag.Schedule = schedule;
//            return View(model);
//        }

//        // POST: Exception/UpdateAjax (for calendar drag/drop)
//        [HttpPost]
//        public async Task<IActionResult> UpdateAjax([FromBody] ExceptionUpdateModel model)
//        {
//            try
//            {
//                var exception = await _repository.GetExceptionByIdAsync(model.Id);
//                if (exception == null)
//                {
//                    return Json(new { success = false, message = "Exception not found" });
//                }

//                // Validate edit permission
//                var (canEdit, user, schedule) = await ValidateTenantEditAsync(exception.ScheduleID);
//                if (!canEdit)
//                {
//                    _logger.LogWarning(
//                        "User {Username} attempted to update exception {ExceptionId} without permission",
//                        user?.Username ?? "Unknown",
//                        model.Id
//                    );
//                    return Json(new { success = false, message = "Access denied" });
//                }

//                exception.StartDateTime = model.Start;
//                exception.EndDateTime = model.End;
//                exception.ModifiedBy = user?.Username ?? "System";
//                exception.ModifiedDate = DateTime.Now;

//                await _repository.UpdateExceptionAsync(exception);

//                _logger.LogInformation(
//                    "User {Username} moved exception {ExceptionId} (drag/drop)",
//                    user?.Username,
//                    model.Id
//                );

//                return Json(new { success = true });
//            }
//            catch (Exception ex)
//            {
//                _logger.LogError(ex, "Error updating exception via drag/drop");
//                return Json(new { success = false, message = ex.Message });
//            }
//        }

//        // POST: Exception/EditAjax (for calendar inline editing)
//        [HttpPost]
//        public async Task<IActionResult> EditAjax([FromBody] ExceptionFormModel model)
//        {
//            try
//            {
//                if (string.IsNullOrWhiteSpace(model.ExceptionName))
//                {
//                    return Json(new { success = false, message = "Exception name is required" });
//                }

//                var existingException = await _repository.GetExceptionByIdAsync(model.ExceptionID);
//                if (existingException == null)
//                {
//                    return Json(new { success = false, message = "Exception not found" });
//                }

//                // Validate edit permission
//                var (canEdit, user, schedule) = await ValidateTenantEditAsync(existingException.ScheduleID);
//                if (!canEdit)
//                {
//                    _logger.LogWarning(
//                        "User {Username} attempted to edit exception {ExceptionId} without permission",
//                        user?.Username ?? "Unknown",
//                        model.ExceptionID
//                    );
//                    return Json(new { success = false, message = "Access denied" });
//                }

//                var exception = new ScheduleException
//                {
//                    ExceptionID = model.ExceptionID,
//                    ScheduleID = model.ScheduleID,
//                    ExceptionName = model.ExceptionName,
//                    StartDateTime = model.StartDateTime,
//                    EndDateTime = model.EndDateTime,
//                    ExceptionType = model.ExceptionType,
//                    Status = model.Status,
//                    ClosedMessageAudioFile = model.ClosedMessageAudioFile,
//                    RedirectToNumber = model.RedirectToNumber,
//                    ClearCall = model.ClearCall,
//                    IsRecurring = model.IsRecurring,
//                    ModifiedBy = user?.Username ?? "System",
//                    ModifiedDate = DateTime.Now
//                };

//                var result = await _repository.UpdateExceptionAsync(exception);

//                if (result)
//                {
//                    _logger.LogInformation(
//                        "User {Username} updated exception {ExceptionId} (inline edit)",
//                        user?.Username,
//                        model.ExceptionID
//                    );

//                    return Json(new { success = true });
//                }
//                else
//                {
//                    return Json(new { success = false, message = "Update failed" });
//                }
//            }
//            catch (Exception ex)
//            {
//                _logger.LogError(ex, "Error updating exception inline");
//                return Json(new { success = false, message = ex.Message });
//            }
//        }

//        #endregion

//        #region Delete Exception

//        // POST: Exception/Delete/5
//        [HttpPost]
//        public async Task<IActionResult> Delete(int id)
//        {
//            try
//            {
//                var exception = await _repository.GetExceptionByIdAsync(id);
//                if (exception == null)
//                {
//                    return Json(new { success = false, message = "Exception not found" });
//                }

//                // Validate edit permission
//                var (canEdit, user, schedule) = await ValidateTenantEditAsync(exception.ScheduleID);
//                if (!canEdit)
//                {
//                    _logger.LogWarning(
//                        "User {Username} attempted to delete exception {ExceptionId} without permission",
//                        user?.Username ?? "Unknown",
//                        id
//                    );
//                    return Json(new { success = false, message = "Access denied" });
//                }

//                await _repository.DeleteExceptionAsync(id);

//                _logger.LogInformation(
//                    "User {Username} deleted exception {ExceptionId} ({ExceptionName})",
//                    user?.Username,
//                    id,
//                    exception.ExceptionName
//                );

//                return Json(new { success = true });
//            }
//            catch (Exception ex)
//            {
//                _logger.LogError(ex, "Error deleting exception {ExceptionId}", id);
//                return Json(new { success = false, message = ex.Message });
//            }
//        }

//        // POST: Exception/DeleteSeries
//        [HttpPost]
//        public async Task<IActionResult> DeleteSeries(string groupId)
//        {
//            try
//            {
//                if (!Guid.TryParse(groupId, out var recurrenceGroupId))
//                {
//                    return Json(new { success = false, message = "Invalid group ID" });
//                }

//                // Get one exception from the series to check permissions
//                var allExceptions = await _repository.GetExceptionsAsync(
//                    0,
//                    DateTime.Now.AddYears(-1),
//                    DateTime.Now.AddYears(5)
//                );

//                var sampleException = allExceptions
//                    .FirstOrDefault(e => e.RecurrenceGroupID == recurrenceGroupId);

//                if (sampleException == null)
//                {
//                    return Json(new { success = false, message = "Series not found" });
//                }

//                // Validate edit permission
//                var (canEdit, user, schedule) = await ValidateTenantEditAsync(sampleException.ScheduleID);
//                if (!canEdit)
//                {
//                    _logger.LogWarning(
//                        "User {Username} attempted to delete recurring series {GroupId} without permission",
//                        user?.Username ?? "Unknown",
//                        groupId
//                    );
//                    return Json(new { success = false, message = "Access denied" });
//                }

//                var count = await _repository.GetRecurringSeriesCountAsync(recurrenceGroupId);
//                await _repository.DeleteRecurringSeriesAsync(recurrenceGroupId);

//                _logger.LogInformation(
//                    "User {Username} deleted recurring series {GroupId} ({Count} exceptions, '{ExceptionName}')",
//                    user?.Username,
//                    groupId,
//                    count,
//                    sampleException.ExceptionName
//                );

//                return Json(new { success = true, count = count, message = $"Deleted {count} recurring exceptions" });
//            }
//            catch (Exception ex)
//            {
//                _logger.LogError(ex, "Error deleting recurring series {GroupId}", groupId);
//                return Json(new { success = false, message = ex.Message });
//            }
//        }

//        #endregion
//    }

//    public class ExceptionUpdateModel
//    {
//        public int Id { get; set; }
//        public DateTime Start { get; set; }
//        public DateTime End { get; set; }
//    }
//}