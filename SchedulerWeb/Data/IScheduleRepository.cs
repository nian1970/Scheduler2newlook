using SchedulerWeb.Models;
using SchedulerWeb.Models.ViewModels;

namespace SchedulerWeb.Data
{
    public interface IScheduleRepository
    {
        // Schedules
        Task<IEnumerable<Schedule>> GetAllSchedulesAsync(int? tenantId = null);
        Task<Schedule?> GetScheduleByIdAsync(int scheduleId);
        Task<int> CreateScheduleAsync(Schedule schedule);
        Task<bool> UpdateScheduleAsync(Schedule schedule);
        Task<bool> DeleteScheduleAsync(int scheduleId);
       //Task<bool> ScheduleNameExistsAsync(int tenantId, string name);
        Task<ScheduleException?> GetExceptionByRecurrenceGroupAsync(Guid recurrenceGroupId);

        Task<bool> ScheduleNameExistsAsync(int tenantId, string name, int? excludeScheduleId = null);
        

        Task<int> UpdateRecurringSeriesAsync(
             Guid recurrenceGroupId,
             string exceptionName,
             string exceptionType,
              int? exceptionTypeId,
             string status,
             string? closedMessageAudioFile,
             string? redirectToNumber,
             bool clearCall,
             TimeSpan newStartTime,
             TimeSpan newEndTime,
             string modifiedBy);

        Task<List<string>> GetScheduleGroupNamesAsync(int scheduleId);
        Task<Dictionary<int, List<string>>> GetScheduleGroupNamesBulkAsync(IEnumerable<int> scheduleIds);
        Task<Dictionary<int, string>> GetScheduleStatusesBulkAsync(IEnumerable<int> scheduleIds, DateTime? checkDateTime = null);

        // Opening Hours
        Task<List<OpeningHours>> GetOpeningHoursAsync(int scheduleId);
        Task<bool> SaveOpeningHoursAsync(int scheduleId, List<OpeningHours> hours, string modifiedBy = null);

        // Exceptions
        Task<List<ScheduleException>> GetExceptionsAsync(int scheduleId, DateTime? startDate = null, DateTime? endDate = null);
        Task<ScheduleException?> GetExceptionByIdAsync(int exceptionId);
        Task<int> CreateExceptionAsync(ScheduleException exception);
        Task<bool> UpdateExceptionAsync(ScheduleException exception);
        Task<bool> DeleteExceptionAsync(int exceptionId);
        Task<bool> DeleteRecurringSeriesAsync(Guid recurrenceGroupId);
        Task<int> GetRecurringSeriesCountAsync(Guid recurrenceGroupId);
        Task DeleteRecurringExceptionsAsync(Guid recurrenceGroupId);

        // Schedule Status
        Task<ScheduleStatusResult> GetScheduleStatusAsync(int scheduleId, DateTime? checkDateTime = null);

        // Tenants
        Task<List<Tenant>> GetAllTenantsAsync();
        Task<Tenant?> GetTenantByIdAsync(int tenantId);

        // ============================================================================
        // PHASE 2: NEW METHODS - UserID-based (preferred)
        // ============================================================================

        /// <summary>
        /// Get schedules user has access to based on group membership (by UserID)
        /// </summary>
        Task<List<Schedule>> GetSchedulesByUserGroupsAsync(int userId, int tenantId);

        /// <summary>
        /// Get schedules that user has access to (includes ungrouped schedules)
        /// </summary>
        Task<List<Schedule>> GetUserAccessibleSchedulesAsync(int userId, int? tenantId = null);

        /// <summary>
        /// Get groups user has access to (by UserID)
        /// </summary>
        Task<List<ScheduleGroup>> GetUserAccessibleGroupsAsync(int userId);

        /// <summary>
        /// Check if user can edit schedule via group access (by UserID)
        /// </summary>
        Task<bool> CanUserEditScheduleViaGroupAsync(int userId, int scheduleId);

        /// <summary>
        /// Grant user access to a group (by UserID)
        /// </summary>
        Task<bool> GrantUserAccessAsync(int userId, int groupId, string accessLevel, string grantedBy);

        /// <summary>
        /// Revoke user access from a group (by UserID)
        /// </summary>
        Task<bool> RevokeUserAccessAsync(int userId, int groupId);

        /// <summary>
        /// Check if user can access schedule (by UserID)
        /// </summary>
        Task<bool> CanUserAccessScheduleAsync(int userId, int scheduleId);

        /// <summary>
        /// Check if user can edit schedule (by UserID)
        /// </summary>
        Task<bool> CanUserEditScheduleAsync(int userId, int scheduleId);

        /// <summary>
        /// Check if user has access to a group (by UserID)
        /// </summary>
        Task<bool> HasUserGroupAccessAsync(int userId, int groupId);

