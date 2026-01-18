using Dapper;
using Microsoft.Data.SqlClient;
using SchedulerWeb.Models;
using System.Data;

namespace SchedulerWeb.Data
{
    public class ScheduleRepository : IScheduleRepository
    {
        private readonly string _connectionString;

        public ScheduleRepository(IConfiguration configuration)
        {
            _connectionString = configuration.GetConnectionString("DefaultConnection")
                ?? throw new ArgumentNullException("Connection string not found");
        }

        private IDbConnection CreateConnection() => new SqlConnection(_connectionString);

        // Get all schedules
        public async Task<List<Schedule>> GetAllSchedulesAsync(int? tenantId = null)
        {
            using var conn = CreateConnection();

            var sql = @"
                SELECT s.*, t.*
                FROM Schedules s
                INNER JOIN Tenants t ON s.TenantID = t.TenantID
                WHERE s.IsActive = 1
                    AND (@TenantID IS NULL OR s.TenantID = @TenantID)
                ORDER BY s.ScheduleName";

            var schedules = await conn.QueryAsync<Schedule, Tenant, Schedule>(
                sql,
                (schedule, tenant) =>
                {
                    schedule.Tenant = tenant;
                    return schedule;
                },
                new { TenantID = tenantId },
                splitOn: "TenantID"
            );

            return schedules.ToList();
        }

        // Get schedule by ID
        public async Task<Schedule?> GetScheduleByIdAsync(int scheduleId)
        {
            using var conn = CreateConnection();

            var sql = @"
                SELECT s.*, t.*
                FROM Schedules s
                INNER JOIN Tenants t ON s.TenantID = t.TenantID
                WHERE s.ScheduleID = @ScheduleID";

            var schedules = await conn.QueryAsync<Schedule, Tenant, Schedule>(
                sql,
                (schedule, tenant) =>
                {
                    schedule.Tenant = tenant;
                    return schedule;
                },
                new { ScheduleID = scheduleId },
                splitOn: "TenantID"
            );

            return schedules.FirstOrDefault();
        }

        // Create schedule
        public async Task<int> CreateScheduleAsync(Schedule schedule)
        {
            using var conn = CreateConnection();

            var sql = @"
                INSERT INTO Schedules (TenantID, ScheduleName, Description, TimeZone, IsActive, CreatedDate, ModifiedDate, CreatedBy)
                VALUES (@TenantID, @ScheduleName, @Description, @TimeZone, @IsActive, GETDATE(), GETDATE(), @CreatedBy);
                SELECT CAST(SCOPE_IDENTITY() as int);";

            return await conn.ExecuteScalarAsync<int>(sql, schedule);
        }

        // Update schedule
        public async Task<bool> UpdateScheduleAsync(Schedule schedule)
        {
            using var conn = CreateConnection();

            var sql = @"
                UPDATE Schedules
                SET ScheduleName = @ScheduleName,
                    Description = @Description,
                    TimeZone = @TimeZone,
                    IsActive = @IsActive,
                    ModifiedDate = GETDATE(),
                    ModifiedBy = @ModifiedBy
                WHERE ScheduleID = @ScheduleID";

            var rows = await conn.ExecuteAsync(sql, schedule);
            return rows > 0;
        }

        // Delete schedule
        public async Task<bool> DeleteScheduleAsync(int scheduleId)
        {
            using var conn = CreateConnection();

            var sql = "UPDATE Schedules SET IsActive = 0 WHERE ScheduleID = @ScheduleID";
            var rows = await conn.ExecuteAsync(sql, new { ScheduleID = scheduleId });
            return rows > 0;
        }

        // Get opening hours
        public async Task<List<OpeningHours>> GetOpeningHoursAsync(int scheduleId)
        {
            using var conn = CreateConnection();

            var sql = @"
                SELECT *
                FROM OpeningHours
                WHERE ScheduleID = @ScheduleID
                ORDER BY DayOfWeek";

            var hours = await conn.QueryAsync<OpeningHours>(sql, new { ScheduleID = scheduleId });
            return hours.ToList();
        }

