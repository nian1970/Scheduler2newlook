using Microsoft.AspNetCore.Mvc;
using SchedulerWeb.Data;
using SchedulerWeb.Models;
using SchedulerWeb.Services;

namespace SchedulerWeb.Controllers
{
    public class ExceptionTypeController : Controller
    {
        private readonly IScheduleRepository _repository;
        private readonly IUserService _userService;
        private readonly ILogger<ExceptionTypeController> _logger;

        public ExceptionTypeController(
            IScheduleRepository repository,
            IUserService userService,
            ILogger<ExceptionTypeController> logger)
        {
            _repository = repository;
            _userService = userService;
            _logger = logger;
        }

        // GET: ExceptionType
        public async Task<IActionResult> Index(int? tenantId)
        {
            var currentUser = await _userService.GetCurrentUserAsync();

            if (currentUser == null || !currentUser.UserRole.CanManageUsers())
            {
                TempData["Error"] = "You do not have permission to access this page.";
                return RedirectToAction("Index", "Schedule");
            }

            // TenantAdmin is locked to their own tenant
            if (currentUser.UserRole.IsTenantAdmin())
                tenantId = currentUser.TenantID;

            var allTenants = await _repository.GetAllTenantsAsync();
            ViewBag.Tenants = currentUser.UserRole.IsTenantAdmin()
                ? allTenants.Where(t => t.TenantID == currentUser.TenantID).ToList()
                : allTenants;
            ViewBag.SelectedTenantId = tenantId;

            List<ExceptionType> exceptionTypes = new();

            if (tenantId.HasValue)
            {
                exceptionTypes = await _repository.GetAllExceptionTypesAsync(tenantId.Value);
            }

            return View(exceptionTypes);
        }

        // GET: ExceptionType/Create
        public async Task<IActionResult> Create(int? tenantId)
        {
            var currentUser = await _userService.GetCurrentUserAsync();

            if (currentUser == null || !currentUser.UserRole.CanManageUsers())
            {
                TempData["Error"] = "You do not have permission to access this page.";
                return RedirectToAction("Index", "Schedule");
            }

            if (currentUser.UserRole.IsTenantAdmin())
                tenantId = currentUser.TenantID;

            var allTenants = await _repository.GetAllTenantsAsync();
            ViewBag.Tenants = currentUser.UserRole.IsTenantAdmin()
                ? allTenants.Where(t => t.TenantID == currentUser.TenantID).ToList()
                : allTenants;
            ViewBag.SelectedTenantId = tenantId;

            var model = new ExceptionType();
            if (tenantId.HasValue)
            {
                model.TenantID = tenantId.Value;
            }

            return View(model);
        }

        // POST: ExceptionType/Create
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create(ExceptionType exceptionType)
        {
            var currentUser = await _userService.GetCurrentUserAsync();

            if (currentUser == null || !currentUser.UserRole.CanManageUsers())
            {
                TempData["Error"] = "You do not have permission to perform this action.";
                return RedirectToAction("Index", "Schedule");
            }

            // TenantAdmin can only create for their own tenant
            if (currentUser.UserRole.IsTenantAdmin())
                exceptionType.TenantID = currentUser.TenantID;

            if (ModelState.IsValid)
            {
                try
                {
                    exceptionType.CreatedBy = currentUser.Username;
                    exceptionType.CreatedDate = DateTime.Now;
                    exceptionType.ModifiedBy = currentUser.Username;
                    exceptionType.ModifiedDate = DateTime.Now;
                    exceptionType.IsActive = true;

                    await _repository.CreateExceptionTypeAsync(exceptionType);
                    TempData["Success"] = $"Exception type '{exceptionType.TypeName}' created successfully.";

                    return RedirectToAction(nameof(Index), new { tenantId = exceptionType.TenantID });
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Error creating exception type");
                    ModelState.AddModelError("", "An error occurred while creating the exception type. It may already exist for this tenant.");
                }
            }

            var allTenantsCreate = await _repository.GetAllTenantsAsync();
            ViewBag.Tenants = currentUser.UserRole.IsTenantAdmin()
                ? allTenantsCreate.Where(t => t.TenantID == currentUser.TenantID).ToList()
                : allTenantsCreate;
            ViewBag.SelectedTenantId = exceptionType.TenantID;
            return View(exceptionType);
        }