        /// <summary>
        /// Get user's access level for a group (by UserID)
        /// </summary>
        Task<string?> GetUserGroupAccessLevelAsync(int userId, int groupId);

        // ============================================================================
        // DEPRECATED: OLD METHODS - Username-based (keep for backward compatibility)
        // These will be removed in Phase 4
        // ============================================================================

        //[Obsolete("Use GetSchedulesByUserGroupsAsync(int userId, int tenantId) instead")]
        //Task<List<Schedule>> GetSchedulesByUserGroupsAsync(string username, int tenantId);

        //[Obsolete("Use GetUserAccessibleSchedulesAsync(int userId, int? tenantId) instead")]
        //Task<List<Schedule>> GetUserAccessibleSchedulesAsync(string username);

        //[Obsolete("Use GetUserAccessibleSchedulesAsync(int userId, int? tenantId) instead")]
        //Task<List<Schedule>> GetUserAccessibleSchedulesAsync(string username, int? tenantId = null);

        //[Obsolete("Use GetUserAccessibleGroupsAsync(int userId) instead")]
        //Task<List<ScheduleGroup>> GetUserAccessibleGroupsAsync(string username);

        //[Obsolete("Use CanUserEditScheduleViaGroupAsync(int userId, int scheduleId) instead")]
        //Task<bool> CanUserEditScheduleViaGroupAsync(string username, int scheduleId);

        //[Obsolete("Use GrantUserAccessAsync(int userId, ...) instead")]
        //Task<bool> GrantUserAccessAsync(string username, int groupId, string accessLevel, string grantedBy);

        //[Obsolete("Use RevokeUserAccessAsync(int userId, int groupId) instead")]
        //Task<bool> RevokeUserAccessAsync(string username, int groupId);

        //[Obsolete("Use HasUserGroupAccessAsync(int userId, int groupId) instead")]
        //Task<bool> HasUserGroupAccessAsync(string username, int groupId);

        //[Obsolete("Use GetUserGroupAccessLevelAsync(int userId, int groupId) instead")]
        //Task<string?> GetUserAccessLevelAsync(string username, int groupId);

        //[Obsolete("Use GetUserGroupAccessLevelAsync(int userId, int groupId) instead")]
        //Task<string?> GetUserGroupAccessLevelAsync(string username, int groupId);

        // ============================================================================
        // END PHASE 2 CHANGES
        // ============================================================================

        // Schedule Groups
        Task<List<ScheduleGroup>> GetAllGroupsAsync();
        Task<ScheduleGroup?> GetGroupByIdAsync(int groupId);
        Task<int> CreateGroupAsync(ScheduleGroup group);
        Task<bool> UpdateGroupAsync(ScheduleGroup group);
        Task<bool> DeleteGroupAsync(int groupId);

        // Group Members
        Task<List<Schedule>> GetSchedulesInGroupAsync(int groupId);
        Task<bool> AddScheduleToGroupAsync(int groupId, int scheduleId, string addedBy);
        Task<bool> RemoveScheduleFromGroupAsync(int groupId, int scheduleId);

        // User Group Access - Enhanced
        Task<List<UserGroupAccessItem>> GetGroupUserAccessAsync(int groupId);

        // Ungrouped schedules
        Task<List<Schedule>> GetUngroupedSchedulesAsync(int? tenantId = null);

        // Schedule-level permissions
        Task<bool> CanUserAccessScheduleAsync(string username, int scheduleId);
        Task<bool> CanUserEditScheduleAsync(string username, int scheduleId);

        // ExceptionType Management Methods
        Task<List<ExceptionType>> GetAllExceptionTypesAsync(int tenantId);
        Task<List<ExceptionType>> GetActiveExceptionTypesAsync(int tenantId);
        Task<ExceptionType?> GetExceptionTypeByIdAsync(int exceptionTypeId);
        Task<int> CreateExceptionTypeAsync(ExceptionType exceptionType);
        Task UpdateExceptionTypeAsync(ExceptionType exceptionType);
        Task DeleteExceptionTypeAsync(int exceptionTypeId);
        Task RestoreExceptionTypeAsync(int exceptionTypeId);
        Task<int> GetExceptionCountByTypeAsync(int exceptionTypeId);
        Task<List<ExceptionType>> GetExceptionTypesForDropdownAsync(int tenantId, int? currentExceptionTypeId = null);
    }

    public class ScheduleStatusResult
    {
        public string Status { get; set; } = "Closed";
        public string Message { get; set; } = string.Empty;
        public string? AudioFile { get; set; }
        public DateTime CheckedDateTime { get; set; }
        // ✅ ADD THESE TWO PROPERTIES
        // Dapper will automatically fill these from the SP's 'RedirectNumber' and 'ClearCall' columns
        public string? RedirectNumber { get; set; }
        public bool ClearCall { get; set; }
    }
}