        // Save opening hours
        // Save opening hours
        public async Task<bool> SaveOpeningHoursAsync(int scheduleId, List<OpeningHours> hours)
        {
            using var conn = CreateConnection();

            // Delete existing and insert new
            await conn.ExecuteAsync("DELETE FROM OpeningHours WHERE ScheduleID = @ScheduleID", new { ScheduleID = scheduleId });

            var sql = @"
        INSERT INTO OpeningHours (
            ScheduleID, 
            DayOfWeek, 
            Period1_StartTime, 
            Period1_EndTime, 
            Period2_StartTime, 
            Period2_EndTime, 
            IsClosed,
            ClosedMessagePrompt,
            ClosedMessageAudioFile,
            RedirectToNumber
        )
        VALUES (
            @ScheduleID, 
            @DayOfWeek, 
            @Period1_StartTime, 
            @Period1_EndTime, 
            @Period2_StartTime, 
            @Period2_EndTime, 
            @IsClosed,
            @ClosedMessagePrompt,
            @ClosedMessageAudioFile,
            @RedirectToNumber
        )";

            await conn.ExecuteAsync(sql, hours);
            return true;
        }
        
        //public async Task<bool> SaveOpeningHoursAsync(int scheduleId, List<OpeningHours> hours)
        //{
        //    using var conn = CreateConnection();

        //    // Delete existing and insert new
        //    await conn.ExecuteAsync("DELETE FROM OpeningHours WHERE ScheduleID = @ScheduleID", new { ScheduleID = scheduleId });

        //    var sql = @"
        //        INSERT INTO OpeningHours (ScheduleID, DayOfWeek, Period1_StartTime, Period1_EndTime, Period2_StartTime, Period2_EndTime, IsClosed)
        //        VALUES (@ScheduleID, @DayOfWeek, @Period1_StartTime, @Period1_EndTime, @Period2_StartTime, @Period2_EndTime, @IsClosed)";

        //    await conn.ExecuteAsync(sql, hours);
        //    return true;
        //}

        // Get exceptions
        public async Task<List<ScheduleException>> GetExceptionsAsync(int scheduleId, DateTime? startDate = null, DateTime? endDate = null)
        {
            using var conn = CreateConnection();

            startDate ??= DateTime.Now.AddMonths(-1);
            endDate ??= DateTime.Now.AddMonths(6);

            var sql = @"
                SELECT *
                FROM ScheduleExceptions
                WHERE ScheduleID = @ScheduleID
                    AND IsActive = 1
                    AND EndDateTime >= @StartDate
                    AND StartDateTime <= @EndDate
                ORDER BY StartDateTime";

            var exceptions = await conn.QueryAsync<ScheduleException>(sql, new
            {
                ScheduleID = scheduleId,
                StartDate = startDate,
                EndDate = endDate
            });

            return exceptions.ToList();
        }

        // Get exception by ID
        public async Task<ScheduleException?> GetExceptionByIdAsync(int exceptionId)
        {
            using var conn = CreateConnection();

            var sql = "SELECT * FROM ScheduleExceptions WHERE ExceptionID = @ExceptionID";
            return await conn.QueryFirstOrDefaultAsync<ScheduleException>(sql, new { ExceptionID = exceptionId });
        }

