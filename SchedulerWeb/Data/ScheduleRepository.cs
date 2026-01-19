using Dapper;
using Microsoft.Data.SqlClient;
using SchedulerWeb.Models;
using SchedulerWeb.Models.ViewModels;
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
        public async Task<IEnumerable<Schedule>> GetAllSchedulesAsync(int? tenantId = null)
        {
            var sql = @"
        SELECT s.*, t.TenantName, t.TenantCode, t.IsActive as TenantIsActive
        FROM Schedules s
        INNER JOIN Tenants t ON s.TenantID = t.TenantID
        WHERE (@TenantID IS NULL OR s.TenantID = @TenantID)
        ORDER BY t.TenantName, s.ScheduleName";

            using var connection = new SqlConnection(_connectionString);
            var schedules = await connection.QueryAsync<Schedule, Tenant, Schedule>(
                sql,
                (schedule, tenant) =>
                {
                    schedule.Tenant = tenant;
                    return schedule;
                },
                new { TenantID = tenantId },
                splitOn: "TenantName"
            );

            return schedules;
        }
        //public async Task<List<Schedule>> GetAllSchedulesAsync(int? tenantId = null)
        //{
        //    using var conn = CreateConnection();

        //    var sql = @"
        //        SELECT s.*, t.*
        //        FROM Schedules s
        //        INNER JOIN Tenants t ON s.TenantID = t.TenantID
        //        WHERE s.IsActive = 1
        //            AND (@TenantID IS NULL OR s.TenantID = @TenantID)
        //        ORDER BY s.ScheduleName";

        //    var schedules = await conn.QueryAsync<Schedule, Tenant, Schedule>(
        //        sql,
        //        (schedule, tenant) =>
        //        {
        //            schedule.Tenant = tenant;
        //            return schedule;
        //        },
        //        new { TenantID = tenantId },
        //        splitOn: "TenantID"
        //    );

        //    return schedules.ToList();
        //}


        // Add these methods to the existing ScheduleRepository class

        // Get all user access for a specific group (with user details)
        public async Task<List<UserGroupAccessItem>> GetGroupUserAccessAsync(int groupId)
        {
            using var conn = CreateConnection();

            var sql = @"
        SELECT 
            uga.AccessID,
            uga.Username,
            uga.GroupID,
            uga.AccessLevel,
            uga.GrantedDate,
            uga.GrantedBy,
            sg.GroupName,
            u.DisplayName
        FROM UserGroupAccess uga
        INNER JOIN ScheduleGroups sg ON uga.GroupID = sg.GroupID
        LEFT JOIN Users u ON uga.Username = u.Username
        WHERE uga.GroupID = @GroupID
        ORDER BY uga.Username";

            var result = await conn.QueryAsync<UserGroupAccessItem>(sql, new { GroupID = groupId });
            return result.ToList();
        }

        // Check if user has any access to a group
        public async Task<bool> HasUserGroupAccessAsync(string username, int groupId)
        {
            using var conn = CreateConnection();

            var sql = @"
        SELECT COUNT(*) 
        FROM UserGroupAccess 
        WHERE Username = @Username AND GroupID = @GroupID";

            var count = await conn.ExecuteScalarAsync<int>(sql, new { Username = username, GroupID = groupId });
            return count > 0;
        }

        // Get user's access level for a group
        public async Task<string?> GetUserGroupAccessLevelAsync(string username, int groupId)
        {
            using var conn = CreateConnection();

            var sql = @"
        SELECT AccessLevel 
        FROM UserGroupAccess 
        WHERE Username = @Username AND GroupID = @GroupID";

            return await conn.QueryFirstOrDefaultAsync<string>(sql, new { Username = username, GroupID = groupId });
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


        public async Task<Tenant?> GetTenantByIdAsync(int tenantId)
        {
            var sql = "SELECT * FROM Tenants WHERE TenantID = @TenantID";

            using var connection = new SqlConnection(_connectionString);
            return await connection.QueryFirstOrDefaultAsync<Tenant>(sql, new { TenantID = tenantId });
        }

        public async Task DeleteRecurringExceptionsAsync(Guid recurrenceGroupId)
        {
            var sql = "DELETE FROM ScheduleExceptions WHERE RecurrenceGroupID = @RecurrenceGroupID";

            using var connection = new SqlConnection(_connectionString);
            await connection.ExecuteAsync(sql, new { RecurrenceGroupID = recurrenceGroupId });
        }

        // Add these methods to the existing ScheduleRepository class

        /// <summary>
        /// Get schedules that user has access to based on group membership
        /// Admins see all schedules
        /// </summary>
        //public async Task<List<Schedule>> GetUserAccessibleSchedulesAsync(string username, int? tenantId = null)
        //{
        //    using var conn = CreateConnection();

        //    // This query returns:
        //    // 1. Schedules from groups the user has access to
        //    // 2. Schedules not in any group IF user has "Ungrouped" access
        //    var sql = @"
        //SELECT DISTINCT s.*, t.*
        //FROM Schedules s
        //INNER JOIN Tenants t ON s.TenantID = t.TenantID
        //LEFT JOIN ScheduleGroupMembers sgm ON s.ScheduleID = sgm.ScheduleID
        //LEFT JOIN UserGroupAccess uga ON sgm.GroupID = uga.GroupID AND uga.Username = @Username
        //WHERE s.IsActive = 1
        //    AND (@TenantID IS NULL OR s.TenantID = @TenantID)
        //    AND (
        //        -- User has access to a group containing this schedule
        //        uga.Username IS NOT NULL
        //        OR
        //        -- Schedule is ungrouped AND user has ungrouped access
        //        (sgm.GroupID IS NULL AND EXISTS (
        //            SELECT 1 FROM UserGroupAccess 
        //            WHERE Username = @Username AND GroupID = -1
        //        ))
        //    )
        //ORDER BY s.ScheduleName";

        //    var schedules = await conn.QueryAsync<Schedule, Tenant, Schedule>(
        //        sql,
        //        (schedule, tenant) =>
        //        {
        //            schedule.Tenant = tenant;
        //            return schedule;
        //        },
        //        new { Username = username, TenantID = tenantId },
        //        splitOn: "TenantID"
        //    );

        //    return schedules.ToList();
        //}

        /// <summary>
        /// Get schedules that are not in any group
        /// </summary>
        public async Task<List<Schedule>> GetUngroupedSchedulesAsync(int? tenantId = null)
        {
            using var conn = CreateConnection();

            var sql = @"
        SELECT s.*, t.*
        FROM Schedules s
        INNER JOIN Tenants t ON s.TenantID = t.TenantID
        WHERE (@TenantID IS NULL OR s.TenantID = @TenantID)
            AND NOT EXISTS (
                SELECT 1 FROM ScheduleGroupMembers sgm 
                WHERE sgm.ScheduleID = s.ScheduleID
            )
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

        /// <summary>
        /// Get groups user has access to (excluding the virtual Ungrouped group)
        /// </summary>
        public async Task<List<ScheduleGroup>> GetUserAccessibleGroupsAsync(string username)
        {
            using var conn = CreateConnection();

            var sql = @"
        SELECT g.*, COUNT(DISTINCT m.ScheduleID) AS ScheduleCount
        FROM ScheduleGroups g
        INNER JOIN UserGroupAccess u ON g.GroupID = u.GroupID
        LEFT JOIN ScheduleGroupMembers m ON g.GroupID = m.GroupID
        WHERE g.IsActive = 1 AND u.Username = @Username
        GROUP BY g.GroupID, g.GroupName, g.Description, g.IsActive, g.CreatedDate, g.CreatedBy
        ORDER BY g.GroupName";

            var groups = await conn.QueryAsync<ScheduleGroup>(sql, new { Username = username });
            return groups.ToList();
        }

        /// <summary>
        /// Check if user can access a specific schedule
        /// </summary>
        public async Task<bool> CanUserAccessScheduleAsync(string username, int scheduleId)
        {
            using var conn = CreateConnection();

            var sql = @"
        SELECT COUNT(*)
        FROM Schedules s
        LEFT JOIN ScheduleGroupMembers sgm ON s.ScheduleID = sgm.ScheduleID
        LEFT JOIN UserGroupAccess uga ON sgm.GroupID = uga.GroupID
        WHERE s.ScheduleID = @ScheduleID
            AND (
                -- User has access via group
                uga.Username = @Username
                OR
                -- Schedule is ungrouped AND user has ungrouped access
                (sgm.GroupID IS NULL AND EXISTS (
                    SELECT 1 FROM UserGroupAccess 
                    WHERE Username = @Username AND GroupID = -1
                ))
            )";

            var count = await conn.ExecuteScalarAsync<int>(sql, new { ScheduleID = scheduleId, Username = username });
            return count > 0;
        }

        /// <summary>
        /// Check if user can edit a specific schedule
        /// </summary>
        public async Task<bool> CanUserEditScheduleAsync(string username, int scheduleId)
        {
            using var conn = CreateConnection();

            var sql = @"
        SELECT COUNT(*)
        FROM Schedules s
        LEFT JOIN ScheduleGroupMembers sgm ON s.ScheduleID = sgm.ScheduleID
        LEFT JOIN UserGroupAccess uga ON sgm.GroupID = uga.GroupID
        WHERE s.ScheduleID = @ScheduleID
            AND (
                -- User has edit access via group
                (uga.Username = @Username AND uga.AccessLevel IN ('Edit', 'Admin'))
                OR
                -- Schedule is ungrouped AND user has ungrouped edit access
                (sgm.GroupID IS NULL AND EXISTS (
                    SELECT 1 FROM UserGroupAccess 
                    WHERE Username = @Username 
                        AND GroupID = -1 
                        AND AccessLevel IN ('Edit', 'Admin')
                ))
            )";

            var count = await conn.ExecuteScalarAsync<int>(sql, new { ScheduleID = scheduleId, Username = username });
            return count > 0;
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
        WHERE m.GroupID = @GroupID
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
        //public async Task<List<ScheduleGroup>> GetUserAccessibleGroupsAsync(string username)
        //{
        //    using var conn = CreateConnection();

        //    var sql = @"
        //SELECT g.*, COUNT(m.ScheduleID) AS ScheduleCount
        //FROM ScheduleGroups g
        //INNER JOIN UserGroupAccess u ON g.GroupID = u.GroupID
        //LEFT JOIN ScheduleGroupMembers m ON g.GroupID = m.GroupID
        //WHERE g.IsActive = 1 AND u.Username = @Username
        //GROUP BY g.GroupID, g.GroupName, g.Description, g.IsActive, g.CreatedDate, g.CreatedBy
        //ORDER BY g.GroupName";

        //    var groups = await conn.QueryAsync<ScheduleGroup>(sql, new { Username = username });
        //    return groups.ToList();
        //}

        // Get user accessible schedules
        // Remove the duplicate GetUserAccessibleSchedulesAsync(string username) method
        // and keep only this overloaded version that handles both cases:

        /// <summary>
        /// Get schedules that user has access to based on group membership
        /// Admins see all schedules
        /// </summary>
        public async Task<List<Schedule>> GetUserAccessibleSchedulesAsync(string username, int? tenantId = null)
        {
            using var conn = CreateConnection();

            // This query returns:
            // 1. Schedules from groups the user has access to
            // 2. Schedules not in any group IF user has "Ungrouped" access
            var sql = @"
        SELECT DISTINCT s.*, t.TenantName, t.TenantCode, t.IsActive as TenantIsActive
        FROM Schedules s
        INNER JOIN Tenants t ON s.TenantID = t.TenantID
        LEFT JOIN ScheduleGroupMembers sgm ON s.ScheduleID = sgm.ScheduleID
        LEFT JOIN UserGroupAccess uga ON sgm.GroupID = uga.GroupID AND uga.Username = @Username
        WHERE (@TenantID IS NULL OR s.TenantID = @TenantID)
            AND (
                uga.Username IS NOT NULL
                OR
                (sgm.GroupID IS NULL AND EXISTS (
                    SELECT 1 FROM UserGroupAccess 
                    WHERE Username = @Username AND GroupID = -1
                ))
            )
        ORDER BY s.ScheduleName";

            var schedules = await conn.QueryAsync<Schedule, Tenant, Schedule>(
                sql,
                (schedule, tenant) =>
                {
                    schedule.Tenant = tenant;
                    return schedule;
                },
                new { Username = username, TenantID = tenantId },
                splitOn: "TenantName"
            );

            return schedules.ToList();
        }

        // Overload without tenant parameter - calls the main method
        public async Task<List<Schedule>> GetUserAccessibleSchedulesAsync(string username)
        {
            return await GetUserAccessibleSchedulesAsync(username, null);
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
