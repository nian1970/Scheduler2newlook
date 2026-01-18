using Microsoft.AspNetCore.Mvc;
using SchedulerWeb.Data;
using SchedulerWeb.Models;
using SchedulerWeb.Models.ViewModels;

namespace SchedulerWeb.Controllers
{
    public class ExceptionController : Controller
    {
        private readonly IScheduleRepository _repository;
        private readonly ILogger<ExceptionController> _logger;

        public ExceptionController(IScheduleRepository repository, ILogger<ExceptionController> logger)
        {
            _repository = repository;
            _logger = logger;
        }

        // GET: Exception/GetEvents/5 (for FullCalendar AJAX)
        [HttpGet]
        public async Task<IActionResult> GetEvents(int scheduleId, DateTime? start, DateTime? end)
        {
            try
            {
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
                        recurrenceGroupId = e.RecurrenceGroupID  // Add this line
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

                var count = await _repository.GetRecurringSeriesCountAsync(recurrenceGroupId);
                await _repository.DeleteRecurringSeriesAsync(recurrenceGroupId);

                return Json(new { success = true, count = count, message = $"Deleted {count} recurring exceptions" });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error deleting recurring series");
                return Json(new { success = false, message = ex.Message });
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

            return Json(exception);
        }

        // GET: Exception/Create
        public async Task<IActionResult> Create(int scheduleId, DateTime? start, DateTime? end)
        {
            var schedule = await _repository.GetScheduleByIdAsync(scheduleId);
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
                    ClosedMessageAudioFile = model.ClosedMessageAudioFile,  // Changed
                    RedirectToNumber = model.RedirectToNumber,
                    IsRecurring = model.IsRecurring,
                    CreatedBy = User.Identity?.Name ?? "System",
                    CreatedDate = DateTime.Now,
                    ModifiedDate = DateTime.Now,
                    IsActive = true
                };

                await _repository.CreateExceptionAsync(exception);

                return RedirectToAction("Calendar", "Schedule", new { id = model.ScheduleID });
            }

            var schedule = await _repository.GetScheduleByIdAsync(model.ScheduleID);
            ViewBag.Schedule = schedule;
            return View(model);
        }

        // POST: Exception/CreateAjax (for calendar drag/drop)
        // POST: Exception/CreateAjax
        [HttpPost]
        public async Task<IActionResult> CreateAjax([FromBody] ExceptionFormModel model)
        {
            try
            {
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
                    CreatedBy = User.Identity?.Name ?? "System",
                    CreatedDate = DateTime.Now,
                    ModifiedDate = DateTime.Now,
                    IsActive = true
                };

                if (model.IsRecurring && !string.IsNullOrEmpty(model.RecurrencePattern))
                {
                    // Generate recurring exceptions
                    var recurrenceService = new SchedulerWeb.Services.RecurrenceService();
                    var exceptions = recurrenceService.GenerateRecurringExceptions(template);

                    int createdCount = 0;
                    foreach (var exception in exceptions)
                    {
                        await _repository.CreateExceptionAsync(exception);
                        createdCount++;
                    }

                    return Json(new { success = true, count = createdCount, message = $"Created {createdCount} recurring exceptions" });
                }
                else
                {
                    // Single exception
                    var id = await _repository.CreateExceptionAsync(template);
                    return Json(new { success = true, id = id });
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error creating exception");
                return Json(new { success = false, message = ex.Message });
            }
        }

        // GET: Exception/Edit/5
        public async Task<IActionResult> Edit(int id)
        {
            var exception = await _repository.GetExceptionByIdAsync(id);
            if (exception == null)
            {
                return NotFound();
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
                ClosedMessageAudioFile = exception.ClosedMessageAudioFile,  // Changed
                RedirectToNumber = exception.RedirectToNumber,
                IsRecurring = exception.IsRecurring
            };

            var schedule = await _repository.GetScheduleByIdAsync(exception.ScheduleID);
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
                    ClosedMessageAudioFile = model.ClosedMessageAudioFile,  // Changed
                    RedirectToNumber = model.RedirectToNumber,
                    IsRecurring = model.IsRecurring,
                    ModifiedBy = User.Identity?.Name ?? "System",
                    ModifiedDate = DateTime.Now
                };

                await _repository.UpdateExceptionAsync(exception);

                return RedirectToAction("Calendar", "Schedule", new { id = model.ScheduleID });
            }

            var schedule = await _repository.GetScheduleByIdAsync(model.ScheduleID);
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

                exception.StartDateTime = model.Start;
                exception.EndDateTime = model.End;
                exception.ModifiedBy = User.Identity?.Name ?? "System";
                exception.ModifiedDate = DateTime.Now;

                await _repository.UpdateExceptionAsync(exception);

                return Json(new { success = true });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error updating exception");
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

                var exception = new ScheduleException
                {
                    ExceptionID = model.ExceptionID,
                    ScheduleID = model.ScheduleID,
                    ExceptionName = model.ExceptionName,
                    StartDateTime = model.StartDateTime,
                    EndDateTime = model.EndDateTime,
                    ExceptionType = model.ExceptionType,
                    Status = model.Status,
                    ClosedMessageAudioFile = model.ClosedMessageAudioFile,  // Changed
                    RedirectToNumber = model.RedirectToNumber,
                    ClearCall = model.ClearCall,  // Add this line
                    IsRecurring = model.IsRecurring,
                    ModifiedBy = User.Identity?.Name ?? "System",
                    ModifiedDate = DateTime.Now
                };

                var result = await _repository.UpdateExceptionAsync(exception);

                if (result)
                {
                    return Json(new { success = true });
                }
                else
                {
                    return Json(new { success = false, message = "Update failed" });
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error updating exception");
                return Json(new { success = false, message = ex.Message });
            }
        }

        // POST: Exception/Delete/5
        [HttpPost]
        public async Task<IActionResult> Delete(int id)
        {
            try
            {
                await _repository.DeleteExceptionAsync(id);
                return Json(new { success = true });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error deleting exception");
                return Json(new { success = false, message = ex.Message });
            }
        }
    }

    public class ExceptionUpdateModel
    {
        public int Id { get; set; }
        public DateTime Start { get; set; }
        public DateTime End { get; set; }
    }
}