        // Create exception
        public async Task<int> CreateExceptionAsync(ScheduleException exception)
        {
            using var conn = CreateConnection();
            var sql = @"
                INSERT INTO ScheduleExceptions (
                    ScheduleID, ExceptionName, StartDateTime, EndDateTime, ExceptionType, Status,
                    ClosedMessagePrompt, ClosedMessageAudioFile, RedirectToNumber, ClearCall, 
                    IsRecurring, RecurrencePattern, RecurrenceGroupID,
                    IsActive, CreatedDate, ModifiedDate, CreatedBy
                )
                VALUES (
                    @ScheduleID, @ExceptionName, @StartDateTime, @EndDateTime, @ExceptionType, @Status,
                    @ClosedMessagePrompt, @ClosedMessageAudioFile, @RedirectToNumber, @ClearCall,
                    @IsRecurring, @RecurrencePattern, @RecurrenceGroupID,
                    @IsActive, GETDATE(), GETDATE(), @CreatedBy
                );
                SELECT CAST(SCOPE_IDENTITY() as int);";
            //    var sql = @"
            //INSERT INTO ScheduleExceptions (
            //    ScheduleID, ExceptionName, StartDateTime, EndDateTime, ExceptionType, Status,
            //    ClosedMessagePrompt, ClosedMessageAudioFile, RedirectToNumber, ClearCall, IsRecurring, RecurrencePattern,
            //    IsActive, CreatedDate, ModifiedDate, CreatedBy
            //)
            //VALUES (
            //    @ScheduleID, @ExceptionName, @StartDateTime, @EndDateTime, @ExceptionType, @Status,
            //    @ClosedMessagePrompt, @ClosedMessageAudioFile, @RedirectToNumber, @ClearCall, @IsRecurring, @RecurrencePattern,
            //    @IsActive, GETDATE(), GETDATE(), @CreatedBy
            //);
            //SELECT CAST(SCOPE_IDENTITY() as int);";

            return await conn.ExecuteScalarAsync<int>(sql, exception);
        }

        // Update exception
        public async Task<bool> UpdateExceptionAsync(ScheduleException exception)
        {
            using var conn = CreateConnection();

            var sql = @"
        UPDATE ScheduleExceptions
        SET ExceptionName = @ExceptionName,
            StartDateTime = @StartDateTime,
            EndDateTime = @EndDateTime,
            ExceptionType = @ExceptionType,
            Status = @Status,
            ClosedMessagePrompt = @ClosedMessagePrompt,
            ClosedMessageAudioFile = @ClosedMessageAudioFile,
            RedirectToNumber = @RedirectToNumber,
            ClearCall = @ClearCall,
            IsRecurring = @IsRecurring,
            RecurrencePattern = @RecurrencePattern,
            ModifiedDate = GETDATE(),
            ModifiedBy = @ModifiedBy
        WHERE ExceptionID = @ExceptionID";

            var rows = await conn.ExecuteAsync(sql, exception);
            return rows > 0;
        }

        // Delete entire recurring series
        public async Task<bool> DeleteRecurringSeriesAsync(Guid recurrenceGroupId)
        {
            using var conn = CreateConnection();

            var sql = "UPDATE ScheduleExceptions SET IsActive = 0 WHERE RecurrenceGroupID = @RecurrenceGroupID";
            var rows = await conn.ExecuteAsync(sql, new { RecurrenceGroupID = recurrenceGroupId });
            return rows > 0;
        }

        // Get count of exceptions in a series
        public async Task<int> GetRecurringSeriesCountAsync(Guid recurrenceGroupId)
        {
            using var conn = CreateConnection();

            var sql = "SELECT COUNT(*) FROM ScheduleExceptions WHERE RecurrenceGroupID = @RecurrenceGroupID AND IsActive = 1";
            return await conn.ExecuteScalarAsync<int>(sql, new { RecurrenceGroupID = recurrenceGroupId });
        }

        // Delete exception
        public async Task<bool> DeleteExceptionAsync(int exceptionId)
        {
            using var conn = CreateConnection();

            var sql = "UPDATE ScheduleExceptions SET IsActive = 0 WHERE ExceptionID = @ExceptionID";
            var rows = await conn.ExecuteAsync(sql, new { ExceptionID = exceptionId });
            return rows > 0;
        }

        // Get schedule status
        public async Task<ScheduleStatusResult> GetScheduleStatusAsync(int scheduleId, DateTime? checkDateTime = null)
        {
            using var conn = CreateConnection();

            var result = await conn.QueryFirstOrDefaultAsync<ScheduleStatusResult>(
                "usp_GetScheduleStatus",
                new { ScheduleID = scheduleId, CheckDateTime = checkDateTime },
                commandType: CommandType.StoredProcedure
            );

            return result ?? new ScheduleStatusResult();
        }