        // GET: ExceptionType/Edit/5
        public async Task<IActionResult> Edit(int id)
        {
            var currentUser = await _userService.GetCurrentUserAsync();

            if (currentUser == null || !currentUser.UserRole.CanManageUsers())
            {
                TempData["Error"] = "You do not have permission to access this page.";
                return RedirectToAction("Index", "Schedule");
            }

            var exceptionType = await _repository.GetExceptionTypeByIdAsync(id);
            if (exceptionType == null)
            {
                return NotFound();
            }

            if (currentUser.UserRole.IsTenantAdmin() && exceptionType.TenantID != currentUser.TenantID)
            {
                TempData["Error"] = "You do not have permission to edit this exception type.";
                return RedirectToAction(nameof(Index), new { tenantId = currentUser.TenantID });
            }

            var allTenants = await _repository.GetAllTenantsAsync();
            ViewBag.Tenants = currentUser.UserRole.IsTenantAdmin()
                ? allTenants.Where(t => t.TenantID == currentUser.TenantID).ToList()
                : allTenants;
            return View(exceptionType);
        }

        // POST: ExceptionType/Edit/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(int id, ExceptionType exceptionType)
        {
            var currentUser = await _userService.GetCurrentUserAsync();

            if (currentUser == null || !currentUser.UserRole.CanManageUsers())
            {
                TempData["Error"] = "You do not have permission to perform this action.";
                return RedirectToAction("Index", "Schedule");
            }

            if (currentUser.UserRole.IsTenantAdmin() && exceptionType.TenantID != currentUser.TenantID)
            {
                TempData["Error"] = "You do not have permission to edit this exception type.";
                return RedirectToAction(nameof(Index), new { tenantId = currentUser.TenantID });
            }

            if (id != exceptionType.ExceptionTypeID)
            {
                return NotFound();
            }

            if (ModelState.IsValid)
            {
                try
                {
                    exceptionType.ModifiedBy = currentUser.Username;
                    exceptionType.ModifiedDate = DateTime.Now;

                    await _repository.UpdateExceptionTypeAsync(exceptionType);
                    TempData["Success"] = $"Exception type '{exceptionType.TypeName}' updated successfully.";

                    return RedirectToAction(nameof(Index), new { tenantId = exceptionType.TenantID });
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Error updating exception type");
                    ModelState.AddModelError("", "An error occurred while updating the exception type.");
                }
            }

            var allTenantsEdit = await _repository.GetAllTenantsAsync();
            ViewBag.Tenants = currentUser.UserRole.IsTenantAdmin()
                ? allTenantsEdit.Where(t => t.TenantID == currentUser.TenantID).ToList()
                : allTenantsEdit;
            return View(exceptionType);
        }

        // POST: ExceptionType/Delete/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Delete(int id, int tenantId)
        {
            var currentUser = await _userService.GetCurrentUserAsync();

            if (currentUser == null || !currentUser.UserRole.CanManageUsers())
            {
                TempData["Error"] = "You do not have permission to perform this action.";
                return RedirectToAction("Index", "Schedule");
            }

            if (currentUser.UserRole.IsTenantAdmin() && tenantId != currentUser.TenantID)
            {
                TempData["Error"] = "You do not have permission to delete this exception type.";
                return RedirectToAction(nameof(Index), new { tenantId = currentUser.TenantID });
            }

            try
            {
                // Check if type is in use
                var usageCount = await _repository.GetExceptionCountByTypeAsync(id);

                if (usageCount > 0)
                {
                    TempData["Warning"] = $"This exception type is used by {usageCount} exception(s). It has been marked as deleted but will remain visible in existing exceptions.";
                }
                else
                {
                    TempData["Success"] = "Exception type deleted successfully.";
                }

                // Soft delete
                await _repository.DeleteExceptionTypeAsync(id);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error deleting exception type");
                TempData["Error"] = "An error occurred while deleting the exception type.";
            }

            return RedirectToAction(nameof(Index), new { tenantId });
        }

        // POST: ExceptionType/Restore/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Restore(int id, int tenantId)
        {
            var currentUser = await _userService.GetCurrentUserAsync();

            if (currentUser == null || !currentUser.UserRole.CanManageUsers())
            {
                TempData["Error"] = "You do not have permission to perform this action.";
                return RedirectToAction("Index", "Schedule");
            }

            if (currentUser.UserRole.IsTenantAdmin() && tenantId != currentUser.TenantID)
            {
                TempData["Error"] = "You do not have permission to restore this exception type.";
                return RedirectToAction(nameof(Index), new { tenantId = currentUser.TenantID });
            }

            try
            {
                await _repository.RestoreExceptionTypeAsync(id);
                TempData["Success"] = "Exception type restored successfully.";
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error restoring exception type");
                TempData["Error"] = "An error occurred while restoring the exception type.";
            }

            return RedirectToAction(nameof(Index), new { tenantId });
        }
    }
}