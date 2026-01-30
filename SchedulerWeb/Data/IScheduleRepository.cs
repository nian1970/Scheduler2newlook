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

        Task<ScheduleException?> GetExceptionByRecurrenceGroupAsync(Guid recurrenceGroupId);

        Task<int> UpdateRecurringSeriesAsync(
             Guid recurrenceGroupId,
             string exceptionName,
             string exceptionType,
              int? exceptionTypeId,
             string status,
             string? closedMessageAudioFile,
             string? redirectToNumber,
             bool clearCall,
             TimeSpan newStartTime,     // ← NEW parameter #8
             TimeSpan newEndTime,       // ← NEW parameter #9
             string modifiedBy);        // ← Now parameter #10

        // ADD THESE THREE NEW SIGNATURES:
        Task<List<string>> GetScheduleGroupNamesAsync(int scheduleId);
        Task<Dictionary<int, List<string>>> GetScheduleGroupNamesBulkAsync(IEnumerable<int> scheduleIds);
        Task<Dictionary<int, string>> GetScheduleStatusesBulkAsync(IEnumerable<int> scheduleIds, DateTime? checkDateTime = null);


        // Opening Hours testggg
        Task<List<OpeningHours>> GetOpeningHoursAsync(int scheduleId);
        //Task<bool> SaveOpeningHoursAsync(int scheduleId, List<OpeningHours> hours);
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

        Task<List<Schedule>> GetSchedulesByUserGroupsAsync(string username, int tenantId);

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

        // User Access
        Task<List<ScheduleGroup>> GetUserAccessibleGroupsAsync(string username);
        Task<List<Schedule>> GetUserAccessibleSchedulesAsync(string username);
        Task<List<Schedule>> GetUserAccessibleSchedulesAsync(string username, int? tenantId = null);
        Task<bool> GrantUserAccessAsync(string username, int groupId, string accessLevel, string grantedBy);
        Task<bool> RevokeUserAccessAsync(string username, int groupId);
        Task<string?> GetUserAccessLevelAsync(string username, int groupId);

        // User Group Access - Enhanced
        Task<List<UserGroupAccessItem>> GetGroupUserAccessAsync(int groupId);
        Task<bool> HasUserGroupAccessAsync(string username, int groupId);
        Task<string?> GetUserGroupAccessLevelAsync(string username, int groupId);

        Task<bool> CanUserEditScheduleViaGroupAsync(string username, int scheduleId);


        // Ungrouped schedules
        Task<List<Schedule>> GetUngroupedSchedulesAsync(int? tenantId = null);

        // Schedule-level permissions
        Task<bool> CanUserAccessScheduleAsync(string username, int scheduleId);
        Task<bool> CanUserEditScheduleAsync(string username, int scheduleId);

        // Add these methods to your IScheduleRepository.cs interface

        // ExceptionType Management Methods
        Task<List<ExceptionType>> GetAllExceptionTypesAsync(int tenantId);
        Task<List<ExceptionType>> GetActiveExceptionTypesAsync(int tenantId);
        Task<ExceptionType?> GetExceptionTypeByIdAsync(int exceptionTypeId);
        Task<int> CreateExceptionTypeAsync(ExceptionType exceptionType);
        Task UpdateExceptionTypeAsync(ExceptionType exceptionType);
        Task DeleteExceptionTypeAsync(int exceptionTypeId); // Soft delete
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
    }
}