        // Get all tenants
        public async Task<List<Tenant>> GetAllTenantsAsync()
        {
            using var conn = CreateConnection();

            var sql = "SELECT * FROM Tenants WHERE IsActive = 1 ORDER BY TenantName";
            var tenants = await conn.QueryAsync<Tenant>(sql);
            return tenants.ToList();
        }

        // Get all groups
        public async Task<List<ScheduleGroup>> GetAllGroupsAsync()
        {
            using var conn = CreateConnection();

            var sql = @"
        SELECT g.*, COUNT(m.ScheduleID) AS ScheduleCount
        FROM ScheduleGroups g
        LEFT JOIN ScheduleGroupMembers m ON g.GroupID = m.GroupID
        WHERE g.IsActive = 1
        GROUP BY g.GroupID, g.GroupName, g.Description, g.IsActive, g.CreatedDate, g.CreatedBy
        ORDER BY g.GroupName";

            var groups = await conn.QueryAsync<ScheduleGroup>(sql);
            return groups.ToList();
        }

        // Get group by ID with schedules
        public async Task<ScheduleGroup?> GetGroupByIdAsync(int groupId)
        {
            using var conn = CreateConnection();

            var sql = @"
        SELECT * FROM ScheduleGroups WHERE GroupID = @GroupID";

            var group = await conn.QueryFirstOrDefaultAsync<ScheduleGroup>(sql, new { GroupID = groupId });

            if (group != null)
            {
                group.Schedules = (await GetSchedulesInGroupAsync(groupId)).ToList();
            }

            return group;
        }

        // Create group
        public async Task<int> CreateGroupAsync(ScheduleGroup group)
        {
            using var conn = CreateConnection();

            var sql = @"
        INSERT INTO ScheduleGroups (GroupName, Description, IsActive, CreatedDate, CreatedBy)
        VALUES (@GroupName, @Description, @IsActive, GETDATE(), @CreatedBy);
        SELECT CAST(SCOPE_IDENTITY() as int);";

            return await conn.ExecuteScalarAsync<int>(sql, group);
        }

        // Update group
        public async Task<bool> UpdateGroupAsync(ScheduleGroup group)
        {
            using var conn = CreateConnection();

            var sql = @"
        UPDATE ScheduleGroups
        SET GroupName = @GroupName,
            Description = @Description,
            IsActive = @IsActive
        WHERE GroupID = @GroupID";

            var rows = await conn.ExecuteAsync(sql, group);
            return rows > 0;
        }

        // Delete group
        public async Task<bool> DeleteGroupAsync(int groupId)
        {
            using var conn = CreateConnection();

            var sql = "UPDATE ScheduleGroups SET IsActive = 0 WHERE GroupID = @GroupID";
            var rows = await conn.ExecuteAsync(sql, new { GroupID = groupId });
            return rows > 0;
        }

        // Get schedules in group
        public async Task<List<Schedule>> GetSchedulesInGroupAsync(int groupId)
        {
            using var conn = CreateConnection();

            var sql = @"
        SELECT s.*, t.*
        FROM Schedules s
        INNER JOIN Tenants t ON s.TenantID = t.TenantID
        INNER JOIN ScheduleGroupMembers m ON s.ScheduleID = m.ScheduleID
        WHERE m.GroupID = @GroupID AND s.IsActive = 1
        ORDER BY s.ScheduleName";

            var schedules = await conn.QueryAsync<Schedule, Tenant, Schedule>(
                sql,
                (schedule, tenant) =>
                {
                    schedule.Tenant = tenant;
                    return schedule;
                },
                new { GroupID = groupId },
                splitOn: "TenantID"
            );

            return schedules.ToList();
        }

        // Add schedule to group
        public async Task<bool> AddScheduleToGroupAsync(int groupId, int scheduleId, string addedBy)
        {
            using var conn = CreateConnection();

            var sql = @"
        IF NOT EXISTS (SELECT 1 FROM ScheduleGroupMembers WHERE GroupID = @GroupID AND ScheduleID = @ScheduleID)
        BEGIN
            INSERT INTO ScheduleGroupMembers (GroupID, ScheduleID, AddedDate, AddedBy)
            VALUES (@GroupID, @ScheduleID, GETDATE(), @AddedBy);
        END";

            await conn.ExecuteAsync(sql, new { GroupID = groupId, ScheduleID = scheduleId, AddedBy = addedBy });
            return true;
        }

        // Remove schedule from group
        public async Task<bool> RemoveScheduleFromGroupAsync(int groupId, int scheduleId)
        {
            using var conn = CreateConnection();

            var sql = "DELETE FROM ScheduleGroupMembers WHERE GroupID = @GroupID AND ScheduleID = @ScheduleID";
            var rows = await conn.ExecuteAsync(sql, new { GroupID = groupId, ScheduleID = scheduleId });
            return rows > 0;
        }

        // Get user accessible groups
        public async Task<List<ScheduleGroup>> GetUserAccessibleGroupsAsync(string username)
        {
            using var conn = CreateConnection();

            var sql = @"
        SELECT g.*, COUNT(m.ScheduleID) AS ScheduleCount
        FROM ScheduleGroups g
        INNER JOIN UserGroupAccess u ON g.GroupID = u.GroupID
        LEFT JOIN ScheduleGroupMembers m ON g.GroupID = m.GroupID
        WHERE g.IsActive = 1 AND u.Username = @Username
        GROUP BY g.GroupID, g.GroupName, g.Description, g.IsActive, g.CreatedDate, g.CreatedBy
        ORDER BY g.GroupName";

            var groups = await conn.QueryAsync<ScheduleGroup>(sql, new { Username = username });
            return groups.ToList();
        }

        // Get user accessible schedules
        public async Task<List<Schedule>> GetUserAccessibleSchedulesAsync(string username)
        {
            using var conn = CreateConnection();

            var sql = @"
        SELECT DISTINCT s.*, t.*
        FROM Schedules s
        INNER JOIN Tenants t ON s.TenantID = t.TenantID
        INNER JOIN ScheduleGroupMembers m ON s.ScheduleID = m.ScheduleID
        INNER JOIN UserGroupAccess u ON m.GroupID = u.GroupID
        WHERE s.IsActive = 1 AND u.Username = @Username
        ORDER BY s.ScheduleName";

            var schedules = await conn.QueryAsync<Schedule, Tenant, Schedule>(
                sql,
                (schedule, tenant) =>
                {
                    schedule.Tenant = tenant;
                    return schedule;
                },
                new { Username = username },
                splitOn: "TenantID"
            );

            return schedules.ToList();
        }

        // Grant user access
        public async Task<bool> GrantUserAccessAsync(string username, int groupId, string accessLevel, string grantedBy)
        {
            using var conn = CreateConnection();

            var sql = @"
        IF EXISTS (SELECT 1 FROM UserGroupAccess WHERE Username = @Username AND GroupID = @GroupID)
        BEGIN
            UPDATE UserGroupAccess 
            SET AccessLevel = @AccessLevel
            WHERE Username = @Username AND GroupID = @GroupID;
        END
        ELSE
        BEGIN
            INSERT INTO UserGroupAccess (Username, GroupID, AccessLevel, GrantedDate, GrantedBy)
            VALUES (@Username, @GroupID, @AccessLevel, GETDATE(), @GrantedBy);
        END";

            await conn.ExecuteAsync(sql, new { Username = username, GroupID = groupId, AccessLevel = accessLevel, GrantedBy = grantedBy });
            return true;
        }

        // Revoke user access
        public async Task<bool> RevokeUserAccessAsync(string username, int groupId)
        {
            using var conn = CreateConnection();

            var sql = "DELETE FROM UserGroupAccess WHERE Username = @Username AND GroupID = @GroupID";
            var rows = await conn.ExecuteAsync(sql, new { Username = username, GroupID = groupId });
            return rows > 0;
        }

        // Get user access level
        public async Task<string?> GetUserAccessLevelAsync(string username, int groupId)
        {
            using var conn = CreateConnection();

            var sql = "SELECT AccessLevel FROM UserGroupAccess WHERE Username = @Username AND GroupID = @GroupID";
            return await conn.QueryFirstOrDefaultAsync<string>(sql, new { Username = username, GroupID = groupId });
        }
    }
}
