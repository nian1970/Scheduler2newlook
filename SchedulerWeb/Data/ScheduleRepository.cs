using Dapper;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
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
            AND s.IsActive = 1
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

        //public async Task<bool> SaveOpeningHoursAsync(int scheduleId, List<OpeningHours> hours)
        public async Task<bool> SaveOpeningHoursAsync(int scheduleId, List<OpeningHours> hours, string modifiedBy = null)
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
            Period3_StartTime, 
            Period3_EndTime, 
            Period4_StartTime, 
            Period4_EndTime, 
            IsClosed,
            ClosedMessagePrompt,
            ClosedMessageAudioFile,
            RedirectToNumber,
            ClearCall,
            Closed1_MessageAudioFile,
            Closed1_RedirectToNumber,
            Closed1_ClearCall,
            Closed2_MessageAudioFile,
            Closed2_RedirectToNumber,
            Closed2_ClearCall,
            Closed3_MessageAudioFile,
            Closed3_RedirectToNumber,
            Closed3_ClearCall
        )
        VALUES (
            @ScheduleID, 
            @DayOfWeek, 
            @Period1_StartTime, 
            @Period1_EndTime, 
            @Period2_StartTime, 
            @Period2_EndTime, 
            @Period3_StartTime, 
            @Period3_EndTime, 
            @Period4_StartTime, 
            @Period4_EndTime, 
            @IsClosed,
            @ClosedMessagePrompt,
            @ClosedMessageAudioFile,
            @RedirectToNumber,
            @ClearCall,
            @Closed1_MessageAudioFile,
            @Closed1_RedirectToNumber,
            @Closed1_ClearCall,
            @Closed2_MessageAudioFile,
            @Closed2_RedirectToNumber,
            @Closed2_ClearCall,
            @Closed3_MessageAudioFile,
            @Closed3_RedirectToNumber,
            @Closed3_ClearCall
        )";

            await conn.ExecuteAsync(sql, hours);

            // Update the Schedule's ModifiedDate and ModifiedBy
            await conn.ExecuteAsync(@"
              UPDATE Schedules 
              SET ModifiedDate = GETDATE(), 
              ModifiedBy = @ModifiedBy 
              WHERE ScheduleID = @ScheduleID",
                new { ScheduleID = scheduleId, ModifiedBy = modifiedBy }
            );

            return true;
        }

        //public async Task<bool> SaveOpeningHoursAsync(int scheduleId, List<OpeningHours> hours)
        //{
        //    using var conn = CreateConnection();

        //    // Delete existing and insert new
        //    await conn.ExecuteAsync("DELETE FROM OpeningHours WHERE ScheduleID = @ScheduleID", new { ScheduleID = scheduleId });

        //    var sql = @"
        //         INSERT INTO OpeningHours (
        //             ScheduleID, 
        //             DayOfWeek, 
        //             Period1_StartTime, 
        //             Period1_EndTime, 
        //             Period2_StartTime, 
        //             Period2_EndTime, 
        //             Period3_StartTime, 
        //             Period3_EndTime, 
        //             Period4_StartTime, 
        //             Period4_EndTime, 
        //             IsClosed,
        //             ClosedMessagePrompt,
        //             ClosedMessageAudioFile,
        //             RedirectToNumber,
        //             Closed1_MessageAudioFile,
        //             Closed1_RedirectToNumber,
        //             Closed2_MessageAudioFile,
        //             Closed2_RedirectToNumber,
        //             Closed3_MessageAudioFile,
        //             Closed3_RedirectToNumber
        //         )
        //         VALUES (
        //             @ScheduleID, 
        //             @DayOfWeek, 
        //             @Period1_StartTime, 
        //             @Period1_EndTime, 
        //             @Period2_StartTime, 
        //             @Period2_EndTime, 
        //             @Period3_StartTime, 
        //             @Period3_EndTime, 
        //             @Period4_StartTime, 
        //             @Period4_EndTime, 
        //             @IsClosed,
        //             @ClosedMessagePrompt,
        //             @ClosedMessageAudioFile,
        //             @RedirectToNumber,
        //             @Closed1_MessageAudioFile,
        //             @Closed1_RedirectToNumber,
        //             @Closed2_MessageAudioFile,
        //             @Closed2_RedirectToNumber,
        //             @Closed3_MessageAudioFile,
        //             @Closed3_RedirectToNumber
        //         )";

        //    await conn.ExecuteAsync(sql, hours);
        //    return true;
        //}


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

        public async Task<List<Schedule>> GetUngroupedSchedulesAsync(int? tenantId = null)
        {
            using var conn = CreateConnection();

            var sql = @"
        SELECT s.*, t.*
        FROM Schedules s
        INNER JOIN Tenants t ON s.TenantID = t.TenantID
        WHERE (@TenantID IS NULL OR s.TenantID = @TenantID)
            AND s.IsActive = 1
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
        SELECT g.*, COUNT(DISTINCT s.ScheduleID) AS ScheduleCount
        FROM ScheduleGroups g
        INNER JOIN UserGroupAccess u ON g.GroupID = u.GroupID
        LEFT JOIN ScheduleGroupMembers m ON g.GroupID = m.GroupID
        LEFT JOIN Schedules s ON m.ScheduleID = s.ScheduleID AND s.IsActive = 1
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
            AND s.IsActive = 1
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
            AND s.IsActive = 1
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

        public async Task<ScheduleException?> GetExceptionByRecurrenceGroupAsync(Guid recurrenceGroupId)
        {
            using var conn = CreateConnection();

            var sql = @"
        SELECT TOP 1 *
        FROM ScheduleExceptions
        WHERE RecurrenceGroupID = @RecurrenceGroupId
            AND IsActive = 1
        ORDER BY StartDateTime";

            return await conn.QueryFirstOrDefaultAsync<ScheduleException>(sql, new
            {
                RecurrenceGroupId = recurrenceGroupId
            });
        }

        /// <summary>
        /// Update all exceptions in a recurring series
        /// </summary>
        public async Task<int> UpdateRecurringSeriesAsync(
            Guid recurrenceGroupId,
            string exceptionName,
            string exceptionType,
            int? exceptionTypeId,        // ← ADD THIS PARAMETER
            string status,
            string? closedMessageAudioFile,
            string? redirectToNumber,
            bool clearCall,
            TimeSpan newStartTime,
            TimeSpan newEndTime,
            string modifiedBy)
        {
    using var conn = CreateConnection();

            var sql = @"
             UPDATE ScheduleExceptions
             SET 
                 ExceptionName = @ExceptionName,
                 ExceptionType = @ExceptionType,
                 ExceptionTypeID = @ExceptionTypeID,    -- ← ADD THIS LINE
                 Status = @Status,
                 ClosedMessageAudioFile = @ClosedMessageAudioFile,
                 RedirectToNumber = @RedirectToNumber,
                 ClearCall = @ClearCall,
                 StartDateTime = DATEADD(SECOND, @NewStartTimeSeconds, CAST(CAST(StartDateTime AS DATE) AS DATETIME)),
                 EndDateTime = DATEADD(SECOND, @NewEndTimeSeconds, CAST(CAST(EndDateTime AS DATE) AS DATETIME)),
                 ModifiedDate = GETDATE(),
                 ModifiedBy = @ModifiedBy
             WHERE RecurrenceGroupID = @RecurrenceGroupId
                 AND IsActive = 1";

            var rowsAffected = await conn.ExecuteAsync(sql, new
            {
                RecurrenceGroupId = recurrenceGroupId,
                ExceptionName = exceptionName,
                ExceptionType = exceptionType,
                ExceptionTypeID = exceptionTypeId,    // ← ADD THIS LINE
                Status = status,
                ClosedMessageAudioFile = closedMessageAudioFile,
                RedirectToNumber = redirectToNumber,
                ClearCall = clearCall,
                NewStartTimeSeconds = (int)newStartTime.TotalSeconds,
                NewEndTimeSeconds = (int)newEndTime.TotalSeconds,
                ModifiedBy = modifiedBy
            });

            return rowsAffected;
}



        // Add these methods to your ScheduleRepository.cs implementation class

        // Replace the #region ExceptionType Management section in your ScheduleRepository.cs
        // with this Dapper-based implementation:

        #region ExceptionType Management

        public async Task<List<ExceptionType>> GetAllExceptionTypesAsync(int tenantId)
        {
            using var conn = CreateConnection();

            var sql = @"
        SELECT et.*, 
               COUNT(se.ExceptionID) as ExceptionCount
        FROM ExceptionTypes et
        LEFT JOIN ScheduleExceptions se ON et.ExceptionTypeID = se.ExceptionTypeID
        WHERE et.TenantID = @TenantID
        GROUP BY et.ExceptionTypeID, et.TenantID, et.TypeName, et.Description, 
                 et.IsActive, et.SortOrder, et.CreatedDate, et.CreatedBy, 
                 et.ModifiedDate, et.ModifiedBy
        ORDER BY et.SortOrder, et.TypeName";

            var types = await conn.QueryAsync<ExceptionType>(sql, new { TenantID = tenantId });

            // Note: ScheduleExceptions collection won't be populated, but we have the count
            // If you need the full list, you'd need a second query
            return types.ToList();
        }

        public async Task<List<ExceptionType>> GetActiveExceptionTypesAsync(int tenantId)
        {
            using var conn = CreateConnection();

            var sql = @"
        SELECT *
        FROM ExceptionTypes
        WHERE TenantID = @TenantID 
          AND IsActive = 1
        ORDER BY SortOrder, TypeName";

            var types = await conn.QueryAsync<ExceptionType>(sql, new { TenantID = tenantId });
            return types.ToList();
        }

        public async Task<ExceptionType?> GetExceptionTypeByIdAsync(int exceptionTypeId)
        {
            using var conn = CreateConnection();

            var sql = @"
        SELECT et.*, t.*
        FROM ExceptionTypes et
        INNER JOIN Tenants t ON et.TenantID = t.TenantID
        WHERE et.ExceptionTypeID = @ExceptionTypeID";

            var result = await conn.QueryAsync<ExceptionType, Tenant, ExceptionType>(
                sql,
                (exceptionType, tenant) =>
                {
                    exceptionType.Tenant = tenant;
                    return exceptionType;
                },
                new { ExceptionTypeID = exceptionTypeId },
                splitOn: "TenantID"
            );

            var exceptionType = result.FirstOrDefault();

            // Get associated schedule exceptions if needed
            if (exceptionType != null)
            {
                var exceptionsSql = @"
            SELECT *
            FROM ScheduleExceptions
            WHERE ExceptionTypeID = @ExceptionTypeID";

                var exceptions = await conn.QueryAsync<ScheduleException>(
                    exceptionsSql,
                    new { ExceptionTypeID = exceptionTypeId }
                );

                exceptionType.ScheduleExceptions = exceptions.ToList();
            }

            return exceptionType;
        }

        public async Task<int> CreateExceptionTypeAsync(ExceptionType exceptionType)
        {
            using var conn = CreateConnection();

            var sql = @"
        INSERT INTO ExceptionTypes (
            TenantID, TypeName, Description, IsActive, SortOrder, 
            CreatedDate, CreatedBy, ModifiedDate, ModifiedBy
        )
        VALUES (
            @TenantID, @TypeName, @Description, @IsActive, @SortOrder,
            GETDATE(), @CreatedBy, GETDATE(), @ModifiedBy
        );
        SELECT CAST(SCOPE_IDENTITY() as int);";

            return await conn.ExecuteScalarAsync<int>(sql, exceptionType);
        }

        public async Task UpdateExceptionTypeAsync(ExceptionType exceptionType)
        {
            using var conn = CreateConnection();

            var sql = @"
        UPDATE ExceptionTypes
        SET TypeName = @TypeName,
            Description = @Description,
            IsActive = @IsActive,
            SortOrder = @SortOrder,
            ModifiedDate = GETDATE(),
            ModifiedBy = @ModifiedBy
        WHERE ExceptionTypeID = @ExceptionTypeID";

            await conn.ExecuteAsync(sql, exceptionType);
        }

        public async Task DeleteExceptionTypeAsync(int exceptionTypeId)
        {
            using var conn = CreateConnection();

            var sql = @"
        UPDATE ExceptionTypes
        SET IsActive = 0,
            ModifiedDate = GETDATE()
        WHERE ExceptionTypeID = @ExceptionTypeID";

            await conn.ExecuteAsync(sql, new { ExceptionTypeID = exceptionTypeId });
        }

        public async Task RestoreExceptionTypeAsync(int exceptionTypeId)
        {
            using var conn = CreateConnection();

            var sql = @"
        UPDATE ExceptionTypes
        SET IsActive = 1,
            ModifiedDate = GETDATE()
        WHERE ExceptionTypeID = @ExceptionTypeID";

            await conn.ExecuteAsync(sql, new { ExceptionTypeID = exceptionTypeId });
        }

        public async Task<int> GetExceptionCountByTypeAsync(int exceptionTypeId)
        {
            using var conn = CreateConnection();

            var sql = @"
        SELECT COUNT(*)
        FROM ScheduleExceptions
        WHERE ExceptionTypeID = @ExceptionTypeID";

            return await conn.ExecuteScalarAsync<int>(sql, new { ExceptionTypeID = exceptionTypeId });
        }

        public async Task<List<ExceptionType>> GetExceptionTypesForDropdownAsync(int tenantId, int? currentExceptionTypeId = null)
        {
            using var conn = CreateConnection();

            var sql = @"
        SELECT *
        FROM ExceptionTypes
        WHERE TenantID = @TenantID 
          AND (IsActive = 1 OR (@CurrentExceptionTypeID IS NOT NULL AND ExceptionTypeID = @CurrentExceptionTypeID))
        ORDER BY SortOrder, TypeName";

            var types = await conn.QueryAsync<ExceptionType>(sql, new
            {
                TenantID = tenantId,
                CurrentExceptionTypeID = currentExceptionTypeId
            });

            return types.ToList();
        }

        #endregion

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
            AND IsActive = 1                    -- ← ADD THIS LINE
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
                   ScheduleID, ExceptionName, StartDateTime, EndDateTime, ExceptionType, ExceptionTypeID, Status,
                   ClosedMessagePrompt, ClosedMessageAudioFile, RedirectToNumber, ClearCall, 
                   IsRecurring, RecurrencePattern, RecurrenceGroupID,
                   IsActive, CreatedDate, ModifiedDate, CreatedBy
               )
               VALUES (
                   @ScheduleID, @ExceptionName, @StartDateTime, @EndDateTime, @ExceptionType, @ExceptionTypeID, @Status,
                   @ClosedMessagePrompt, @ClosedMessageAudioFile, @RedirectToNumber, @ClearCall,
                   @IsRecurring, @RecurrencePattern, @RecurrenceGroupID,
                   @IsActive, GETDATE(), GETDATE(), @CreatedBy
               );
               SELECT CAST(SCOPE_IDENTITY() as int);";

            //var sql = @"
            //    INSERT INTO ScheduleExceptions (
            //        ScheduleID, ExceptionName, StartDateTime, EndDateTime, ExceptionType, Status,
            //        ClosedMessagePrompt, ClosedMessageAudioFile, RedirectToNumber, ClearCall, 
            //        IsRecurring, RecurrencePattern, RecurrenceGroupID,
            //        IsActive, CreatedDate, ModifiedDate, CreatedBy
            //    )
            //    VALUES (
            //        @ScheduleID, @ExceptionName, @StartDateTime, @EndDateTime, @ExceptionType, @Status,
            //        @ClosedMessagePrompt, @ClosedMessageAudioFile, @RedirectToNumber, @ClearCall,
            //        @IsRecurring, @RecurrencePattern, @RecurrenceGroupID,
            //        @IsActive, GETDATE(), GETDATE(), @CreatedBy
            //    );
            //    SELECT CAST(SCOPE_IDENTITY() as int);";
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
                ExceptionTypeID = @ExceptionTypeID,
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
            //    var sql = @"
            //UPDATE ScheduleExceptions
            //SET ExceptionName = @ExceptionName,
            //    StartDateTime = @StartDateTime,
            //    EndDateTime = @EndDateTime,
            //    ExceptionType = @ExceptionType,
            //    Status = @Status,
            //    ClosedMessagePrompt = @ClosedMessagePrompt,
            //    ClosedMessageAudioFile = @ClosedMessageAudioFile,
            //    RedirectToNumber = @RedirectToNumber,
            //    ClearCall = @ClearCall,
            //    IsRecurring = @IsRecurring,
            //    RecurrencePattern = @RecurrencePattern,
            //    ModifiedDate = GETDATE(),
            //    ModifiedBy = @ModifiedBy
            //WHERE ExceptionID = @ExceptionID";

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
         SELECT g.*, COUNT(DISTINCT s.ScheduleID) AS ScheduleCount
        FROM ScheduleGroups g
        LEFT JOIN ScheduleGroupMembers m ON g.GroupID = m.GroupID
        LEFT JOIN Schedules s ON m.ScheduleID = s.ScheduleID AND s.IsActive = 1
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

            // Step 1: Remove all schedule memberships from this group
            // This FREES the schedules - they remain in Schedules table
            var deleteMembersSql = "DELETE FROM ScheduleGroupMembers WHERE GroupID = @GroupID";
            await conn.ExecuteAsync(deleteMembersSql, new { GroupID = groupId });

            // Step 2: Remove user access entries for this group
            var deleteAccessSql = "DELETE FROM UserGroupAccess WHERE GroupID = @GroupID";
            await conn.ExecuteAsync(deleteAccessSql, new { GroupID = groupId });

            // Step 3: Delete the group itself (hard delete)
            var deleteGroupSql = "DELETE FROM ScheduleGroups WHERE GroupID = @GroupID";
            var rows = await conn.ExecuteAsync(deleteGroupSql, new { GroupID = groupId });

            return rows > 0;
            //var sql = "UPDATE ScheduleGroups SET IsActive = 0 WHERE GroupID = @GroupID";
            //var rows = await conn.ExecuteAsync(sql, new { GroupID = groupId });
            //return rows > 0;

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
            AND s.IsActive = 1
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
            AND s.IsActive = 1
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

        // Get group names for a single schedule
        public async Task<List<string>> GetScheduleGroupNamesAsync(int scheduleId)
        {
            using var conn = CreateConnection();

            var sql = @"
        SELECT g.GroupName
        FROM ScheduleGroups g
        INNER JOIN ScheduleGroupMembers m ON g.GroupID = m.GroupID
        WHERE m.ScheduleID = @ScheduleID AND g.IsActive = 1
        ORDER BY g.GroupName";

            var groupNames = await conn.QueryAsync<string>(sql, new { ScheduleID = scheduleId });
            return groupNames.ToList();
        }

        // Get groups for multiple schedules (more efficient for bulk operations)
        public async Task<Dictionary<int, List<string>>> GetScheduleGroupNamesBulkAsync(IEnumerable<int> scheduleIds)
        {
            using var conn = CreateConnection();

            var sql = @"
        SELECT m.ScheduleID, g.GroupName
        FROM ScheduleGroupMembers m
        INNER JOIN ScheduleGroups g ON m.GroupID = g.GroupID
        WHERE m.ScheduleID IN @ScheduleIds AND g.IsActive = 1
        ORDER BY m.ScheduleID, g.GroupName";

            var results = await conn.QueryAsync<(int ScheduleID, string GroupName)>(
                sql,
                new { ScheduleIds = scheduleIds }
            );

            // Group by ScheduleID
            return results
                .GroupBy(r => r.ScheduleID)
                .ToDictionary(
                    g => g.Key,
                    g => g.Select(x => x.GroupName).ToList()
                );
        }

        public async Task<List<Schedule>> GetSchedulesByUserGroupsAsync(string username, int tenantId)
        {
            using var connection = new SqlConnection(_connectionString);

            var sql = @"
        SELECT DISTINCT s.*
        FROM Schedules s
        INNER JOIN ScheduleGroupMembers sgm ON s.ScheduleID = sgm.ScheduleID
        INNER JOIN UserGroupAccess uga ON sgm.GroupID = uga.GroupID
        WHERE s.TenantID = @TenantId
          AND s.IsActive = 1
          AND uga.Username = @Username
        ORDER BY s.ScheduleName";

            var schedules = await connection.QueryAsync<Schedule>(sql, new
            {
                Username = username,
                TenantId = tenantId
            });

            return schedules.AsList();
        }


        public async Task<bool> CanUserEditScheduleViaGroupAsync(string username, int scheduleId)
        {
            using var connection = new SqlConnection(_connectionString);

            var sql = @"
        SELECT COUNT(*)
        FROM UserGroupAccess uga
        INNER JOIN ScheduleGroupMembers sgm ON uga.GroupID = sgm.GroupID
        WHERE uga.Username = @Username
          AND sgm.ScheduleID = @ScheduleId
          AND uga.AccessLevel IN ('Edit', 'Admin')"; 

            var count = await connection.ExecuteScalarAsync<int>(sql, new
            {
                Username = username,
                ScheduleId = scheduleId
            });

            return count > 0;
        }


        // Get status for multiple schedules (more efficient for bulk operations)
        public async Task<Dictionary<int, string>> GetScheduleStatusesBulkAsync(IEnumerable<int> scheduleIds, DateTime? checkDateTime = null)
        {
            using var conn = CreateConnection();

            var statusDict = new Dictionary<int, string>();
            var checkTime = checkDateTime ?? DateTime.Now;

            // Call stored procedure for each schedule
            // Note: This could be optimized with a bulk stored procedure if needed
            foreach (var scheduleId in scheduleIds)
            {
                try
                {
                    var result = await conn.QueryFirstOrDefaultAsync<ScheduleStatusResult>(
                        "usp_GetScheduleStatus",
                        new { ScheduleID = scheduleId, CheckDateTime = checkTime },
                        commandType: CommandType.StoredProcedure
                    );
                    statusDict[scheduleId] = result?.Status ?? "Unknown";
                }
                catch
                {
                    statusDict[scheduleId] = "Error";
                }
            }

            return statusDict;
        }
    }
}


//using Dapper;
//using Microsoft.Data.SqlClient;
//using SchedulerWeb.Models;
//using SchedulerWeb.Models.ViewModels;
//using System.Data;

//namespace SchedulerWeb.Data
//{
//    public class ScheduleRepository : IScheduleRepository
//    {
//        private readonly string _connectionString;

//        public ScheduleRepository(IConfiguration configuration)
//        {
//            _connectionString = configuration.GetConnectionString("DefaultConnection")
//                ?? throw new ArgumentNullException("Connection string not found");
//        }

//        private IDbConnection CreateConnection() => new SqlConnection(_connectionString);

//        // Get all schedules
//        public async Task<IEnumerable<Schedule>> GetAllSchedulesAsync(int? tenantId = null)
//        {
//            var sql = @"
//        SELECT s.*, t.TenantName, t.TenantCode, t.IsActive as TenantIsActive
//        FROM Schedules s
//        INNER JOIN Tenants t ON s.TenantID = t.TenantID
//        WHERE (@TenantID IS NULL OR s.TenantID = @TenantID)
//        ORDER BY t.TenantName, s.ScheduleName";

//            using var connection = new SqlConnection(_connectionString);
//            var schedules = await connection.QueryAsync<Schedule, Tenant, Schedule>(
//                sql,
//                (schedule, tenant) =>
//                {
//                    schedule.Tenant = tenant;
//                    return schedule;
//                },
//                new { TenantID = tenantId },
//                splitOn: "TenantName"
//            );

//            return schedules;
//        }
//        //public async Task<List<Schedule>> GetAllSchedulesAsync(int? tenantId = null)
//        //{
//        //    using var conn = CreateConnection();

//        //    var sql = @"
//        //        SELECT s.*, t.*
//        //        FROM Schedules s
//        //        INNER JOIN Tenants t ON s.TenantID = t.TenantID
//        //        WHERE s.IsActive = 1
//        //            AND (@TenantID IS NULL OR s.TenantID = @TenantID)
//        //        ORDER BY s.ScheduleName";

//        //    var schedules = await conn.QueryAsync<Schedule, Tenant, Schedule>(
//        //        sql,
//        //        (schedule, tenant) =>
//        //        {
//        //            schedule.Tenant = tenant;
//        //            return schedule;
//        //        },
//        //        new { TenantID = tenantId },
//        //        splitOn: "TenantID"
//        //    );

//        //    return schedules.ToList();
//        //}


//        // Add these methods to the existing ScheduleRepository class

//        // Get all user access for a specific group (with user details)
//        public async Task<List<UserGroupAccessItem>> GetGroupUserAccessAsync(int groupId)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//        SELECT 
//            uga.AccessID,
//            uga.Username,
//            uga.GroupID,
//            uga.AccessLevel,
//            uga.GrantedDate,
//            uga.GrantedBy,
//            sg.GroupName,
//            u.DisplayName
//        FROM UserGroupAccess uga
//        INNER JOIN ScheduleGroups sg ON uga.GroupID = sg.GroupID
//        LEFT JOIN Users u ON uga.Username = u.Username
//        WHERE uga.GroupID = @GroupID
//        ORDER BY uga.Username";

//            var result = await conn.QueryAsync<UserGroupAccessItem>(sql, new { GroupID = groupId });
//            return result.ToList();
//        }

//        // Check if user has any access to a group
//        public async Task<bool> HasUserGroupAccessAsync(string username, int groupId)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//        SELECT COUNT(*) 
//        FROM UserGroupAccess 
//        WHERE Username = @Username AND GroupID = @GroupID";

//            var count = await conn.ExecuteScalarAsync<int>(sql, new { Username = username, GroupID = groupId });
//            return count > 0;
//        }

//        // Get user's access level for a group
//        public async Task<string?> GetUserGroupAccessLevelAsync(string username, int groupId)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//        SELECT AccessLevel 
//        FROM UserGroupAccess 
//        WHERE Username = @Username AND GroupID = @GroupID";

//            return await conn.QueryFirstOrDefaultAsync<string>(sql, new { Username = username, GroupID = groupId });
//        }

//        // Get schedule by ID
//        public async Task<Schedule?> GetScheduleByIdAsync(int scheduleId)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//                SELECT s.*, t.*
//                FROM Schedules s
//                INNER JOIN Tenants t ON s.TenantID = t.TenantID
//                WHERE s.ScheduleID = @ScheduleID";

//            var schedules = await conn.QueryAsync<Schedule, Tenant, Schedule>(
//                sql,
//                (schedule, tenant) =>
//                {
//                    schedule.Tenant = tenant;
//                    return schedule;
//                },
//                new { ScheduleID = scheduleId },
//                splitOn: "TenantID"
//            );

//            return schedules.FirstOrDefault();
//        }

//        // Create schedule
//        public async Task<int> CreateScheduleAsync(Schedule schedule)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//                INSERT INTO Schedules (TenantID, ScheduleName, Description, TimeZone, IsActive, CreatedDate, ModifiedDate, CreatedBy)
//                VALUES (@TenantID, @ScheduleName, @Description, @TimeZone, @IsActive, GETDATE(), GETDATE(), @CreatedBy);
//                SELECT CAST(SCOPE_IDENTITY() as int);";

//            return await conn.ExecuteScalarAsync<int>(sql, schedule);
//        }

//        // Update schedule
//        public async Task<bool> UpdateScheduleAsync(Schedule schedule)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//                UPDATE Schedules
//                SET ScheduleName = @ScheduleName,
//                    Description = @Description,
//                    TimeZone = @TimeZone,
//                    IsActive = @IsActive,
//                    ModifiedDate = GETDATE(),
//                    ModifiedBy = @ModifiedBy
//                WHERE ScheduleID = @ScheduleID";

//            var rows = await conn.ExecuteAsync(sql, schedule);
//            return rows > 0;
//        }

//        // Delete schedule
//        public async Task<bool> DeleteScheduleAsync(int scheduleId)
//        {
//            using var conn = CreateConnection();

//            var sql = "UPDATE Schedules SET IsActive = 0 WHERE ScheduleID = @ScheduleID";
//            var rows = await conn.ExecuteAsync(sql, new { ScheduleID = scheduleId });
//            return rows > 0;
//        }

//        // Get opening hours
//        public async Task<List<OpeningHours>> GetOpeningHoursAsync(int scheduleId)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//                SELECT *
//                FROM OpeningHours
//                WHERE ScheduleID = @ScheduleID
//                ORDER BY DayOfWeek";

//            var hours = await conn.QueryAsync<OpeningHours>(sql, new { ScheduleID = scheduleId });
//            return hours.ToList();
//        }

//        // Save opening hours
//        // Save opening hours
//        public async Task<bool> SaveOpeningHoursAsync(int scheduleId, List<OpeningHours> hours)
//        {
//            using var conn = CreateConnection();

//            // Delete existing and insert new
//            await conn.ExecuteAsync("DELETE FROM OpeningHours WHERE ScheduleID = @ScheduleID", new { ScheduleID = scheduleId });

//            var sql = @"
//        INSERT INTO OpeningHours (
//            ScheduleID, 
//            DayOfWeek, 
//            Period1_StartTime, 
//            Period1_EndTime, 
//            Period2_StartTime, 
//            Period2_EndTime, 
//            Period3_StartTime, 
//            Period3_EndTime, 
//            Period4_StartTime, 
//            Period4_EndTime, 
//            IsClosed,
//            ClosedMessagePrompt,
//            ClosedMessageAudioFile,
//            RedirectToNumber,
//            Closed1_MessageAudioFile,
//            Closed1_RedirectToNumber,
//            Closed2_MessageAudioFile,
//            Closed2_RedirectToNumber,
//            Closed3_MessageAudioFile,
//            Closed3_RedirectToNumber
//        )
//        VALUES (
//            @ScheduleID, 
//            @DayOfWeek, 
//            @Period1_StartTime, 
//            @Period1_EndTime, 
//            @Period2_StartTime, 
//            @Period2_EndTime, 
//            @Period3_StartTime, 
//            @Period3_EndTime, 
//            @Period4_StartTime, 
//            @Period4_EndTime, 
//            @IsClosed,
//            @ClosedMessagePrompt,
//            @ClosedMessageAudioFile,
//            @RedirectToNumber,
//            @Closed1_MessageAudioFile,
//            @Closed1_RedirectToNumber,
//            @Closed2_MessageAudioFile,
//            @Closed2_RedirectToNumber,
//            @Closed3_MessageAudioFile,
//            @Closed3_RedirectToNumber
//        )";

//            await conn.ExecuteAsync(sql, hours);
//            return true;
//        }


//        public async Task<Tenant?> GetTenantByIdAsync(int tenantId)
//        {
//            var sql = "SELECT * FROM Tenants WHERE TenantID = @TenantID";

//            using var connection = new SqlConnection(_connectionString);
//            return await connection.QueryFirstOrDefaultAsync<Tenant>(sql, new { TenantID = tenantId });
//        }

//        public async Task DeleteRecurringExceptionsAsync(Guid recurrenceGroupId)
//        {
//            var sql = "DELETE FROM ScheduleExceptions WHERE RecurrenceGroupID = @RecurrenceGroupID";

//            using var connection = new SqlConnection(_connectionString);
//            await connection.ExecuteAsync(sql, new { RecurrenceGroupID = recurrenceGroupId });
//        }

//        // Add these methods to the existing ScheduleRepository class

//        /// <summary>
//        /// Get schedules that user has access to based on group membership
//        /// Admins see all schedules
//        /// </summary>
//        //public async Task<List<Schedule>> GetUserAccessibleSchedulesAsync(string username, int? tenantId = null)
//        //{
//        //    using var conn = CreateConnection();

//        //    // This query returns:
//        //    // 1. Schedules from groups the user has access to
//        //    // 2. Schedules not in any group IF user has "Ungrouped" access
//        //    var sql = @"
//        //SELECT DISTINCT s.*, t.*
//        //FROM Schedules s
//        //INNER JOIN Tenants t ON s.TenantID = t.TenantID
//        //LEFT JOIN ScheduleGroupMembers sgm ON s.ScheduleID = sgm.ScheduleID
//        //LEFT JOIN UserGroupAccess uga ON sgm.GroupID = uga.GroupID AND uga.Username = @Username
//        //WHERE s.IsActive = 1
//        //    AND (@TenantID IS NULL OR s.TenantID = @TenantID)
//        //    AND (
//        //        -- User has access to a group containing this schedule
//        //        uga.Username IS NOT NULL
//        //        OR
//        //        -- Schedule is ungrouped AND user has ungrouped access
//        //        (sgm.GroupID IS NULL AND EXISTS (
//        //            SELECT 1 FROM UserGroupAccess 
//        //            WHERE Username = @Username AND GroupID = -1
//        //        ))
//        //    )
//        //ORDER BY s.ScheduleName";

//        //    var schedules = await conn.QueryAsync<Schedule, Tenant, Schedule>(
//        //        sql,
//        //        (schedule, tenant) =>
//        //        {
//        //            schedule.Tenant = tenant;
//        //            return schedule;
//        //        },
//        //        new { Username = username, TenantID = tenantId },
//        //        splitOn: "TenantID"
//        //    );

//        //    return schedules.ToList();
//        //}

//        /// <summary>
//        /// Get schedules that are not in any group
//        /// </summary>
//        public async Task<List<Schedule>> GetUngroupedSchedulesAsync(int? tenantId = null)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//        SELECT s.*, t.*
//        FROM Schedules s
//        INNER JOIN Tenants t ON s.TenantID = t.TenantID
//        WHERE (@TenantID IS NULL OR s.TenantID = @TenantID)
//            AND NOT EXISTS (
//                SELECT 1 FROM ScheduleGroupMembers sgm 
//                WHERE sgm.ScheduleID = s.ScheduleID
//            )
//        ORDER BY s.ScheduleName";

//            var schedules = await conn.QueryAsync<Schedule, Tenant, Schedule>(
//                sql,
//                (schedule, tenant) =>
//                {
//                    schedule.Tenant = tenant;
//                    return schedule;
//                },
//                new { TenantID = tenantId },
//                splitOn: "TenantID"
//            );

//            return schedules.ToList();
//        }

//        /// <summary>
//        /// Get groups user has access to (excluding the virtual Ungrouped group)
//        /// </summary>
//        public async Task<List<ScheduleGroup>> GetUserAccessibleGroupsAsync(string username)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//        SELECT g.*, COUNT(DISTINCT m.ScheduleID) AS ScheduleCount
//        FROM ScheduleGroups g
//        INNER JOIN UserGroupAccess u ON g.GroupID = u.GroupID
//        LEFT JOIN ScheduleGroupMembers m ON g.GroupID = m.GroupID
//        WHERE g.IsActive = 1 AND u.Username = @Username
//        GROUP BY g.GroupID, g.GroupName, g.Description, g.IsActive, g.CreatedDate, g.CreatedBy
//        ORDER BY g.GroupName";

//            var groups = await conn.QueryAsync<ScheduleGroup>(sql, new { Username = username });
//            return groups.ToList();
//        }

//        /// <summary>
//        /// Check if user can access a specific schedule
//        /// </summary>
//        public async Task<bool> CanUserAccessScheduleAsync(string username, int scheduleId)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//        SELECT COUNT(*)
//        FROM Schedules s
//        LEFT JOIN ScheduleGroupMembers sgm ON s.ScheduleID = sgm.ScheduleID
//        LEFT JOIN UserGroupAccess uga ON sgm.GroupID = uga.GroupID
//        WHERE s.ScheduleID = @ScheduleID
//            AND (
//                -- User has access via group
//                uga.Username = @Username
//                OR
//                -- Schedule is ungrouped AND user has ungrouped access
//                (sgm.GroupID IS NULL AND EXISTS (
//                    SELECT 1 FROM UserGroupAccess 
//                    WHERE Username = @Username AND GroupID = -1
//                ))
//            )";

//            var count = await conn.ExecuteScalarAsync<int>(sql, new { ScheduleID = scheduleId, Username = username });
//            return count > 0;
//        }

//        /// <summary>
//        /// Check if user can edit a specific schedule
//        /// </summary>
//        public async Task<bool> CanUserEditScheduleAsync(string username, int scheduleId)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//        SELECT COUNT(*)
//        FROM Schedules s
//        LEFT JOIN ScheduleGroupMembers sgm ON s.ScheduleID = sgm.ScheduleID
//        LEFT JOIN UserGroupAccess uga ON sgm.GroupID = uga.GroupID
//        WHERE s.ScheduleID = @ScheduleID
//            AND (
//                -- User has edit access via group
//                (uga.Username = @Username AND uga.AccessLevel IN ('Edit', 'Admin'))
//                OR
//                -- Schedule is ungrouped AND user has ungrouped edit access
//                (sgm.GroupID IS NULL AND EXISTS (
//                    SELECT 1 FROM UserGroupAccess 
//                    WHERE Username = @Username 
//                        AND GroupID = -1 
//                        AND AccessLevel IN ('Edit', 'Admin')
//                ))
//            )";

//            var count = await conn.ExecuteScalarAsync<int>(sql, new { ScheduleID = scheduleId, Username = username });
//            return count > 0;
//        }






//        //public async Task<bool> SaveOpeningHoursAsync(int scheduleId, List<OpeningHours> hours)
//        //{
//        //    using var conn = CreateConnection();

//        //    // Delete existing and insert new
//        //    await conn.ExecuteAsync("DELETE FROM OpeningHours WHERE ScheduleID = @ScheduleID", new { ScheduleID = scheduleId });

//        //    var sql = @"
//        //        INSERT INTO OpeningHours (ScheduleID, DayOfWeek, Period1_StartTime, Period1_EndTime, Period2_StartTime, Period2_EndTime, IsClosed)
//        //        VALUES (@ScheduleID, @DayOfWeek, @Period1_StartTime, @Period1_EndTime, @Period2_StartTime, @Period2_EndTime, @IsClosed)";

//        //    await conn.ExecuteAsync(sql, hours);
//        //    return true;
//        //}

//        // Get exceptions
//        public async Task<List<ScheduleException>> GetExceptionsAsync(int scheduleId, DateTime? startDate = null, DateTime? endDate = null)
//        {
//            using var conn = CreateConnection();

//            startDate ??= DateTime.Now.AddMonths(-1);
//            endDate ??= DateTime.Now.AddMonths(6);

//            var sql = @"
//        SELECT *
//        FROM ScheduleExceptions
//        WHERE ScheduleID = @ScheduleID
//            AND EndDateTime >= @StartDate
//            AND StartDateTime <= @EndDate
//        ORDER BY StartDateTime";

//            var exceptions = await conn.QueryAsync<ScheduleException>(sql, new
//            {
//                ScheduleID = scheduleId,
//                StartDate = startDate,
//                EndDate = endDate
//            });

//            return exceptions.ToList();
//        }

//        // Get exception by ID
//        public async Task<ScheduleException?> GetExceptionByIdAsync(int exceptionId)
//        {
//            using var conn = CreateConnection();

//            var sql = "SELECT * FROM ScheduleExceptions WHERE ExceptionID = @ExceptionID";
//            return await conn.QueryFirstOrDefaultAsync<ScheduleException>(sql, new { ExceptionID = exceptionId });
//        }

//        // Create exception
//        public async Task<int> CreateExceptionAsync(ScheduleException exception)
//        {
//            using var conn = CreateConnection();
//            var sql = @"
//                INSERT INTO ScheduleExceptions (
//                    ScheduleID, ExceptionName, StartDateTime, EndDateTime, ExceptionType, Status,
//                    ClosedMessagePrompt, ClosedMessageAudioFile, RedirectToNumber, ClearCall, 
//                    IsRecurring, RecurrencePattern, RecurrenceGroupID,
//                    IsActive, CreatedDate, ModifiedDate, CreatedBy
//                )
//                VALUES (
//                    @ScheduleID, @ExceptionName, @StartDateTime, @EndDateTime, @ExceptionType, @Status,
//                    @ClosedMessagePrompt, @ClosedMessageAudioFile, @RedirectToNumber, @ClearCall,
//                    @IsRecurring, @RecurrencePattern, @RecurrenceGroupID,
//                    @IsActive, GETDATE(), GETDATE(), @CreatedBy
//                );
//                SELECT CAST(SCOPE_IDENTITY() as int);";
//            //    var sql = @"
//            //INSERT INTO ScheduleExceptions (
//            //    ScheduleID, ExceptionName, StartDateTime, EndDateTime, ExceptionType, Status,
//            //    ClosedMessagePrompt, ClosedMessageAudioFile, RedirectToNumber, ClearCall, IsRecurring, RecurrencePattern,
//            //    IsActive, CreatedDate, ModifiedDate, CreatedBy
//            //)
//            //VALUES (
//            //    @ScheduleID, @ExceptionName, @StartDateTime, @EndDateTime, @ExceptionType, @Status,
//            //    @ClosedMessagePrompt, @ClosedMessageAudioFile, @RedirectToNumber, @ClearCall, @IsRecurring, @RecurrencePattern,
//            //    @IsActive, GETDATE(), GETDATE(), @CreatedBy
//            //);
//            //SELECT CAST(SCOPE_IDENTITY() as int);";

//            return await conn.ExecuteScalarAsync<int>(sql, exception);
//        }

//        // Update exception
//        public async Task<bool> UpdateExceptionAsync(ScheduleException exception)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//        UPDATE ScheduleExceptions
//        SET ExceptionName = @ExceptionName,
//            StartDateTime = @StartDateTime,
//            EndDateTime = @EndDateTime,
//            ExceptionType = @ExceptionType,
//            Status = @Status,
//            ClosedMessagePrompt = @ClosedMessagePrompt,
//            ClosedMessageAudioFile = @ClosedMessageAudioFile,
//            RedirectToNumber = @RedirectToNumber,
//            ClearCall = @ClearCall,
//            IsRecurring = @IsRecurring,
//            RecurrencePattern = @RecurrencePattern,
//            ModifiedDate = GETDATE(),
//            ModifiedBy = @ModifiedBy
//        WHERE ExceptionID = @ExceptionID";

//            var rows = await conn.ExecuteAsync(sql, exception);
//            return rows > 0;
//        }

//        // Delete entire recurring series
//        public async Task<bool> DeleteRecurringSeriesAsync(Guid recurrenceGroupId)
//        {
//            using var conn = CreateConnection();

//            var sql = "UPDATE ScheduleExceptions SET IsActive = 0 WHERE RecurrenceGroupID = @RecurrenceGroupID";
//            var rows = await conn.ExecuteAsync(sql, new { RecurrenceGroupID = recurrenceGroupId });
//            return rows > 0;
//        }

//        // Get count of exceptions in a series
//        public async Task<int> GetRecurringSeriesCountAsync(Guid recurrenceGroupId)
//        {
//            using var conn = CreateConnection();

//            var sql = "SELECT COUNT(*) FROM ScheduleExceptions WHERE RecurrenceGroupID = @RecurrenceGroupID AND IsActive = 1";
//            return await conn.ExecuteScalarAsync<int>(sql, new { RecurrenceGroupID = recurrenceGroupId });
//        }

//        // Delete exception
//        public async Task<bool> DeleteExceptionAsync(int exceptionId)
//        {
//            using var conn = CreateConnection();

//            var sql = "UPDATE ScheduleExceptions SET IsActive = 0 WHERE ExceptionID = @ExceptionID";
//            var rows = await conn.ExecuteAsync(sql, new { ExceptionID = exceptionId });
//            return rows > 0;
//        }

//        // Get schedule status
//        public async Task<ScheduleStatusResult> GetScheduleStatusAsync(int scheduleId, DateTime? checkDateTime = null)
//        {
//            using var conn = CreateConnection();

//            var result = await conn.QueryFirstOrDefaultAsync<ScheduleStatusResult>(
//                "usp_GetScheduleStatus",
//                new { ScheduleID = scheduleId, CheckDateTime = checkDateTime },
//                commandType: CommandType.StoredProcedure
//            );

//            return result ?? new ScheduleStatusResult();
//        }

//        // Get all tenants
//        public async Task<List<Tenant>> GetAllTenantsAsync()
//        {
//            using var conn = CreateConnection();

//            var sql = "SELECT * FROM Tenants WHERE IsActive = 1 ORDER BY TenantName";
//            var tenants = await conn.QueryAsync<Tenant>(sql);
//            return tenants.ToList();
//        }

//        // Get all groups
//        public async Task<List<ScheduleGroup>> GetAllGroupsAsync()
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//        SELECT g.*, COUNT(m.ScheduleID) AS ScheduleCount
//        FROM ScheduleGroups g
//        LEFT JOIN ScheduleGroupMembers m ON g.GroupID = m.GroupID
//        WHERE g.IsActive = 1
//        GROUP BY g.GroupID, g.GroupName, g.Description, g.IsActive, g.CreatedDate, g.CreatedBy
//        ORDER BY g.GroupName";

//            var groups = await conn.QueryAsync<ScheduleGroup>(sql);
//            return groups.ToList();
//        }

//        // Get group by ID with schedules
//        public async Task<ScheduleGroup?> GetGroupByIdAsync(int groupId)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//        SELECT * FROM ScheduleGroups WHERE GroupID = @GroupID";

//            var group = await conn.QueryFirstOrDefaultAsync<ScheduleGroup>(sql, new { GroupID = groupId });

//            if (group != null)
//            {
//                group.Schedules = (await GetSchedulesInGroupAsync(groupId)).ToList();
//            }

//            return group;
//        }

//        // Create group
//        public async Task<int> CreateGroupAsync(ScheduleGroup group)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//        INSERT INTO ScheduleGroups (GroupName, Description, IsActive, CreatedDate, CreatedBy)
//        VALUES (@GroupName, @Description, @IsActive, GETDATE(), @CreatedBy);
//        SELECT CAST(SCOPE_IDENTITY() as int);";

//            return await conn.ExecuteScalarAsync<int>(sql, group);
//        }

//        // Update group
//        public async Task<bool> UpdateGroupAsync(ScheduleGroup group)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//        UPDATE ScheduleGroups
//        SET GroupName = @GroupName,
//            Description = @Description,
//            IsActive = @IsActive
//        WHERE GroupID = @GroupID";

//            var rows = await conn.ExecuteAsync(sql, group);
//            return rows > 0;
//        }

//        // Delete group
//        public async Task<bool> DeleteGroupAsync(int groupId)
//        {
//            using var conn = CreateConnection();

//            var sql = "UPDATE ScheduleGroups SET IsActive = 0 WHERE GroupID = @GroupID";
//            var rows = await conn.ExecuteAsync(sql, new { GroupID = groupId });
//            return rows > 0;
//        }

//        // Get schedules in group
//        public async Task<List<Schedule>> GetSchedulesInGroupAsync(int groupId)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//        SELECT s.*, t.*
//        FROM Schedules s
//        INNER JOIN Tenants t ON s.TenantID = t.TenantID
//        INNER JOIN ScheduleGroupMembers m ON s.ScheduleID = m.ScheduleID
//        WHERE m.GroupID = @GroupID
//        ORDER BY s.ScheduleName";

//            var schedules = await conn.QueryAsync<Schedule, Tenant, Schedule>(
//                sql,
//                (schedule, tenant) =>
//                {
//                    schedule.Tenant = tenant;
//                    return schedule;
//                },
//                new { GroupID = groupId },
//                splitOn: "TenantID"
//            );

//            return schedules.ToList();
//        }

//        // Add schedule to group
//        public async Task<bool> AddScheduleToGroupAsync(int groupId, int scheduleId, string addedBy)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//        IF NOT EXISTS (SELECT 1 FROM ScheduleGroupMembers WHERE GroupID = @GroupID AND ScheduleID = @ScheduleID)
//        BEGIN
//            INSERT INTO ScheduleGroupMembers (GroupID, ScheduleID, AddedDate, AddedBy)
//            VALUES (@GroupID, @ScheduleID, GETDATE(), @AddedBy);
//        END";

//            await conn.ExecuteAsync(sql, new { GroupID = groupId, ScheduleID = scheduleId, AddedBy = addedBy });
//            return true;
//        }

//        // Remove schedule from group
//        public async Task<bool> RemoveScheduleFromGroupAsync(int groupId, int scheduleId)
//        {
//            using var conn = CreateConnection();

//            var sql = "DELETE FROM ScheduleGroupMembers WHERE GroupID = @GroupID AND ScheduleID = @ScheduleID";
//            var rows = await conn.ExecuteAsync(sql, new { GroupID = groupId, ScheduleID = scheduleId });
//            return rows > 0;
//        }

//        // Get user accessible groups
//        //public async Task<List<ScheduleGroup>> GetUserAccessibleGroupsAsync(string username)
//        //{
//        //    using var conn = CreateConnection();

//        //    var sql = @"
//        //SELECT g.*, COUNT(m.ScheduleID) AS ScheduleCount
//        //FROM ScheduleGroups g
//        //INNER JOIN UserGroupAccess u ON g.GroupID = u.GroupID
//        //LEFT JOIN ScheduleGroupMembers m ON g.GroupID = m.GroupID
//        //WHERE g.IsActive = 1 AND u.Username = @Username
//        //GROUP BY g.GroupID, g.GroupName, g.Description, g.IsActive, g.CreatedDate, g.CreatedBy
//        //ORDER BY g.GroupName";

//        //    var groups = await conn.QueryAsync<ScheduleGroup>(sql, new { Username = username });
//        //    return groups.ToList();
//        //}

//        // Get user accessible schedules
//        // Remove the duplicate GetUserAccessibleSchedulesAsync(string username) method
//        // and keep only this overloaded version that handles both cases:

//        /// <summary>
//        /// Get schedules that user has access to based on group membership
//        /// Admins see all schedules
//        /// </summary>
//        public async Task<List<Schedule>> GetUserAccessibleSchedulesAsync(string username, int? tenantId = null)
//        {
//            using var conn = CreateConnection();

//            // This query returns:
//            // 1. Schedules from groups the user has access to
//            // 2. Schedules not in any group IF user has "Ungrouped" access
//            var sql = @"
//        SELECT DISTINCT s.*, t.TenantName, t.TenantCode, t.IsActive as TenantIsActive
//        FROM Schedules s
//        INNER JOIN Tenants t ON s.TenantID = t.TenantID
//        LEFT JOIN ScheduleGroupMembers sgm ON s.ScheduleID = sgm.ScheduleID
//        LEFT JOIN UserGroupAccess uga ON sgm.GroupID = uga.GroupID AND uga.Username = @Username
//        WHERE (@TenantID IS NULL OR s.TenantID = @TenantID)
//            AND (
//                uga.Username IS NOT NULL
//                OR
//                (sgm.GroupID IS NULL AND EXISTS (
//                    SELECT 1 FROM UserGroupAccess 
//                    WHERE Username = @Username AND GroupID = -1
//                ))
//            )
//        ORDER BY s.ScheduleName";

//            var schedules = await conn.QueryAsync<Schedule, Tenant, Schedule>(
//                sql,
//                (schedule, tenant) =>
//                {
//                    schedule.Tenant = tenant;
//                    return schedule;
//                },
//                new { Username = username, TenantID = tenantId },
//                splitOn: "TenantName"
//            );

//            return schedules.ToList();
//        }

//        // Overload without tenant parameter - calls the main method
//        public async Task<List<Schedule>> GetUserAccessibleSchedulesAsync(string username)
//        {
//            return await GetUserAccessibleSchedulesAsync(username, null);
//        }

//        // Grant user access
//        public async Task<bool> GrantUserAccessAsync(string username, int groupId, string accessLevel, string grantedBy)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//        IF EXISTS (SELECT 1 FROM UserGroupAccess WHERE Username = @Username AND GroupID = @GroupID)
//        BEGIN
//            UPDATE UserGroupAccess 
//            SET AccessLevel = @AccessLevel
//            WHERE Username = @Username AND GroupID = @GroupID;
//        END
//        ELSE
//        BEGIN
//            INSERT INTO UserGroupAccess (Username, GroupID, AccessLevel, GrantedDate, GrantedBy)
//            VALUES (@Username, @GroupID, @AccessLevel, GETDATE(), @GrantedBy);
//        END";

//            await conn.ExecuteAsync(sql, new { Username = username, GroupID = groupId, AccessLevel = accessLevel, GrantedBy = grantedBy });
//            return true;
//        }

//        // Revoke user access
//        public async Task<bool> RevokeUserAccessAsync(string username, int groupId)
//        {
//            using var conn = CreateConnection();

//            var sql = "DELETE FROM UserGroupAccess WHERE Username = @Username AND GroupID = @GroupID";
//            var rows = await conn.ExecuteAsync(sql, new { Username = username, GroupID = groupId });
//            return rows > 0;
//        }

//        // Get user access level
//        public async Task<string?> GetUserAccessLevelAsync(string username, int groupId)
//        {
//            using var conn = CreateConnection();

//            var sql = "SELECT AccessLevel FROM UserGroupAccess WHERE Username = @Username AND GroupID = @GroupID";
//            return await conn.QueryFirstOrDefaultAsync<string>(sql, new { Username = username, GroupID = groupId });
//        }

//        // Get group names for a single schedule
//        public async Task<List<string>> GetScheduleGroupNamesAsync(int scheduleId)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//        SELECT g.GroupName
//        FROM ScheduleGroups g
//        INNER JOIN ScheduleGroupMembers m ON g.GroupID = m.GroupID
//        WHERE m.ScheduleID = @ScheduleID AND g.IsActive = 1
//        ORDER BY g.GroupName";

//            var groupNames = await conn.QueryAsync<string>(sql, new { ScheduleID = scheduleId });
//            return groupNames.ToList();
//        }

//        // Get groups for multiple schedules (more efficient for bulk operations)
//        public async Task<Dictionary<int, List<string>>> GetScheduleGroupNamesBulkAsync(IEnumerable<int> scheduleIds)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//        SELECT m.ScheduleID, g.GroupName
//        FROM ScheduleGroupMembers m
//        INNER JOIN ScheduleGroups g ON m.GroupID = g.GroupID
//        WHERE m.ScheduleID IN @ScheduleIds AND g.IsActive = 1
//        ORDER BY m.ScheduleID, g.GroupName";

//            var results = await conn.QueryAsync<(int ScheduleID, string GroupName)>(
//                sql,
//                new { ScheduleIds = scheduleIds }
//            );

//            // Group by ScheduleID
//            return results
//                .GroupBy(r => r.ScheduleID)
//                .ToDictionary(
//                    g => g.Key,
//                    g => g.Select(x => x.GroupName).ToList()
//                );
//        }

//        // Get status for multiple schedules (more efficient for bulk operations)
//        public async Task<Dictionary<int, string>> GetScheduleStatusesBulkAsync(IEnumerable<int> scheduleIds, DateTime? checkDateTime = null)
//        {
//            using var conn = CreateConnection();

//            var statusDict = new Dictionary<int, string>();
//            var checkTime = checkDateTime ?? DateTime.Now;

//            // Call stored procedure for each schedule
//            // Note: This could be optimized with a bulk stored procedure if needed
//            foreach (var scheduleId in scheduleIds)
//            {
//                try
//                {
//                    var result = await conn.QueryFirstOrDefaultAsync<ScheduleStatusResult>(
//                        "usp_GetScheduleStatus",
//                        new { ScheduleID = scheduleId, CheckDateTime = checkTime },
//                        commandType: CommandType.StoredProcedure
//                    );
//                    statusDict[scheduleId] = result?.Status ?? "Unknown";
//                }
//                catch
//                {
//                    statusDict[scheduleId] = "Error";
//                }
//            }

//            return statusDict;
//        }
//    }
//}


//using Dapper;
//using Microsoft.Data.SqlClient;
//using SchedulerWeb.Models;
//using SchedulerWeb.Models.ViewModels;
//using System.Data;

//namespace SchedulerWeb.Data
//{
//    public class ScheduleRepository : IScheduleRepository
//    {
//        private readonly string _connectionString;

//        public ScheduleRepository(IConfiguration configuration)
//        {
//            _connectionString = configuration.GetConnectionString("DefaultConnection")
//                ?? throw new ArgumentNullException("Connection string not found");
//        }

//        private IDbConnection CreateConnection() => new SqlConnection(_connectionString);

//        // Get all schedules
//        public async Task<IEnumerable<Schedule>> GetAllSchedulesAsync(int? tenantId = null)
//        {
//            var sql = @"
//        SELECT s.*, t.TenantName, t.TenantCode, t.IsActive as TenantIsActive
//        FROM Schedules s
//        INNER JOIN Tenants t ON s.TenantID = t.TenantID
//        WHERE (@TenantID IS NULL OR s.TenantID = @TenantID)
//        ORDER BY t.TenantName, s.ScheduleName";

//            using var connection = new SqlConnection(_connectionString);
//            var schedules = await connection.QueryAsync<Schedule, Tenant, Schedule>(
//                sql,
//                (schedule, tenant) =>
//                {
//                    schedule.Tenant = tenant;
//                    return schedule;
//                },
//                new { TenantID = tenantId },
//                splitOn: "TenantName"
//            );

//            return schedules;
//        }
//        //public async Task<List<Schedule>> GetAllSchedulesAsync(int? tenantId = null)
//        //{
//        //    using var conn = CreateConnection();

//        //    var sql = @"
//        //        SELECT s.*, t.*
//        //        FROM Schedules s
//        //        INNER JOIN Tenants t ON s.TenantID = t.TenantID
//        //        WHERE s.IsActive = 1
//        //            AND (@TenantID IS NULL OR s.TenantID = @TenantID)
//        //        ORDER BY s.ScheduleName";

//        //    var schedules = await conn.QueryAsync<Schedule, Tenant, Schedule>(
//        //        sql,
//        //        (schedule, tenant) =>
//        //        {
//        //            schedule.Tenant = tenant;
//        //            return schedule;
//        //        },
//        //        new { TenantID = tenantId },
//        //        splitOn: "TenantID"
//        //    );

//        //    return schedules.ToList();
//        //}


//        // Add these methods to the existing ScheduleRepository class

//        // Get all user access for a specific group (with user details)
//        public async Task<List<UserGroupAccessItem>> GetGroupUserAccessAsync(int groupId)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//        SELECT 
//            uga.AccessID,
//            uga.Username,
//            uga.GroupID,
//            uga.AccessLevel,
//            uga.GrantedDate,
//            uga.GrantedBy,
//            sg.GroupName,
//            u.DisplayName
//        FROM UserGroupAccess uga
//        INNER JOIN ScheduleGroups sg ON uga.GroupID = sg.GroupID
//        LEFT JOIN Users u ON uga.Username = u.Username
//        WHERE uga.GroupID = @GroupID
//        ORDER BY uga.Username";

//            var result = await conn.QueryAsync<UserGroupAccessItem>(sql, new { GroupID = groupId });
//            return result.ToList();
//        }

//        // Check if user has any access to a group
//        public async Task<bool> HasUserGroupAccessAsync(string username, int groupId)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//        SELECT COUNT(*) 
//        FROM UserGroupAccess 
//        WHERE Username = @Username AND GroupID = @GroupID";

//            var count = await conn.ExecuteScalarAsync<int>(sql, new { Username = username, GroupID = groupId });
//            return count > 0;
//        }

//        // Get user's access level for a group
//        public async Task<string?> GetUserGroupAccessLevelAsync(string username, int groupId)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//        SELECT AccessLevel 
//        FROM UserGroupAccess 
//        WHERE Username = @Username AND GroupID = @GroupID";

//            return await conn.QueryFirstOrDefaultAsync<string>(sql, new { Username = username, GroupID = groupId });
//        }

//        // Get schedule by ID
//        public async Task<Schedule?> GetScheduleByIdAsync(int scheduleId)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//                SELECT s.*, t.*
//                FROM Schedules s
//                INNER JOIN Tenants t ON s.TenantID = t.TenantID
//                WHERE s.ScheduleID = @ScheduleID";

//            var schedules = await conn.QueryAsync<Schedule, Tenant, Schedule>(
//                sql,
//                (schedule, tenant) =>
//                {
//                    schedule.Tenant = tenant;
//                    return schedule;
//                },
//                new { ScheduleID = scheduleId },
//                splitOn: "TenantID"
//            );

//            return schedules.FirstOrDefault();
//        }

//        // Create schedule
//        public async Task<int> CreateScheduleAsync(Schedule schedule)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//                INSERT INTO Schedules (TenantID, ScheduleName, Description, TimeZone, IsActive, CreatedDate, ModifiedDate, CreatedBy)
//                VALUES (@TenantID, @ScheduleName, @Description, @TimeZone, @IsActive, GETDATE(), GETDATE(), @CreatedBy);
//                SELECT CAST(SCOPE_IDENTITY() as int);";

//            return await conn.ExecuteScalarAsync<int>(sql, schedule);
//        }

//        // Update schedule
//        public async Task<bool> UpdateScheduleAsync(Schedule schedule)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//                UPDATE Schedules
//                SET ScheduleName = @ScheduleName,
//                    Description = @Description,
//                    TimeZone = @TimeZone,
//                    IsActive = @IsActive,
//                    ModifiedDate = GETDATE(),
//                    ModifiedBy = @ModifiedBy
//                WHERE ScheduleID = @ScheduleID";

//            var rows = await conn.ExecuteAsync(sql, schedule);
//            return rows > 0;
//        }

//        // Delete schedule
//        public async Task<bool> DeleteScheduleAsync(int scheduleId)
//        {
//            using var conn = CreateConnection();

//            var sql = "UPDATE Schedules SET IsActive = 0 WHERE ScheduleID = @ScheduleID";
//            var rows = await conn.ExecuteAsync(sql, new { ScheduleID = scheduleId });
//            return rows > 0;
//        }

//        // Get opening hours
//        public async Task<List<OpeningHours>> GetOpeningHoursAsync(int scheduleId)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//                SELECT *
//                FROM OpeningHours
//                WHERE ScheduleID = @ScheduleID
//                ORDER BY DayOfWeek";

//            var hours = await conn.QueryAsync<OpeningHours>(sql, new { ScheduleID = scheduleId });
//            return hours.ToList();
//        }

//        // Save opening hours
//        // Save opening hours
//        public async Task<bool> SaveOpeningHoursAsync(int scheduleId, List<OpeningHours> hours)
//        {
//            using var conn = CreateConnection();

//            // Delete existing and insert new
//            await conn.ExecuteAsync("DELETE FROM OpeningHours WHERE ScheduleID = @ScheduleID", new { ScheduleID = scheduleId });

//            var sql = @"
//        INSERT INTO OpeningHours (
//            ScheduleID, 
//            DayOfWeek, 
//            Period1_StartTime, 
//            Period1_EndTime, 
//            Period2_StartTime, 
//            Period2_EndTime, 
//            Period3_StartTime, 
//            Period3_EndTime, 
//            Period4_StartTime, 
//            Period4_EndTime, 
//            IsClosed,
//            ClosedMessagePrompt,
//            ClosedMessageAudioFile,
//            RedirectToNumber,
//            Closed1_MessageAudioFile,
//            Closed1_RedirectToNumber,
//            Closed2_MessageAudioFile,
//            Closed2_RedirectToNumber,
//            Closed3_MessageAudioFile,
//            Closed3_RedirectToNumber
//        )
//        VALUES (
//            @ScheduleID, 
//            @DayOfWeek, 
//            @Period1_StartTime, 
//            @Period1_EndTime, 
//            @Period2_StartTime, 
//            @Period2_EndTime, 
//            @Period3_StartTime, 
//            @Period3_EndTime, 
//            @Period4_StartTime, 
//            @Period4_EndTime, 
//            @IsClosed,
//            @ClosedMessagePrompt,
//            @ClosedMessageAudioFile,
//            @RedirectToNumber,
//            @Closed1_MessageAudioFile,
//            @Closed1_RedirectToNumber,
//            @Closed2_MessageAudioFile,
//            @Closed2_RedirectToNumber,
//            @Closed3_MessageAudioFile,
//            @Closed3_RedirectToNumber
//        )";

//            await conn.ExecuteAsync(sql, hours);
//            return true;
//        }


//        public async Task<Tenant?> GetTenantByIdAsync(int tenantId)
//        {
//            var sql = "SELECT * FROM Tenants WHERE TenantID = @TenantID";

//            using var connection = new SqlConnection(_connectionString);
//            return await connection.QueryFirstOrDefaultAsync<Tenant>(sql, new { TenantID = tenantId });
//        }

//        public async Task DeleteRecurringExceptionsAsync(Guid recurrenceGroupId)
//        {
//            var sql = "DELETE FROM ScheduleExceptions WHERE RecurrenceGroupID = @RecurrenceGroupID";

//            using var connection = new SqlConnection(_connectionString);
//            await connection.ExecuteAsync(sql, new { RecurrenceGroupID = recurrenceGroupId });
//        }

//        // Add these methods to the existing ScheduleRepository class

//        /// <summary>
//        /// Get schedules that user has access to based on group membership
//        /// Admins see all schedules
//        /// </summary>
//        //public async Task<List<Schedule>> GetUserAccessibleSchedulesAsync(string username, int? tenantId = null)
//        //{
//        //    using var conn = CreateConnection();

//        //    // This query returns:
//        //    // 1. Schedules from groups the user has access to
//        //    // 2. Schedules not in any group IF user has "Ungrouped" access
//        //    var sql = @"
//        //SELECT DISTINCT s.*, t.*
//        //FROM Schedules s
//        //INNER JOIN Tenants t ON s.TenantID = t.TenantID
//        //LEFT JOIN ScheduleGroupMembers sgm ON s.ScheduleID = sgm.ScheduleID
//        //LEFT JOIN UserGroupAccess uga ON sgm.GroupID = uga.GroupID AND uga.Username = @Username
//        //WHERE s.IsActive = 1
//        //    AND (@TenantID IS NULL OR s.TenantID = @TenantID)
//        //    AND (
//        //        -- User has access to a group containing this schedule
//        //        uga.Username IS NOT NULL
//        //        OR
//        //        -- Schedule is ungrouped AND user has ungrouped access
//        //        (sgm.GroupID IS NULL AND EXISTS (
//        //            SELECT 1 FROM UserGroupAccess 
//        //            WHERE Username = @Username AND GroupID = -1
//        //        ))
//        //    )
//        //ORDER BY s.ScheduleName";

//        //    var schedules = await conn.QueryAsync<Schedule, Tenant, Schedule>(
//        //        sql,
//        //        (schedule, tenant) =>
//        //        {
//        //            schedule.Tenant = tenant;
//        //            return schedule;
//        //        },
//        //        new { Username = username, TenantID = tenantId },
//        //        splitOn: "TenantID"
//        //    );

//        //    return schedules.ToList();
//        //}

//        /// <summary>
//        /// Get schedules that are not in any group
//        /// </summary>
//        public async Task<List<Schedule>> GetUngroupedSchedulesAsync(int? tenantId = null)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//        SELECT s.*, t.*
//        FROM Schedules s
//        INNER JOIN Tenants t ON s.TenantID = t.TenantID
//        WHERE (@TenantID IS NULL OR s.TenantID = @TenantID)
//            AND NOT EXISTS (
//                SELECT 1 FROM ScheduleGroupMembers sgm 
//                WHERE sgm.ScheduleID = s.ScheduleID
//            )
//        ORDER BY s.ScheduleName";

//            var schedules = await conn.QueryAsync<Schedule, Tenant, Schedule>(
//                sql,
//                (schedule, tenant) =>
//                {
//                    schedule.Tenant = tenant;
//                    return schedule;
//                },
//                new { TenantID = tenantId },
//                splitOn: "TenantID"
//            );

//            return schedules.ToList();
//        }

//        /// <summary>
//        /// Get groups user has access to (excluding the virtual Ungrouped group)
//        /// </summary>
//        public async Task<List<ScheduleGroup>> GetUserAccessibleGroupsAsync(string username)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//        SELECT g.*, COUNT(DISTINCT m.ScheduleID) AS ScheduleCount
//        FROM ScheduleGroups g
//        INNER JOIN UserGroupAccess u ON g.GroupID = u.GroupID
//        LEFT JOIN ScheduleGroupMembers m ON g.GroupID = m.GroupID
//        WHERE g.IsActive = 1 AND u.Username = @Username
//        GROUP BY g.GroupID, g.GroupName, g.Description, g.IsActive, g.CreatedDate, g.CreatedBy
//        ORDER BY g.GroupName";

//            var groups = await conn.QueryAsync<ScheduleGroup>(sql, new { Username = username });
//            return groups.ToList();
//        }

//        /// <summary>
//        /// Check if user can access a specific schedule
//        /// </summary>
//        public async Task<bool> CanUserAccessScheduleAsync(string username, int scheduleId)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//        SELECT COUNT(*)
//        FROM Schedules s
//        LEFT JOIN ScheduleGroupMembers sgm ON s.ScheduleID = sgm.ScheduleID
//        LEFT JOIN UserGroupAccess uga ON sgm.GroupID = uga.GroupID
//        WHERE s.ScheduleID = @ScheduleID
//            AND (
//                -- User has access via group
//                uga.Username = @Username
//                OR
//                -- Schedule is ungrouped AND user has ungrouped access
//                (sgm.GroupID IS NULL AND EXISTS (
//                    SELECT 1 FROM UserGroupAccess 
//                    WHERE Username = @Username AND GroupID = -1
//                ))
//            )";

//            var count = await conn.ExecuteScalarAsync<int>(sql, new { ScheduleID = scheduleId, Username = username });
//            return count > 0;
//        }

//        /// <summary>
//        /// Check if user can edit a specific schedule
//        /// </summary>
//        public async Task<bool> CanUserEditScheduleAsync(string username, int scheduleId)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//        SELECT COUNT(*)
//        FROM Schedules s
//        LEFT JOIN ScheduleGroupMembers sgm ON s.ScheduleID = sgm.ScheduleID
//        LEFT JOIN UserGroupAccess uga ON sgm.GroupID = uga.GroupID
//        WHERE s.ScheduleID = @ScheduleID
//            AND (
//                -- User has edit access via group
//                (uga.Username = @Username AND uga.AccessLevel IN ('Edit', 'Admin'))
//                OR
//                -- Schedule is ungrouped AND user has ungrouped edit access
//                (sgm.GroupID IS NULL AND EXISTS (
//                    SELECT 1 FROM UserGroupAccess 
//                    WHERE Username = @Username 
//                        AND GroupID = -1 
//                        AND AccessLevel IN ('Edit', 'Admin')
//                ))
//            )";

//            var count = await conn.ExecuteScalarAsync<int>(sql, new { ScheduleID = scheduleId, Username = username });
//            return count > 0;
//        }






//        //public async Task<bool> SaveOpeningHoursAsync(int scheduleId, List<OpeningHours> hours)
//        //{
//        //    using var conn = CreateConnection();

//        //    // Delete existing and insert new
//        //    await conn.ExecuteAsync("DELETE FROM OpeningHours WHERE ScheduleID = @ScheduleID", new { ScheduleID = scheduleId });

//        //    var sql = @"
//        //        INSERT INTO OpeningHours (ScheduleID, DayOfWeek, Period1_StartTime, Period1_EndTime, Period2_StartTime, Period2_EndTime, IsClosed)
//        //        VALUES (@ScheduleID, @DayOfWeek, @Period1_StartTime, @Period1_EndTime, @Period2_StartTime, @Period2_EndTime, @IsClosed)";

//        //    await conn.ExecuteAsync(sql, hours);
//        //    return true;
//        //}

//        // Get exceptions
//        public async Task<List<ScheduleException>> GetExceptionsAsync(int scheduleId, DateTime? startDate = null, DateTime? endDate = null)
//        {
//            using var conn = CreateConnection();

//            startDate ??= DateTime.Now.AddMonths(-1);
//            endDate ??= DateTime.Now.AddMonths(6);

//            var sql = @"
//        SELECT *
//        FROM ScheduleExceptions
//        WHERE ScheduleID = @ScheduleID
//            AND EndDateTime >= @StartDate
//            AND StartDateTime <= @EndDate
//        ORDER BY StartDateTime";

//            var exceptions = await conn.QueryAsync<ScheduleException>(sql, new
//            {
//                ScheduleID = scheduleId,
//                StartDate = startDate,
//                EndDate = endDate
//            });

//            return exceptions.ToList();
//        }

//        // Get exception by ID
//        public async Task<ScheduleException?> GetExceptionByIdAsync(int exceptionId)
//        {
//            using var conn = CreateConnection();

//            var sql = "SELECT * FROM ScheduleExceptions WHERE ExceptionID = @ExceptionID";
//            return await conn.QueryFirstOrDefaultAsync<ScheduleException>(sql, new { ExceptionID = exceptionId });
//        }

//        // Create exception
//        public async Task<int> CreateExceptionAsync(ScheduleException exception)
//        {
//            using var conn = CreateConnection();
//            var sql = @"
//                INSERT INTO ScheduleExceptions (
//                    ScheduleID, ExceptionName, StartDateTime, EndDateTime, ExceptionType, Status,
//                    ClosedMessagePrompt, ClosedMessageAudioFile, RedirectToNumber, ClearCall, 
//                    IsRecurring, RecurrencePattern, RecurrenceGroupID,
//                    IsActive, CreatedDate, ModifiedDate, CreatedBy
//                )
//                VALUES (
//                    @ScheduleID, @ExceptionName, @StartDateTime, @EndDateTime, @ExceptionType, @Status,
//                    @ClosedMessagePrompt, @ClosedMessageAudioFile, @RedirectToNumber, @ClearCall,
//                    @IsRecurring, @RecurrencePattern, @RecurrenceGroupID,
//                    @IsActive, GETDATE(), GETDATE(), @CreatedBy
//                );
//                SELECT CAST(SCOPE_IDENTITY() as int);";
//            //    var sql = @"
//            //INSERT INTO ScheduleExceptions (
//            //    ScheduleID, ExceptionName, StartDateTime, EndDateTime, ExceptionType, Status,
//            //    ClosedMessagePrompt, ClosedMessageAudioFile, RedirectToNumber, ClearCall, IsRecurring, RecurrencePattern,
//            //    IsActive, CreatedDate, ModifiedDate, CreatedBy
//            //)
//            //VALUES (
//            //    @ScheduleID, @ExceptionName, @StartDateTime, @EndDateTime, @ExceptionType, @Status,
//            //    @ClosedMessagePrompt, @ClosedMessageAudioFile, @RedirectToNumber, @ClearCall, @IsRecurring, @RecurrencePattern,
//            //    @IsActive, GETDATE(), GETDATE(), @CreatedBy
//            //);
//            //SELECT CAST(SCOPE_IDENTITY() as int);";

//            return await conn.ExecuteScalarAsync<int>(sql, exception);
//        }

//        // Update exception
//        public async Task<bool> UpdateExceptionAsync(ScheduleException exception)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//        UPDATE ScheduleExceptions
//        SET ExceptionName = @ExceptionName,
//            StartDateTime = @StartDateTime,
//            EndDateTime = @EndDateTime,
//            ExceptionType = @ExceptionType,
//            Status = @Status,
//            ClosedMessagePrompt = @ClosedMessagePrompt,
//            ClosedMessageAudioFile = @ClosedMessageAudioFile,
//            RedirectToNumber = @RedirectToNumber,
//            ClearCall = @ClearCall,
//            IsRecurring = @IsRecurring,
//            RecurrencePattern = @RecurrencePattern,
//            ModifiedDate = GETDATE(),
//            ModifiedBy = @ModifiedBy
//        WHERE ExceptionID = @ExceptionID";

//            var rows = await conn.ExecuteAsync(sql, exception);
//            return rows > 0;
//        }

//        // Delete entire recurring series
//        public async Task<bool> DeleteRecurringSeriesAsync(Guid recurrenceGroupId)
//        {
//            using var conn = CreateConnection();

//            var sql = "UPDATE ScheduleExceptions SET IsActive = 0 WHERE RecurrenceGroupID = @RecurrenceGroupID";
//            var rows = await conn.ExecuteAsync(sql, new { RecurrenceGroupID = recurrenceGroupId });
//            return rows > 0;
//        }

//        // Get count of exceptions in a series
//        public async Task<int> GetRecurringSeriesCountAsync(Guid recurrenceGroupId)
//        {
//            using var conn = CreateConnection();

//            var sql = "SELECT COUNT(*) FROM ScheduleExceptions WHERE RecurrenceGroupID = @RecurrenceGroupID AND IsActive = 1";
//            return await conn.ExecuteScalarAsync<int>(sql, new { RecurrenceGroupID = recurrenceGroupId });
//        }

//        // Delete exception
//        public async Task<bool> DeleteExceptionAsync(int exceptionId)
//        {
//            using var conn = CreateConnection();

//            var sql = "UPDATE ScheduleExceptions SET IsActive = 0 WHERE ExceptionID = @ExceptionID";
//            var rows = await conn.ExecuteAsync(sql, new { ExceptionID = exceptionId });
//            return rows > 0;
//        }

//        // Get schedule status
//        public async Task<ScheduleStatusResult> GetScheduleStatusAsync(int scheduleId, DateTime? checkDateTime = null)
//        {
//            using var conn = CreateConnection();

//            var result = await conn.QueryFirstOrDefaultAsync<ScheduleStatusResult>(
//                "usp_GetScheduleStatus",
//                new { ScheduleID = scheduleId, CheckDateTime = checkDateTime },
//                commandType: CommandType.StoredProcedure
//            );

//            return result ?? new ScheduleStatusResult();
//        }

//        // Get all tenants
//        public async Task<List<Tenant>> GetAllTenantsAsync()
//        {
//            using var conn = CreateConnection();

//            var sql = "SELECT * FROM Tenants WHERE IsActive = 1 ORDER BY TenantName";
//            var tenants = await conn.QueryAsync<Tenant>(sql);
//            return tenants.ToList();
//        }

//        // Get all groups
//        public async Task<List<ScheduleGroup>> GetAllGroupsAsync()
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//        SELECT g.*, COUNT(m.ScheduleID) AS ScheduleCount
//        FROM ScheduleGroups g
//        LEFT JOIN ScheduleGroupMembers m ON g.GroupID = m.GroupID
//        WHERE g.IsActive = 1
//        GROUP BY g.GroupID, g.GroupName, g.Description, g.IsActive, g.CreatedDate, g.CreatedBy
//        ORDER BY g.GroupName";

//            var groups = await conn.QueryAsync<ScheduleGroup>(sql);
//            return groups.ToList();
//        }

//        // Get group by ID with schedules
//        public async Task<ScheduleGroup?> GetGroupByIdAsync(int groupId)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//        SELECT * FROM ScheduleGroups WHERE GroupID = @GroupID";

//            var group = await conn.QueryFirstOrDefaultAsync<ScheduleGroup>(sql, new { GroupID = groupId });

//            if (group != null)
//            {
//                group.Schedules = (await GetSchedulesInGroupAsync(groupId)).ToList();
//            }

//            return group;
//        }

//        // Create group
//        public async Task<int> CreateGroupAsync(ScheduleGroup group)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//        INSERT INTO ScheduleGroups (GroupName, Description, IsActive, CreatedDate, CreatedBy)
//        VALUES (@GroupName, @Description, @IsActive, GETDATE(), @CreatedBy);
//        SELECT CAST(SCOPE_IDENTITY() as int);";

//            return await conn.ExecuteScalarAsync<int>(sql, group);
//        }

//        // Update group
//        public async Task<bool> UpdateGroupAsync(ScheduleGroup group)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//        UPDATE ScheduleGroups
//        SET GroupName = @GroupName,
//            Description = @Description,
//            IsActive = @IsActive
//        WHERE GroupID = @GroupID";

//            var rows = await conn.ExecuteAsync(sql, group);
//            return rows > 0;
//        }

//        // Delete group
//        public async Task<bool> DeleteGroupAsync(int groupId)
//        {
//            using var conn = CreateConnection();

//            var sql = "UPDATE ScheduleGroups SET IsActive = 0 WHERE GroupID = @GroupID";
//            var rows = await conn.ExecuteAsync(sql, new { GroupID = groupId });
//            return rows > 0;
//        }

//        // Get schedules in group
//        public async Task<List<Schedule>> GetSchedulesInGroupAsync(int groupId)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//        SELECT s.*, t.*
//        FROM Schedules s
//        INNER JOIN Tenants t ON s.TenantID = t.TenantID
//        INNER JOIN ScheduleGroupMembers m ON s.ScheduleID = m.ScheduleID
//        WHERE m.GroupID = @GroupID
//        ORDER BY s.ScheduleName";

//            var schedules = await conn.QueryAsync<Schedule, Tenant, Schedule>(
//                sql,
//                (schedule, tenant) =>
//                {
//                    schedule.Tenant = tenant;
//                    return schedule;
//                },
//                new { GroupID = groupId },
//                splitOn: "TenantID"
//            );

//            return schedules.ToList();
//        }

//        // Add schedule to group
//        public async Task<bool> AddScheduleToGroupAsync(int groupId, int scheduleId, string addedBy)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//        IF NOT EXISTS (SELECT 1 FROM ScheduleGroupMembers WHERE GroupID = @GroupID AND ScheduleID = @ScheduleID)
//        BEGIN
//            INSERT INTO ScheduleGroupMembers (GroupID, ScheduleID, AddedDate, AddedBy)
//            VALUES (@GroupID, @ScheduleID, GETDATE(), @AddedBy);
//        END";

//            await conn.ExecuteAsync(sql, new { GroupID = groupId, ScheduleID = scheduleId, AddedBy = addedBy });
//            return true;
//        }

//        // Remove schedule from group
//        public async Task<bool> RemoveScheduleFromGroupAsync(int groupId, int scheduleId)
//        {
//            using var conn = CreateConnection();

//            var sql = "DELETE FROM ScheduleGroupMembers WHERE GroupID = @GroupID AND ScheduleID = @ScheduleID";
//            var rows = await conn.ExecuteAsync(sql, new { GroupID = groupId, ScheduleID = scheduleId });
//            return rows > 0;
//        }

//        // Get user accessible groups
//        //public async Task<List<ScheduleGroup>> GetUserAccessibleGroupsAsync(string username)
//        //{
//        //    using var conn = CreateConnection();

//        //    var sql = @"
//        //SELECT g.*, COUNT(m.ScheduleID) AS ScheduleCount
//        //FROM ScheduleGroups g
//        //INNER JOIN UserGroupAccess u ON g.GroupID = u.GroupID
//        //LEFT JOIN ScheduleGroupMembers m ON g.GroupID = m.GroupID
//        //WHERE g.IsActive = 1 AND u.Username = @Username
//        //GROUP BY g.GroupID, g.GroupName, g.Description, g.IsActive, g.CreatedDate, g.CreatedBy
//        //ORDER BY g.GroupName";

//        //    var groups = await conn.QueryAsync<ScheduleGroup>(sql, new { Username = username });
//        //    return groups.ToList();
//        //}

//        // Get user accessible schedules
//        // Remove the duplicate GetUserAccessibleSchedulesAsync(string username) method
//        // and keep only this overloaded version that handles both cases:

//        /// <summary>
//        /// Get schedules that user has access to based on group membership
//        /// Admins see all schedules
//        /// </summary>
//        public async Task<List<Schedule>> GetUserAccessibleSchedulesAsync(string username, int? tenantId = null)
//        {
//            using var conn = CreateConnection();

//            // This query returns:
//            // 1. Schedules from groups the user has access to
//            // 2. Schedules not in any group IF user has "Ungrouped" access
//            var sql = @"
//        SELECT DISTINCT s.*, t.TenantName, t.TenantCode, t.IsActive as TenantIsActive
//        FROM Schedules s
//        INNER JOIN Tenants t ON s.TenantID = t.TenantID
//        LEFT JOIN ScheduleGroupMembers sgm ON s.ScheduleID = sgm.ScheduleID
//        LEFT JOIN UserGroupAccess uga ON sgm.GroupID = uga.GroupID AND uga.Username = @Username
//        WHERE (@TenantID IS NULL OR s.TenantID = @TenantID)
//            AND (
//                uga.Username IS NOT NULL
//                OR
//                (sgm.GroupID IS NULL AND EXISTS (
//                    SELECT 1 FROM UserGroupAccess 
//                    WHERE Username = @Username AND GroupID = -1
//                ))
//            )
//        ORDER BY s.ScheduleName";

//            var schedules = await conn.QueryAsync<Schedule, Tenant, Schedule>(
//                sql,
//                (schedule, tenant) =>
//                {
//                    schedule.Tenant = tenant;
//                    return schedule;
//                },
//                new { Username = username, TenantID = tenantId },
//                splitOn: "TenantName"
//            );

//            return schedules.ToList();
//        }

//        // Overload without tenant parameter - calls the main method
//        public async Task<List<Schedule>> GetUserAccessibleSchedulesAsync(string username)
//        {
//            return await GetUserAccessibleSchedulesAsync(username, null);
//        }

//        // Grant user access
//        public async Task<bool> GrantUserAccessAsync(string username, int groupId, string accessLevel, string grantedBy)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//        IF EXISTS (SELECT 1 FROM UserGroupAccess WHERE Username = @Username AND GroupID = @GroupID)
//        BEGIN
//            UPDATE UserGroupAccess 
//            SET AccessLevel = @AccessLevel
//            WHERE Username = @Username AND GroupID = @GroupID;
//        END
//        ELSE
//        BEGIN
//            INSERT INTO UserGroupAccess (Username, GroupID, AccessLevel, GrantedDate, GrantedBy)
//            VALUES (@Username, @GroupID, @AccessLevel, GETDATE(), @GrantedBy);
//        END";

//            await conn.ExecuteAsync(sql, new { Username = username, GroupID = groupId, AccessLevel = accessLevel, GrantedBy = grantedBy });
//            return true;
//        }

//        // Revoke user access
//        public async Task<bool> RevokeUserAccessAsync(string username, int groupId)
//        {
//            using var conn = CreateConnection();

//            var sql = "DELETE FROM UserGroupAccess WHERE Username = @Username AND GroupID = @GroupID";
//            var rows = await conn.ExecuteAsync(sql, new { Username = username, GroupID = groupId });
//            return rows > 0;
//        }

//        // Get user access level
//        public async Task<string?> GetUserAccessLevelAsync(string username, int groupId)
//        {
//            using var conn = CreateConnection();

//            var sql = "SELECT AccessLevel FROM UserGroupAccess WHERE Username = @Username AND GroupID = @GroupID";
//            return await conn.QueryFirstOrDefaultAsync<string>(sql, new { Username = username, GroupID = groupId });
//        }
//    }
//}



//using Dapper;
//using Microsoft.Data.SqlClient;
//using SchedulerWeb.Models;
//using SchedulerWeb.Models.ViewModels;
//using System.Data;

//namespace SchedulerWeb.Data
//{
//    public class ScheduleRepository : IScheduleRepository
//    {
//        private readonly string _connectionString;

//        public ScheduleRepository(IConfiguration configuration)
//        {
//            _connectionString = configuration.GetConnectionString("DefaultConnection")
//                ?? throw new ArgumentNullException("Connection string not found");
//        }

//        private IDbConnection CreateConnection() => new SqlConnection(_connectionString);

//        // Get all schedules
//        public async Task<IEnumerable<Schedule>> GetAllSchedulesAsync(int? tenantId = null)
//        {
//            var sql = @"
//        SELECT s.*, t.TenantName, t.TenantCode, t.IsActive as TenantIsActive
//        FROM Schedules s
//        INNER JOIN Tenants t ON s.TenantID = t.TenantID
//        WHERE (@TenantID IS NULL OR s.TenantID = @TenantID)
//            AND s.IsActive = 1
//        ORDER BY t.TenantName, s.ScheduleName";

//            using var connection = new SqlConnection(_connectionString);
//            var schedules = await connection.QueryAsync<Schedule, Tenant, Schedule>(
//                sql,
//                (schedule, tenant) =>
//                {
//                    schedule.Tenant = tenant;
//                    return schedule;
//                },
//                new { TenantID = tenantId },
//                splitOn: "TenantName"
//            );

//            return schedules;
//        }
//        //public async Task<List<Schedule>> GetAllSchedulesAsync(int? tenantId = null)
//        //{
//        //    using var conn = CreateConnection();

//        //    var sql = @"
//        //        SELECT s.*, t.*
//        //        FROM Schedules s
//        //        INNER JOIN Tenants t ON s.TenantID = t.TenantID
//        //        WHERE s.IsActive = 1
//        //            AND (@TenantID IS NULL OR s.TenantID = @TenantID)
//        //        ORDER BY s.ScheduleName";

//        //    var schedules = await conn.QueryAsync<Schedule, Tenant, Schedule>(
//        //        sql,
//        //        (schedule, tenant) =>
//        //        {
//        //            schedule.Tenant = tenant;
//        //            return schedule;
//        //        },
//        //        new { TenantID = tenantId },
//        //        splitOn: "TenantID"
//        //    );

//        //    return schedules.ToList();
//        //}


//        // Add these methods to the existing ScheduleRepository class

//        // Get all user access for a specific group (with user details)
//        public async Task<List<UserGroupAccessItem>> GetGroupUserAccessAsync(int groupId)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//        SELECT 
//            uga.AccessID,
//            uga.Username,
//            uga.GroupID,
//            uga.AccessLevel,
//            uga.GrantedDate,
//            uga.GrantedBy,
//            sg.GroupName,
//            u.DisplayName
//        FROM UserGroupAccess uga
//        INNER JOIN ScheduleGroups sg ON uga.GroupID = sg.GroupID
//        LEFT JOIN Users u ON uga.Username = u.Username
//        WHERE uga.GroupID = @GroupID
//        ORDER BY uga.Username";

//            var result = await conn.QueryAsync<UserGroupAccessItem>(sql, new { GroupID = groupId });
//            return result.ToList();
//        }

//        // Check if user has any access to a group
//        public async Task<bool> HasUserGroupAccessAsync(string username, int groupId)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//        SELECT COUNT(*) 
//        FROM UserGroupAccess 
//        WHERE Username = @Username AND GroupID = @GroupID";

//            var count = await conn.ExecuteScalarAsync<int>(sql, new { Username = username, GroupID = groupId });
//            return count > 0;
//        }

//        // Get user's access level for a group
//        public async Task<string?> GetUserGroupAccessLevelAsync(string username, int groupId)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//        SELECT AccessLevel 
//        FROM UserGroupAccess 
//        WHERE Username = @Username AND GroupID = @GroupID";

//            return await conn.QueryFirstOrDefaultAsync<string>(sql, new { Username = username, GroupID = groupId });
//        }

//        // Get schedule by ID
//        public async Task<Schedule?> GetScheduleByIdAsync(int scheduleId)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//                SELECT s.*, t.*
//                FROM Schedules s
//                INNER JOIN Tenants t ON s.TenantID = t.TenantID
//                WHERE s.ScheduleID = @ScheduleID";

//            var schedules = await conn.QueryAsync<Schedule, Tenant, Schedule>(
//                sql,
//                (schedule, tenant) =>
//                {
//                    schedule.Tenant = tenant;
//                    return schedule;
//                },
//                new { ScheduleID = scheduleId },
//                splitOn: "TenantID"
//            );

//            return schedules.FirstOrDefault();
//        }

//        // Create schedule
//        public async Task<int> CreateScheduleAsync(Schedule schedule)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//                INSERT INTO Schedules (TenantID, ScheduleName, Description, TimeZone, IsActive, CreatedDate, ModifiedDate, CreatedBy)
//                VALUES (@TenantID, @ScheduleName, @Description, @TimeZone, @IsActive, GETDATE(), GETDATE(), @CreatedBy);
//                SELECT CAST(SCOPE_IDENTITY() as int);";

//            return await conn.ExecuteScalarAsync<int>(sql, schedule);
//        }

//        // Update schedule
//        public async Task<bool> UpdateScheduleAsync(Schedule schedule)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//                UPDATE Schedules
//                SET ScheduleName = @ScheduleName,
//                    Description = @Description,
//                    TimeZone = @TimeZone,
//                    IsActive = @IsActive,
//                    ModifiedDate = GETDATE(),
//                    ModifiedBy = @ModifiedBy
//                WHERE ScheduleID = @ScheduleID";

//            var rows = await conn.ExecuteAsync(sql, schedule);
//            return rows > 0;
//        }

//        // Delete schedule
//        public async Task<bool> DeleteScheduleAsync(int scheduleId)
//        {
//            using var conn = CreateConnection();

//            var sql = "UPDATE Schedules SET IsActive = 0 WHERE ScheduleID = @ScheduleID";
//            var rows = await conn.ExecuteAsync(sql, new { ScheduleID = scheduleId });
//            return rows > 0;
//        }

//        // Get opening hours
//        public async Task<List<OpeningHours>> GetOpeningHoursAsync(int scheduleId)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//                SELECT *
//                FROM OpeningHours
//                WHERE ScheduleID = @ScheduleID
//                ORDER BY DayOfWeek";

//            var hours = await conn.QueryAsync<OpeningHours>(sql, new { ScheduleID = scheduleId });
//            return hours.ToList();
//        }

//        // Save opening hours
//        // Save opening hours
//        public async Task<bool> SaveOpeningHoursAsync(int scheduleId, List<OpeningHours> hours)
//        {
//            using var conn = CreateConnection();

//            // Delete existing and insert new
//            await conn.ExecuteAsync("DELETE FROM OpeningHours WHERE ScheduleID = @ScheduleID", new { ScheduleID = scheduleId });

//            var sql = @"
//        INSERT INTO OpeningHours (
//            ScheduleID, 
//            DayOfWeek, 
//            Period1_StartTime, 
//            Period1_EndTime, 
//            Period2_StartTime, 
//            Period2_EndTime, 
//            Period3_StartTime, 
//            Period3_EndTime, 
//            Period4_StartTime, 
//            Period4_EndTime, 
//            IsClosed,
//            ClosedMessagePrompt,
//            ClosedMessageAudioFile,
//            RedirectToNumber,
//            Closed1_MessageAudioFile,
//            Closed1_RedirectToNumber,
//            Closed2_MessageAudioFile,
//            Closed2_RedirectToNumber,
//            Closed3_MessageAudioFile,
//            Closed3_RedirectToNumber
//        )
//        VALUES (
//            @ScheduleID, 
//            @DayOfWeek, 
//            @Period1_StartTime, 
//            @Period1_EndTime, 
//            @Period2_StartTime, 
//            @Period2_EndTime, 
//            @Period3_StartTime, 
//            @Period3_EndTime, 
//            @Period4_StartTime, 
//            @Period4_EndTime, 
//            @IsClosed,
//            @ClosedMessagePrompt,
//            @ClosedMessageAudioFile,
//            @RedirectToNumber,
//            @Closed1_MessageAudioFile,
//            @Closed1_RedirectToNumber,
//            @Closed2_MessageAudioFile,
//            @Closed2_RedirectToNumber,
//            @Closed3_MessageAudioFile,
//            @Closed3_RedirectToNumber
//        )";

//            await conn.ExecuteAsync(sql, hours);
//            return true;
//        }


//        public async Task<Tenant?> GetTenantByIdAsync(int tenantId)
//        {
//            var sql = "SELECT * FROM Tenants WHERE TenantID = @TenantID";

//            using var connection = new SqlConnection(_connectionString);
//            return await connection.QueryFirstOrDefaultAsync<Tenant>(sql, new { TenantID = tenantId });
//        }

//        public async Task DeleteRecurringExceptionsAsync(Guid recurrenceGroupId)
//        {
//            var sql = "DELETE FROM ScheduleExceptions WHERE RecurrenceGroupID = @RecurrenceGroupID";

//            using var connection = new SqlConnection(_connectionString);
//            await connection.ExecuteAsync(sql, new { RecurrenceGroupID = recurrenceGroupId });
//        }

//        // Add these methods to the existing ScheduleRepository class

//        /// <summary>
//        /// Get schedules that user has access to based on group membership
//        /// Admins see all schedules
//        /// </summary>
//        //public async Task<List<Schedule>> GetUserAccessibleSchedulesAsync(string username, int? tenantId = null)
//        //{
//        //    using var conn = CreateConnection();

//        //    // This query returns:
//        //    // 1. Schedules from groups the user has access to
//        //    // 2. Schedules not in any group IF user has "Ungrouped" access
//        //    var sql = @"
//        //SELECT DISTINCT s.*, t.*
//        //FROM Schedules s
//        //INNER JOIN Tenants t ON s.TenantID = t.TenantID
//        //LEFT JOIN ScheduleGroupMembers sgm ON s.ScheduleID = sgm.ScheduleID
//        //LEFT JOIN UserGroupAccess uga ON sgm.GroupID = uga.GroupID AND uga.Username = @Username
//        //WHERE s.IsActive = 1
//        //    AND (@TenantID IS NULL OR s.TenantID = @TenantID)
//        //    AND (
//        //        -- User has access to a group containing this schedule
//        //        uga.Username IS NOT NULL
//        //        OR
//        //        -- Schedule is ungrouped AND user has ungrouped access
//        //        (sgm.GroupID IS NULL AND EXISTS (
//        //            SELECT 1 FROM UserGroupAccess 
//        //            WHERE Username = @Username AND GroupID = -1
//        //        ))
//        //    )
//        //ORDER BY s.ScheduleName";

//        //    var schedules = await conn.QueryAsync<Schedule, Tenant, Schedule>(
//        //        sql,
//        //        (schedule, tenant) =>
//        //        {
//        //            schedule.Tenant = tenant;
//        //            return schedule;
//        //        },
//        //        new { Username = username, TenantID = tenantId },
//        //        splitOn: "TenantID"
//        //    );

//        //    return schedules.ToList();
//        //}

//        /// <summary>
//        /// Get schedules that are not in any group
//        /// </summary>
//        public async Task<List<Schedule>> GetUngroupedSchedulesAsync(int? tenantId = null)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//        SELECT s.*, t.*
//        FROM Schedules s
//        INNER JOIN Tenants t ON s.TenantID = t.TenantID
//        WHERE (@TenantID IS NULL OR s.TenantID = @TenantID)
//            AND s.IsActive = 1
//            AND NOT EXISTS (
//                SELECT 1 FROM ScheduleGroupMembers sgm 
//                WHERE sgm.ScheduleID = s.ScheduleID
//            )
//        ORDER BY s.ScheduleName";

//            var schedules = await conn.QueryAsync<Schedule, Tenant, Schedule>(
//                sql,
//                (schedule, tenant) =>
//                {
//                    schedule.Tenant = tenant;
//                    return schedule;
//                },
//                new { TenantID = tenantId },
//                splitOn: "TenantID"
//            );

//            return schedules.ToList();
//        }

//        /// <summary>
//        /// Get groups user has access to (excluding the virtual Ungrouped group)
//        /// </summary>
//        public async Task<List<ScheduleGroup>> GetUserAccessibleGroupsAsync(string username)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//        SELECT g.*, COUNT(DISTINCT CASE WHEN s.IsActive = 1 THEN m.ScheduleID END) AS ScheduleCount
//        FROM ScheduleGroups g
//        INNER JOIN UserGroupAccess u ON g.GroupID = u.GroupID
//        LEFT JOIN ScheduleGroupMembers m ON g.GroupID = m.GroupID
//        LEFT JOIN Schedules s ON m.ScheduleID = s.ScheduleID
//        WHERE g.IsActive = 1 AND u.Username = @Username
//        GROUP BY g.GroupID, g.GroupName, g.Description, g.IsActive, g.CreatedDate, g.CreatedBy
//        ORDER BY g.GroupName";

//            var groups = await conn.QueryAsync<ScheduleGroup>(sql, new { Username = username });
//            return groups.ToList();
//        }

//        /// <summary>
//        /// Check if user can access a specific schedule
//        /// </summary>
//        public async Task<bool> CanUserAccessScheduleAsync(string username, int scheduleId)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//        SELECT COUNT(*)
//        FROM Schedules s
//        LEFT JOIN ScheduleGroupMembers sgm ON s.ScheduleID = sgm.ScheduleID
//        LEFT JOIN UserGroupAccess uga ON sgm.GroupID = uga.GroupID
//        WHERE s.ScheduleID = @ScheduleID
//            AND s.IsActive = 1
//            AND (
//                -- User has access via group
//                uga.Username = @Username
//                OR
//                -- Schedule is ungrouped AND user has ungrouped access
//                (sgm.GroupID IS NULL AND EXISTS (
//                    SELECT 1 FROM UserGroupAccess 
//                    WHERE Username = @Username AND GroupID = -1
//                ))
//            )";

//            var count = await conn.ExecuteScalarAsync<int>(sql, new { ScheduleID = scheduleId, Username = username });
//            return count > 0;
//        }

//        /// <summary>
//        /// Check if user can edit a specific schedule
//        /// </summary>
//        public async Task<bool> CanUserEditScheduleAsync(string username, int scheduleId)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//        SELECT COUNT(*)
//        FROM Schedules s
//        LEFT JOIN ScheduleGroupMembers sgm ON s.ScheduleID = sgm.ScheduleID
//        LEFT JOIN UserGroupAccess uga ON sgm.GroupID = uga.GroupID
//        WHERE s.ScheduleID = @ScheduleID
//            AND s.IsActive = 1
//            AND (
//                -- User has edit access via group
//                (uga.Username = @Username AND uga.AccessLevel IN ('Edit', 'Admin'))
//                OR
//                -- Schedule is ungrouped AND user has ungrouped edit access
//                (sgm.GroupID IS NULL AND EXISTS (
//                    SELECT 1 FROM UserGroupAccess 
//                    WHERE Username = @Username 
//                        AND GroupID = -1 
//                        AND AccessLevel IN ('Edit', 'Admin')
//                ))
//            )";

//            var count = await conn.ExecuteScalarAsync<int>(sql, new { ScheduleID = scheduleId, Username = username });
//            return count > 0;
//        }






//        //public async Task<bool> SaveOpeningHoursAsync(int scheduleId, List<OpeningHours> hours)
//        //{
//        //    using var conn = CreateConnection();

//        //    // Delete existing and insert new
//        //    await conn.ExecuteAsync("DELETE FROM OpeningHours WHERE ScheduleID = @ScheduleID", new { ScheduleID = scheduleId });

//        //    var sql = @"
//        //        INSERT INTO OpeningHours (ScheduleID, DayOfWeek, Period1_StartTime, Period1_EndTime, Period2_StartTime, Period2_EndTime, IsClosed)
//        //        VALUES (@ScheduleID, @DayOfWeek, @Period1_StartTime, @Period1_EndTime, @Period2_StartTime, @Period2_EndTime, @IsClosed)";

//        //    await conn.ExecuteAsync(sql, hours);
//        //    return true;
//        //}

//        // Get exceptions
//        public async Task<List<ScheduleException>> GetExceptionsAsync(int scheduleId, DateTime? startDate = null, DateTime? endDate = null)
//        {
//            using var conn = CreateConnection();

//            startDate ??= DateTime.Now.AddMonths(-1);
//            endDate ??= DateTime.Now.AddMonths(6);

//            var sql = @"
//        SELECT *
//        FROM ScheduleExceptions
//        WHERE ScheduleID = @ScheduleID
//            AND EndDateTime >= @StartDate
//            AND StartDateTime <= @EndDate
//        ORDER BY StartDateTime";

//            var exceptions = await conn.QueryAsync<ScheduleException>(sql, new
//            {
//                ScheduleID = scheduleId,
//                StartDate = startDate,
//                EndDate = endDate
//            });

//            return exceptions.ToList();
//        }

//        // Get exception by ID
//        public async Task<ScheduleException?> GetExceptionByIdAsync(int exceptionId)
//        {
//            using var conn = CreateConnection();

//            var sql = "SELECT * FROM ScheduleExceptions WHERE ExceptionID = @ExceptionID";
//            return await conn.QueryFirstOrDefaultAsync<ScheduleException>(sql, new { ExceptionID = exceptionId });
//        }

//        // Create exception
//        public async Task<int> CreateExceptionAsync(ScheduleException exception)
//        {
//            using var conn = CreateConnection();
//            var sql = @"
//                INSERT INTO ScheduleExceptions (
//                    ScheduleID, ExceptionName, StartDateTime, EndDateTime, ExceptionType, Status,
//                    ClosedMessagePrompt, ClosedMessageAudioFile, RedirectToNumber, ClearCall, 
//                    IsRecurring, RecurrencePattern, RecurrenceGroupID,
//                    IsActive, CreatedDate, ModifiedDate, CreatedBy
//                )
//                VALUES (
//                    @ScheduleID, @ExceptionName, @StartDateTime, @EndDateTime, @ExceptionType, @Status,
//                    @ClosedMessagePrompt, @ClosedMessageAudioFile, @RedirectToNumber, @ClearCall,
//                    @IsRecurring, @RecurrencePattern, @RecurrenceGroupID,
//                    @IsActive, GETDATE(), GETDATE(), @CreatedBy
//                );
//                SELECT CAST(SCOPE_IDENTITY() as int);";
//            //    var sql = @"
//            //INSERT INTO ScheduleExceptions (
//            //    ScheduleID, ExceptionName, StartDateTime, EndDateTime, ExceptionType, Status,
//            //    ClosedMessagePrompt, ClosedMessageAudioFile, RedirectToNumber, ClearCall, IsRecurring, RecurrencePattern,
//            //    IsActive, CreatedDate, ModifiedDate, CreatedBy
//            //)
//            //VALUES (
//            //    @ScheduleID, @ExceptionName, @StartDateTime, @EndDateTime, @ExceptionType, @Status,
//            //    @ClosedMessagePrompt, @ClosedMessageAudioFile, @RedirectToNumber, @ClearCall, @IsRecurring, @RecurrencePattern,
//            //    @IsActive, GETDATE(), GETDATE(), @CreatedBy
//            //);
//            //SELECT CAST(SCOPE_IDENTITY() as int);";

//            return await conn.ExecuteScalarAsync<int>(sql, exception);
//        }

//        // Update exception
//        public async Task<bool> UpdateExceptionAsync(ScheduleException exception)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//        UPDATE ScheduleExceptions
//        SET ExceptionName = @ExceptionName,
//            StartDateTime = @StartDateTime,
//            EndDateTime = @EndDateTime,
//            ExceptionType = @ExceptionType,
//            Status = @Status,
//            ClosedMessagePrompt = @ClosedMessagePrompt,
//            ClosedMessageAudioFile = @ClosedMessageAudioFile,
//            RedirectToNumber = @RedirectToNumber,
//            ClearCall = @ClearCall,
//            IsRecurring = @IsRecurring,
//            RecurrencePattern = @RecurrencePattern,
//            ModifiedDate = GETDATE(),
//            ModifiedBy = @ModifiedBy
//        WHERE ExceptionID = @ExceptionID";

//            var rows = await conn.ExecuteAsync(sql, exception);
//            return rows > 0;
//        }

//        // Delete entire recurring series
//        public async Task<bool> DeleteRecurringSeriesAsync(Guid recurrenceGroupId)
//        {
//            using var conn = CreateConnection();

//            var sql = "UPDATE ScheduleExceptions SET IsActive = 0 WHERE RecurrenceGroupID = @RecurrenceGroupID";
//            var rows = await conn.ExecuteAsync(sql, new { RecurrenceGroupID = recurrenceGroupId });
//            return rows > 0;
//        }

//        // Get count of exceptions in a series
//        public async Task<int> GetRecurringSeriesCountAsync(Guid recurrenceGroupId)
//        {
//            using var conn = CreateConnection();

//            var sql = "SELECT COUNT(*) FROM ScheduleExceptions WHERE RecurrenceGroupID = @RecurrenceGroupID AND IsActive = 1";
//            return await conn.ExecuteScalarAsync<int>(sql, new { RecurrenceGroupID = recurrenceGroupId });
//        }

//        // Delete exception
//        public async Task<bool> DeleteExceptionAsync(int exceptionId)
//        {
//            using var conn = CreateConnection();

//            var sql = "UPDATE ScheduleExceptions SET IsActive = 0 WHERE ExceptionID = @ExceptionID";
//            var rows = await conn.ExecuteAsync(sql, new { ExceptionID = exceptionId });
//            return rows > 0;
//        }

//        // Get schedule status
//        public async Task<ScheduleStatusResult> GetScheduleStatusAsync(int scheduleId, DateTime? checkDateTime = null)
//        {
//            using var conn = CreateConnection();

//            var result = await conn.QueryFirstOrDefaultAsync<ScheduleStatusResult>(
//                "usp_GetScheduleStatus",
//                new { ScheduleID = scheduleId, CheckDateTime = checkDateTime },
//                commandType: CommandType.StoredProcedure
//            );

//            return result ?? new ScheduleStatusResult();
//        }

//        // Get all tenants
//        public async Task<List<Tenant>> GetAllTenantsAsync()
//        {
//            using var conn = CreateConnection();

//            var sql = "SELECT * FROM Tenants WHERE IsActive = 1 ORDER BY TenantName";
//            var tenants = await conn.QueryAsync<Tenant>(sql);
//            return tenants.ToList();
//        }

//        // Get all groups
//        public async Task<List<ScheduleGroup>> GetAllGroupsAsync()
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//        SELECT g.*, COUNT(CASE WHEN s.IsActive = 1 THEN m.ScheduleID END) AS ScheduleCount
//        FROM ScheduleGroups g
//        LEFT JOIN ScheduleGroupMembers m ON g.GroupID = m.GroupID
//        LEFT JOIN Schedules s ON m.ScheduleID = s.ScheduleID
//        WHERE g.IsActive = 1
//        GROUP BY g.GroupID, g.GroupName, g.Description, g.IsActive, g.CreatedDate, g.CreatedBy
//        ORDER BY g.GroupName";

//            var groups = await conn.QueryAsync<ScheduleGroup>(sql);
//            return groups.ToList();
//        }

//        // Get group by ID with schedules
//        public async Task<ScheduleGroup?> GetGroupByIdAsync(int groupId)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//        SELECT * FROM ScheduleGroups WHERE GroupID = @GroupID";

//            var group = await conn.QueryFirstOrDefaultAsync<ScheduleGroup>(sql, new { GroupID = groupId });

//            if (group != null)
//            {
//                group.Schedules = (await GetSchedulesInGroupAsync(groupId)).ToList();
//            }

//            return group;
//        }

//        // Create group
//        public async Task<int> CreateGroupAsync(ScheduleGroup group)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//        INSERT INTO ScheduleGroups (GroupName, Description, IsActive, CreatedDate, CreatedBy)
//        VALUES (@GroupName, @Description, @IsActive, GETDATE(), @CreatedBy);
//        SELECT CAST(SCOPE_IDENTITY() as int);";

//            return await conn.ExecuteScalarAsync<int>(sql, group);
//        }

//        // Update group
//        public async Task<bool> UpdateGroupAsync(ScheduleGroup group)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//        UPDATE ScheduleGroups
//        SET GroupName = @GroupName,
//            Description = @Description,
//            IsActive = @IsActive
//        WHERE GroupID = @GroupID";

//            var rows = await conn.ExecuteAsync(sql, group);
//            return rows > 0;
//        }

//        // Delete group
//        public async Task<bool> DeleteGroupAsync(int groupId)
//        {
//            using var conn = CreateConnection();

//            var sql = "UPDATE ScheduleGroups SET IsActive = 0 WHERE GroupID = @GroupID";
//            var rows = await conn.ExecuteAsync(sql, new { GroupID = groupId });
//            return rows > 0;
//        }

//        // Get schedules in group
//        public async Task<List<Schedule>> GetSchedulesInGroupAsync(int groupId)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//        SELECT s.*, t.*
//        FROM Schedules s
//        INNER JOIN Tenants t ON s.TenantID = t.TenantID
//        INNER JOIN ScheduleGroupMembers m ON s.ScheduleID = m.ScheduleID
//        WHERE m.GroupID = @GroupID
//            AND s.IsActive = 1
//        ORDER BY s.ScheduleName";

//            var schedules = await conn.QueryAsync<Schedule, Tenant, Schedule>(
//                sql,
//                (schedule, tenant) =>
//                {
//                    schedule.Tenant = tenant;
//                    return schedule;
//                },
//                new { GroupID = groupId },
//                splitOn: "TenantID"
//            );

//            return schedules.ToList();
//        }

//        // Add schedule to group
//        public async Task<bool> AddScheduleToGroupAsync(int groupId, int scheduleId, string addedBy)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//        IF NOT EXISTS (SELECT 1 FROM ScheduleGroupMembers WHERE GroupID = @GroupID AND ScheduleID = @ScheduleID)
//        BEGIN
//            INSERT INTO ScheduleGroupMembers (GroupID, ScheduleID, AddedDate, AddedBy)
//            VALUES (@GroupID, @ScheduleID, GETDATE(), @AddedBy);
//        END";

//            await conn.ExecuteAsync(sql, new { GroupID = groupId, ScheduleID = scheduleId, AddedBy = addedBy });
//            return true;
//        }

//        // Remove schedule from group
//        public async Task<bool> RemoveScheduleFromGroupAsync(int groupId, int scheduleId)
//        {
//            using var conn = CreateConnection();

//            var sql = "DELETE FROM ScheduleGroupMembers WHERE GroupID = @GroupID AND ScheduleID = @ScheduleID";
//            var rows = await conn.ExecuteAsync(sql, new { GroupID = groupId, ScheduleID = scheduleId });
//            return rows > 0;
//        }

//        // Get user accessible groups
//        //public async Task<List<ScheduleGroup>> GetUserAccessibleGroupsAsync(string username)
//        //{
//        //    using var conn = CreateConnection();

//        //    var sql = @"
//        //SELECT g.*, COUNT(m.ScheduleID) AS ScheduleCount
//        //FROM ScheduleGroups g
//        //INNER JOIN UserGroupAccess u ON g.GroupID = u.GroupID
//        //LEFT JOIN ScheduleGroupMembers m ON g.GroupID = m.GroupID
//        //WHERE g.IsActive = 1 AND u.Username = @Username
//        //GROUP BY g.GroupID, g.GroupName, g.Description, g.IsActive, g.CreatedDate, g.CreatedBy
//        //ORDER BY g.GroupName";

//        //    var groups = await conn.QueryAsync<ScheduleGroup>(sql, new { Username = username });
//        //    return groups.ToList();
//        //}

//        // Get user accessible schedules
//        // Remove the duplicate GetUserAccessibleSchedulesAsync(string username) method
//        // and keep only this overloaded version that handles both cases:

//        /// <summary>
//        /// Get schedules that user has access to based on group membership
//        /// Admins see all schedules
//        /// </summary>
//        public async Task<List<Schedule>> GetUserAccessibleSchedulesAsync(string username, int? tenantId = null)
//        {
//            using var conn = CreateConnection();

//            // This query returns:
//            // 1. Schedules from groups the user has access to
//            // 2. Schedules not in any group IF user has "Ungrouped" access
//            var sql = @"
//        SELECT DISTINCT s.*, t.TenantName, t.TenantCode, t.IsActive as TenantIsActive
//        FROM Schedules s
//        INNER JOIN Tenants t ON s.TenantID = t.TenantID
//        LEFT JOIN ScheduleGroupMembers sgm ON s.ScheduleID = sgm.ScheduleID
//        LEFT JOIN UserGroupAccess uga ON sgm.GroupID = uga.GroupID AND uga.Username = @Username
//        WHERE (@TenantID IS NULL OR s.TenantID = @TenantID)
//            AND s.IsActive = 1
//            AND (
//                uga.Username IS NOT NULL
//                OR
//                (sgm.GroupID IS NULL AND EXISTS (
//                    SELECT 1 FROM UserGroupAccess 
//                    WHERE Username = @Username AND GroupID = -1
//                ))
//            )
//        ORDER BY s.ScheduleName";

//            var schedules = await conn.QueryAsync<Schedule, Tenant, Schedule>(
//                sql,
//                (schedule, tenant) =>
//                {
//                    schedule.Tenant = tenant;
//                    return schedule;
//                },
//                new { Username = username, TenantID = tenantId },
//                splitOn: "TenantName"
//            );

//            return schedules.ToList();
//        }

//        // Overload without tenant parameter - calls the main method
//        public async Task<List<Schedule>> GetUserAccessibleSchedulesAsync(string username)
//        {
//            return await GetUserAccessibleSchedulesAsync(username, null);
//        }

//        // Grant user access
//        public async Task<bool> GrantUserAccessAsync(string username, int groupId, string accessLevel, string grantedBy)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//        IF EXISTS (SELECT 1 FROM UserGroupAccess WHERE Username = @Username AND GroupID = @GroupID)
//        BEGIN
//            UPDATE UserGroupAccess 
//            SET AccessLevel = @AccessLevel
//            WHERE Username = @Username AND GroupID = @GroupID;
//        END
//        ELSE
//        BEGIN
//            INSERT INTO UserGroupAccess (Username, GroupID, AccessLevel, GrantedDate, GrantedBy)
//            VALUES (@Username, @GroupID, @AccessLevel, GETDATE(), @GrantedBy);
//        END";

//            await conn.ExecuteAsync(sql, new { Username = username, GroupID = groupId, AccessLevel = accessLevel, GrantedBy = grantedBy });
//            return true;
//        }

//        // Revoke user access
//        public async Task<bool> RevokeUserAccessAsync(string username, int groupId)
//        {
//            using var conn = CreateConnection();

//            var sql = "DELETE FROM UserGroupAccess WHERE Username = @Username AND GroupID = @GroupID";
//            var rows = await conn.ExecuteAsync(sql, new { Username = username, GroupID = groupId });
//            return rows > 0;
//        }

//        // Get user access level
//        public async Task<string?> GetUserAccessLevelAsync(string username, int groupId)
//        {
//            using var conn = CreateConnection();

//            var sql = "SELECT AccessLevel FROM UserGroupAccess WHERE Username = @Username AND GroupID = @GroupID";
//            return await conn.QueryFirstOrDefaultAsync<string>(sql, new { Username = username, GroupID = groupId });
//        }

//        // Get group names for a schedule
//        public async Task<List<string>> GetScheduleGroupNamesAsync(int scheduleId)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//        SELECT g.GroupName
//        FROM ScheduleGroups g
//        INNER JOIN ScheduleGroupMembers m ON g.GroupID = m.GroupID
//        WHERE m.ScheduleID = @ScheduleID AND g.IsActive = 1
//        ORDER BY g.GroupName";

//            var groupNames = await conn.QueryAsync<string>(sql, new { ScheduleID = scheduleId });
//            return groupNames.ToList();
//        }

//        // Get groups for multiple schedules (more efficient for bulk operations)
//        public async Task<Dictionary<int, List<string>>> GetScheduleGroupNamesBulkAsync(IEnumerable<int> scheduleIds)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//        SELECT m.ScheduleID, g.GroupName
//        FROM ScheduleGroupMembers m
//        INNER JOIN ScheduleGroups g ON m.GroupID = g.GroupID
//        WHERE m.ScheduleID IN @ScheduleIds AND g.IsActive = 1
//        ORDER BY m.ScheduleID, g.GroupName";

//            var results = await conn.QueryAsync<(int ScheduleID, string GroupName)>(
//                sql,
//                new { ScheduleIds = scheduleIds }
//            );

//            // Group by ScheduleID
//            return results
//                .GroupBy(r => r.ScheduleID)
//                .ToDictionary(
//                    g => g.Key,
//                    g => g.Select(x => x.GroupName).ToList()
//                );
//        }

//        // Get status for multiple schedules (more efficient for bulk operations)
//        public async Task<Dictionary<int, string>> GetScheduleStatusesBulkAsync(IEnumerable<int> scheduleIds, DateTime? checkDateTime = null)
//        {
//            using var conn = CreateConnection();

//            var statusDict = new Dictionary<int, string>();
//            var checkTime = checkDateTime ?? DateTime.Now;

//            // Call stored procedure for each schedule
//            // Note: This could be optimized with a bulk stored procedure if needed
//            foreach (var scheduleId in scheduleIds)
//            {
//                try
//                {
//                    var result = await conn.QueryFirstOrDefaultAsync<ScheduleStatusResult>(
//                        "usp_GetScheduleStatus",
//                        new { ScheduleID = scheduleId, CheckDateTime = checkTime },
//                        commandType: CommandType.StoredProcedure
//                    );
//                    statusDict[scheduleId] = result?.Status ?? "Unknown";
//                }
//                catch
//                {
//                    statusDict[scheduleId] = "Error";
//                }
//            }

//            return statusDict;
//        }
//    }
//}



//using Dapper;
//using Microsoft.Data.SqlClient;
//using SchedulerWeb.Models;
//using SchedulerWeb.Models.ViewModels;
//using System.Data;

//namespace SchedulerWeb.Data
//{
//    public class ScheduleRepository : IScheduleRepository
//    {
//        private readonly string _connectionString;

//        public ScheduleRepository(IConfiguration configuration)
//        {
//            _connectionString = configuration.GetConnectionString("DefaultConnection")
//                ?? throw new ArgumentNullException("Connection string not found");
//        }

//        private IDbConnection CreateConnection() => new SqlConnection(_connectionString);

//        // Get all schedules
//        public async Task<IEnumerable<Schedule>> GetAllSchedulesAsync(int? tenantId = null)
//        {
//            var sql = @"
//        SELECT s.*, t.TenantName, t.TenantCode, t.IsActive as TenantIsActive
//        FROM Schedules s
//        INNER JOIN Tenants t ON s.TenantID = t.TenantID
//        WHERE (@TenantID IS NULL OR s.TenantID = @TenantID)
//            AND s.IsActive = 1
//        ORDER BY t.TenantName, s.ScheduleName";

//            using var connection = new SqlConnection(_connectionString);
//            var schedules = await connection.QueryAsync<Schedule, Tenant, Schedule>(
//                sql,
//                (schedule, tenant) =>
//                {
//                    schedule.Tenant = tenant;
//                    return schedule;
//                },
//                new { TenantID = tenantId },
//                splitOn: "TenantName"
//            );

//            return schedules;
//        }
//        //public async Task<List<Schedule>> GetAllSchedulesAsync(int? tenantId = null)
//        //{
//        //    using var conn = CreateConnection();

//        //    var sql = @"
//        //        SELECT s.*, t.*
//        //        FROM Schedules s
//        //        INNER JOIN Tenants t ON s.TenantID = t.TenantID
//        //        WHERE s.IsActive = 1
//        //            AND (@TenantID IS NULL OR s.TenantID = @TenantID)
//        //        ORDER BY s.ScheduleName";

//        //    var schedules = await conn.QueryAsync<Schedule, Tenant, Schedule>(
//        //        sql,
//        //        (schedule, tenant) =>
//        //        {
//        //            schedule.Tenant = tenant;
//        //            return schedule;
//        //        },
//        //        new { TenantID = tenantId },
//        //        splitOn: "TenantID"
//        //    );

//        //    return schedules.ToList();
//        //}


//        // Add these methods to the existing ScheduleRepository class

//        // Get all user access for a specific group (with user details)
//        public async Task<List<UserGroupAccessItem>> GetGroupUserAccessAsync(int groupId)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//        SELECT 
//            uga.AccessID,
//            uga.Username,
//            uga.GroupID,
//            uga.AccessLevel,
//            uga.GrantedDate,
//            uga.GrantedBy,
//            sg.GroupName,
//            u.DisplayName
//        FROM UserGroupAccess uga
//        INNER JOIN ScheduleGroups sg ON uga.GroupID = sg.GroupID
//        LEFT JOIN Users u ON uga.Username = u.Username
//        WHERE uga.GroupID = @GroupID
//        ORDER BY uga.Username";

//            var result = await conn.QueryAsync<UserGroupAccessItem>(sql, new { GroupID = groupId });
//            return result.ToList();
//        }

//        // Check if user has any access to a group
//        public async Task<bool> HasUserGroupAccessAsync(string username, int groupId)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//        SELECT COUNT(*) 
//        FROM UserGroupAccess 
//        WHERE Username = @Username AND GroupID = @GroupID";

//            var count = await conn.ExecuteScalarAsync<int>(sql, new { Username = username, GroupID = groupId });
//            return count > 0;
//        }

//        // Get user's access level for a group
//        public async Task<string?> GetUserGroupAccessLevelAsync(string username, int groupId)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//        SELECT AccessLevel 
//        FROM UserGroupAccess 
//        WHERE Username = @Username AND GroupID = @GroupID";

//            return await conn.QueryFirstOrDefaultAsync<string>(sql, new { Username = username, GroupID = groupId });
//        }

//        // Get schedule by ID
//        public async Task<Schedule?> GetScheduleByIdAsync(int scheduleId)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//                SELECT s.*, t.*
//                FROM Schedules s
//                INNER JOIN Tenants t ON s.TenantID = t.TenantID
//                WHERE s.ScheduleID = @ScheduleID";

//            var schedules = await conn.QueryAsync<Schedule, Tenant, Schedule>(
//                sql,
//                (schedule, tenant) =>
//                {
//                    schedule.Tenant = tenant;
//                    return schedule;
//                },
//                new { ScheduleID = scheduleId },
//                splitOn: "TenantID"
//            );

//            return schedules.FirstOrDefault();
//        }

//        // Create schedule
//        public async Task<int> CreateScheduleAsync(Schedule schedule)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//                INSERT INTO Schedules (TenantID, ScheduleName, Description, TimeZone, IsActive, CreatedDate, ModifiedDate, CreatedBy)
//                VALUES (@TenantID, @ScheduleName, @Description, @TimeZone, @IsActive, GETDATE(), GETDATE(), @CreatedBy);
//                SELECT CAST(SCOPE_IDENTITY() as int);";

//            return await conn.ExecuteScalarAsync<int>(sql, schedule);
//        }

//        // Update schedule
//        public async Task<bool> UpdateScheduleAsync(Schedule schedule)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//                UPDATE Schedules
//                SET ScheduleName = @ScheduleName,
//                    Description = @Description,
//                    TimeZone = @TimeZone,
//                    IsActive = @IsActive,
//                    ModifiedDate = GETDATE(),
//                    ModifiedBy = @ModifiedBy
//                WHERE ScheduleID = @ScheduleID";

//            var rows = await conn.ExecuteAsync(sql, schedule);
//            return rows > 0;
//        }

//        // Delete schedule
//        public async Task<bool> DeleteScheduleAsync(int scheduleId)
//        {
//            using var conn = CreateConnection();

//            var sql = "UPDATE Schedules SET IsActive = 0 WHERE ScheduleID = @ScheduleID";
//            var rows = await conn.ExecuteAsync(sql, new { ScheduleID = scheduleId });
//            return rows > 0;
//        }

//        // Get opening hours
//        public async Task<List<OpeningHours>> GetOpeningHoursAsync(int scheduleId)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//                SELECT *
//                FROM OpeningHours
//                WHERE ScheduleID = @ScheduleID
//                ORDER BY DayOfWeek";

//            var hours = await conn.QueryAsync<OpeningHours>(sql, new { ScheduleID = scheduleId });
//            return hours.ToList();
//        }

//        // Save opening hours
//        // Save opening hours
//        public async Task<bool> SaveOpeningHoursAsync(int scheduleId, List<OpeningHours> hours)
//        {
//            using var conn = CreateConnection();

//            // Delete existing and insert new
//            await conn.ExecuteAsync("DELETE FROM OpeningHours WHERE ScheduleID = @ScheduleID", new { ScheduleID = scheduleId });

//            var sql = @"
//        INSERT INTO OpeningHours (
//            ScheduleID, 
//            DayOfWeek, 
//            Period1_StartTime, 
//            Period1_EndTime, 
//            Period2_StartTime, 
//            Period2_EndTime, 
//            IsClosed,
//            ClosedMessagePrompt,
//            ClosedMessageAudioFile,
//            RedirectToNumber
//        )
//        VALUES (
//            @ScheduleID, 
//            @DayOfWeek, 
//            @Period1_StartTime, 
//            @Period1_EndTime, 
//            @Period2_StartTime, 
//            @Period2_EndTime, 
//            @IsClosed,
//            @ClosedMessagePrompt,
//            @ClosedMessageAudioFile,
//            @RedirectToNumber
//        )";

//            await conn.ExecuteAsync(sql, hours);
//            return true;
//        }


//        public async Task<Tenant?> GetTenantByIdAsync(int tenantId)
//        {
//            var sql = "SELECT * FROM Tenants WHERE TenantID = @TenantID";

//            using var connection = new SqlConnection(_connectionString);
//            return await connection.QueryFirstOrDefaultAsync<Tenant>(sql, new { TenantID = tenantId });
//        }

//        public async Task DeleteRecurringExceptionsAsync(Guid recurrenceGroupId)
//        {
//            var sql = "DELETE FROM ScheduleExceptions WHERE RecurrenceGroupID = @RecurrenceGroupID";

//            using var connection = new SqlConnection(_connectionString);
//            await connection.ExecuteAsync(sql, new { RecurrenceGroupID = recurrenceGroupId });
//        }

//        // Add these methods to the existing ScheduleRepository class

//        /// <summary>
//        /// Get schedules that user has access to based on group membership
//        /// Admins see all schedules
//        /// </summary>
//        //public async Task<List<Schedule>> GetUserAccessibleSchedulesAsync(string username, int? tenantId = null)
//        //{
//        //    using var conn = CreateConnection();

//        //    // This query returns:
//        //    // 1. Schedules from groups the user has access to
//        //    // 2. Schedules not in any group IF user has "Ungrouped" access
//        //    var sql = @"
//        //SELECT DISTINCT s.*, t.*
//        //FROM Schedules s
//        //INNER JOIN Tenants t ON s.TenantID = t.TenantID
//        //LEFT JOIN ScheduleGroupMembers sgm ON s.ScheduleID = sgm.ScheduleID
//        //LEFT JOIN UserGroupAccess uga ON sgm.GroupID = uga.GroupID AND uga.Username = @Username
//        //WHERE s.IsActive = 1
//        //    AND (@TenantID IS NULL OR s.TenantID = @TenantID)
//        //    AND (
//        //        -- User has access to a group containing this schedule
//        //        uga.Username IS NOT NULL
//        //        OR
//        //        -- Schedule is ungrouped AND user has ungrouped access
//        //        (sgm.GroupID IS NULL AND EXISTS (
//        //            SELECT 1 FROM UserGroupAccess 
//        //            WHERE Username = @Username AND GroupID = -1
//        //        ))
//        //    )
//        //ORDER BY s.ScheduleName";

//        //    var schedules = await conn.QueryAsync<Schedule, Tenant, Schedule>(
//        //        sql,
//        //        (schedule, tenant) =>
//        //        {
//        //            schedule.Tenant = tenant;
//        //            return schedule;
//        //        },
//        //        new { Username = username, TenantID = tenantId },
//        //        splitOn: "TenantID"
//        //    );

//        //    return schedules.ToList();
//        //}

//        /// <summary>
//        /// Get schedules that are not in any group
//        /// </summary>
//        public async Task<List<Schedule>> GetUngroupedSchedulesAsync(int? tenantId = null)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//        SELECT s.*, t.*
//        FROM Schedules s
//        INNER JOIN Tenants t ON s.TenantID = t.TenantID
//        WHERE (@TenantID IS NULL OR s.TenantID = @TenantID)
//            AND s.IsActive = 1
//            AND NOT EXISTS (
//                SELECT 1 FROM ScheduleGroupMembers sgm 
//                WHERE sgm.ScheduleID = s.ScheduleID
//            )
//        ORDER BY s.ScheduleName";

//            var schedules = await conn.QueryAsync<Schedule, Tenant, Schedule>(
//                sql,
//                (schedule, tenant) =>
//                {
//                    schedule.Tenant = tenant;
//                    return schedule;
//                },
//                new { TenantID = tenantId },
//                splitOn: "TenantID"
//            );

//            return schedules.ToList();
//        }

//        /// <summary>
//        /// Get groups user has access to (excluding the virtual Ungrouped group)
//        /// </summary>
//        public async Task<List<ScheduleGroup>> GetUserAccessibleGroupsAsync(string username)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//        SELECT g.*, COUNT(DISTINCT CASE WHEN s.IsActive = 1 THEN m.ScheduleID END) AS ScheduleCount
//        FROM ScheduleGroups g
//        INNER JOIN UserGroupAccess u ON g.GroupID = u.GroupID
//        LEFT JOIN ScheduleGroupMembers m ON g.GroupID = m.GroupID
//        LEFT JOIN Schedules s ON m.ScheduleID = s.ScheduleID
//        WHERE g.IsActive = 1 AND u.Username = @Username
//        GROUP BY g.GroupID, g.GroupName, g.Description, g.IsActive, g.CreatedDate, g.CreatedBy
//        ORDER BY g.GroupName";

//            var groups = await conn.QueryAsync<ScheduleGroup>(sql, new { Username = username });
//            return groups.ToList();
//        }

//        /// <summary>
//        /// Check if user can access a specific schedule
//        /// </summary>
//        public async Task<bool> CanUserAccessScheduleAsync(string username, int scheduleId)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//        SELECT COUNT(*)
//        FROM Schedules s
//        LEFT JOIN ScheduleGroupMembers sgm ON s.ScheduleID = sgm.ScheduleID
//        LEFT JOIN UserGroupAccess uga ON sgm.GroupID = uga.GroupID
//        WHERE s.ScheduleID = @ScheduleID
//            AND s.IsActive = 1
//            AND (
//                -- User has access via group
//                uga.Username = @Username
//                OR
//                -- Schedule is ungrouped AND user has ungrouped access
//                (sgm.GroupID IS NULL AND EXISTS (
//                    SELECT 1 FROM UserGroupAccess 
//                    WHERE Username = @Username AND GroupID = -1
//                ))
//            )";

//            var count = await conn.ExecuteScalarAsync<int>(sql, new { ScheduleID = scheduleId, Username = username });
//            return count > 0;
//        }

//        /// <summary>
//        /// Check if user can edit a specific schedule
//        /// </summary>
//        public async Task<bool> CanUserEditScheduleAsync(string username, int scheduleId)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//        SELECT COUNT(*)
//        FROM Schedules s
//        LEFT JOIN ScheduleGroupMembers sgm ON s.ScheduleID = sgm.ScheduleID
//        LEFT JOIN UserGroupAccess uga ON sgm.GroupID = uga.GroupID
//        WHERE s.ScheduleID = @ScheduleID
//            AND s.IsActive = 1
//            AND (
//                -- User has edit access via group
//                (uga.Username = @Username AND uga.AccessLevel IN ('Edit', 'Admin'))
//                OR
//                -- Schedule is ungrouped AND user has ungrouped edit access
//                (sgm.GroupID IS NULL AND EXISTS (
//                    SELECT 1 FROM UserGroupAccess 
//                    WHERE Username = @Username 
//                        AND GroupID = -1 
//                        AND AccessLevel IN ('Edit', 'Admin')
//                ))
//            )";

//            var count = await conn.ExecuteScalarAsync<int>(sql, new { ScheduleID = scheduleId, Username = username });
//            return count > 0;
//        }






//        //public async Task<bool> SaveOpeningHoursAsync(int scheduleId, List<OpeningHours> hours)
//        //{
//        //    using var conn = CreateConnection();

//        //    // Delete existing and insert new
//        //    await conn.ExecuteAsync("DELETE FROM OpeningHours WHERE ScheduleID = @ScheduleID", new { ScheduleID = scheduleId });

//        //    var sql = @"
//        //        INSERT INTO OpeningHours (ScheduleID, DayOfWeek, Period1_StartTime, Period1_EndTime, Period2_StartTime, Period2_EndTime, IsClosed)
//        //        VALUES (@ScheduleID, @DayOfWeek, @Period1_StartTime, @Period1_EndTime, @Period2_StartTime, @Period2_EndTime, @IsClosed)";

//        //    await conn.ExecuteAsync(sql, hours);
//        //    return true;
//        //}

//        // Get exceptions
//        public async Task<List<ScheduleException>> GetExceptionsAsync(int scheduleId, DateTime? startDate = null, DateTime? endDate = null)
//        {
//            using var conn = CreateConnection();

//            startDate ??= DateTime.Now.AddMonths(-1);
//            endDate ??= DateTime.Now.AddMonths(6);

//            var sql = @"
//        SELECT *
//        FROM ScheduleExceptions
//        WHERE ScheduleID = @ScheduleID
//            AND EndDateTime >= @StartDate
//            AND StartDateTime <= @EndDate
//        ORDER BY StartDateTime";

//            var exceptions = await conn.QueryAsync<ScheduleException>(sql, new
//            {
//                ScheduleID = scheduleId,
//                StartDate = startDate,
//                EndDate = endDate
//            });

//            return exceptions.ToList();
//        }

//        // Get exception by ID
//        public async Task<ScheduleException?> GetExceptionByIdAsync(int exceptionId)
//        {
//            using var conn = CreateConnection();

//            var sql = "SELECT * FROM ScheduleExceptions WHERE ExceptionID = @ExceptionID";
//            return await conn.QueryFirstOrDefaultAsync<ScheduleException>(sql, new { ExceptionID = exceptionId });
//        }

//        // Create exception
//        public async Task<int> CreateExceptionAsync(ScheduleException exception)
//        {
//            using var conn = CreateConnection();
//            var sql = @"
//                INSERT INTO ScheduleExceptions (
//                    ScheduleID, ExceptionName, StartDateTime, EndDateTime, ExceptionType, Status,
//                    ClosedMessagePrompt, ClosedMessageAudioFile, RedirectToNumber, ClearCall, 
//                    IsRecurring, RecurrencePattern, RecurrenceGroupID,
//                    IsActive, CreatedDate, ModifiedDate, CreatedBy
//                )
//                VALUES (
//                    @ScheduleID, @ExceptionName, @StartDateTime, @EndDateTime, @ExceptionType, @Status,
//                    @ClosedMessagePrompt, @ClosedMessageAudioFile, @RedirectToNumber, @ClearCall,
//                    @IsRecurring, @RecurrencePattern, @RecurrenceGroupID,
//                    @IsActive, GETDATE(), GETDATE(), @CreatedBy
//                );
//                SELECT CAST(SCOPE_IDENTITY() as int);";
//            //    var sql = @"
//            //INSERT INTO ScheduleExceptions (
//            //    ScheduleID, ExceptionName, StartDateTime, EndDateTime, ExceptionType, Status,
//            //    ClosedMessagePrompt, ClosedMessageAudioFile, RedirectToNumber, ClearCall, IsRecurring, RecurrencePattern,
//            //    IsActive, CreatedDate, ModifiedDate, CreatedBy
//            //)
//            //VALUES (
//            //    @ScheduleID, @ExceptionName, @StartDateTime, @EndDateTime, @ExceptionType, @Status,
//            //    @ClosedMessagePrompt, @ClosedMessageAudioFile, @RedirectToNumber, @ClearCall, @IsRecurring, @RecurrencePattern,
//            //    @IsActive, GETDATE(), GETDATE(), @CreatedBy
//            //);
//            //SELECT CAST(SCOPE_IDENTITY() as int);";

//            return await conn.ExecuteScalarAsync<int>(sql, exception);
//        }

//        // Update exception
//        public async Task<bool> UpdateExceptionAsync(ScheduleException exception)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//        UPDATE ScheduleExceptions
//        SET ExceptionName = @ExceptionName,
//            StartDateTime = @StartDateTime,
//            EndDateTime = @EndDateTime,
//            ExceptionType = @ExceptionType,
//            Status = @Status,
//            ClosedMessagePrompt = @ClosedMessagePrompt,
//            ClosedMessageAudioFile = @ClosedMessageAudioFile,
//            RedirectToNumber = @RedirectToNumber,
//            ClearCall = @ClearCall,
//            IsRecurring = @IsRecurring,
//            RecurrencePattern = @RecurrencePattern,
//            ModifiedDate = GETDATE(),
//            ModifiedBy = @ModifiedBy
//        WHERE ExceptionID = @ExceptionID";

//            var rows = await conn.ExecuteAsync(sql, exception);
//            return rows > 0;
//        }

//        // Delete entire recurring series
//        public async Task<bool> DeleteRecurringSeriesAsync(Guid recurrenceGroupId)
//        {
//            using var conn = CreateConnection();

//            var sql = "UPDATE ScheduleExceptions SET IsActive = 0 WHERE RecurrenceGroupID = @RecurrenceGroupID";
//            var rows = await conn.ExecuteAsync(sql, new { RecurrenceGroupID = recurrenceGroupId });
//            return rows > 0;
//        }

//        // Get count of exceptions in a series
//        public async Task<int> GetRecurringSeriesCountAsync(Guid recurrenceGroupId)
//        {
//            using var conn = CreateConnection();

//            var sql = "SELECT COUNT(*) FROM ScheduleExceptions WHERE RecurrenceGroupID = @RecurrenceGroupID AND IsActive = 1";
//            return await conn.ExecuteScalarAsync<int>(sql, new { RecurrenceGroupID = recurrenceGroupId });
//        }

//        // Delete exception
//        public async Task<bool> DeleteExceptionAsync(int exceptionId)
//        {
//            using var conn = CreateConnection();

//            var sql = "UPDATE ScheduleExceptions SET IsActive = 0 WHERE ExceptionID = @ExceptionID";
//            var rows = await conn.ExecuteAsync(sql, new { ExceptionID = exceptionId });
//            return rows > 0;
//        }

//        // Get schedule status
//        public async Task<ScheduleStatusResult> GetScheduleStatusAsync(int scheduleId, DateTime? checkDateTime = null)
//        {
//            using var conn = CreateConnection();

//            var result = await conn.QueryFirstOrDefaultAsync<ScheduleStatusResult>(
//                "usp_GetScheduleStatus",
//                new { ScheduleID = scheduleId, CheckDateTime = checkDateTime },
//                commandType: CommandType.StoredProcedure
//            );

//            return result ?? new ScheduleStatusResult();
//        }

//        // Get all tenants
//        public async Task<List<Tenant>> GetAllTenantsAsync()
//        {
//            using var conn = CreateConnection();

//            var sql = "SELECT * FROM Tenants WHERE IsActive = 1 ORDER BY TenantName";
//            var tenants = await conn.QueryAsync<Tenant>(sql);
//            return tenants.ToList();
//        }

//        // Get all groups
//        public async Task<List<ScheduleGroup>> GetAllGroupsAsync()
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//        SELECT g.*, COUNT(CASE WHEN s.IsActive = 1 THEN m.ScheduleID END) AS ScheduleCount
//        FROM ScheduleGroups g
//        LEFT JOIN ScheduleGroupMembers m ON g.GroupID = m.GroupID
//        LEFT JOIN Schedules s ON m.ScheduleID = s.ScheduleID
//        WHERE g.IsActive = 1
//        GROUP BY g.GroupID, g.GroupName, g.Description, g.IsActive, g.CreatedDate, g.CreatedBy
//        ORDER BY g.GroupName";

//            var groups = await conn.QueryAsync<ScheduleGroup>(sql);
//            return groups.ToList();
//        }

//        // Get group by ID with schedules
//        public async Task<ScheduleGroup?> GetGroupByIdAsync(int groupId)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//        SELECT * FROM ScheduleGroups WHERE GroupID = @GroupID";

//            var group = await conn.QueryFirstOrDefaultAsync<ScheduleGroup>(sql, new { GroupID = groupId });

//            if (group != null)
//            {
//                group.Schedules = (await GetSchedulesInGroupAsync(groupId)).ToList();
//            }

//            return group;
//        }

//        // Create group
//        public async Task<int> CreateGroupAsync(ScheduleGroup group)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//        INSERT INTO ScheduleGroups (GroupName, Description, IsActive, CreatedDate, CreatedBy)
//        VALUES (@GroupName, @Description, @IsActive, GETDATE(), @CreatedBy);
//        SELECT CAST(SCOPE_IDENTITY() as int);";

//            return await conn.ExecuteScalarAsync<int>(sql, group);
//        }

//        // Update group
//        public async Task<bool> UpdateGroupAsync(ScheduleGroup group)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//        UPDATE ScheduleGroups
//        SET GroupName = @GroupName,
//            Description = @Description,
//            IsActive = @IsActive
//        WHERE GroupID = @GroupID";

//            var rows = await conn.ExecuteAsync(sql, group);
//            return rows > 0;
//        }

//        // Delete group
//        public async Task<bool> DeleteGroupAsync(int groupId)
//        {
//            using var conn = CreateConnection();

//            var sql = "UPDATE ScheduleGroups SET IsActive = 0 WHERE GroupID = @GroupID";
//            var rows = await conn.ExecuteAsync(sql, new { GroupID = groupId });
//            return rows > 0;
//        }

//        // Get schedules in group
//        public async Task<List<Schedule>> GetSchedulesInGroupAsync(int groupId)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//        SELECT s.*, t.*
//        FROM Schedules s
//        INNER JOIN Tenants t ON s.TenantID = t.TenantID
//        INNER JOIN ScheduleGroupMembers m ON s.ScheduleID = m.ScheduleID
//        WHERE m.GroupID = @GroupID
//            AND s.IsActive = 1
//        ORDER BY s.ScheduleName";

//            var schedules = await conn.QueryAsync<Schedule, Tenant, Schedule>(
//                sql,
//                (schedule, tenant) =>
//                {
//                    schedule.Tenant = tenant;
//                    return schedule;
//                },
//                new { GroupID = groupId },
//                splitOn: "TenantID"
//            );

//            return schedules.ToList();
//        }

//        // Add schedule to group
//        public async Task<bool> AddScheduleToGroupAsync(int groupId, int scheduleId, string addedBy)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//        IF NOT EXISTS (SELECT 1 FROM ScheduleGroupMembers WHERE GroupID = @GroupID AND ScheduleID = @ScheduleID)
//        BEGIN
//            INSERT INTO ScheduleGroupMembers (GroupID, ScheduleID, AddedDate, AddedBy)
//            VALUES (@GroupID, @ScheduleID, GETDATE(), @AddedBy);
//        END";

//            await conn.ExecuteAsync(sql, new { GroupID = groupId, ScheduleID = scheduleId, AddedBy = addedBy });
//            return true;
//        }

//        // Remove schedule from group
//        public async Task<bool> RemoveScheduleFromGroupAsync(int groupId, int scheduleId)
//        {
//            using var conn = CreateConnection();

//            var sql = "DELETE FROM ScheduleGroupMembers WHERE GroupID = @GroupID AND ScheduleID = @ScheduleID";
//            var rows = await conn.ExecuteAsync(sql, new { GroupID = groupId, ScheduleID = scheduleId });
//            return rows > 0;
//        }

//        // Get user accessible groups
//        //public async Task<List<ScheduleGroup>> GetUserAccessibleGroupsAsync(string username)
//        //{
//        //    using var conn = CreateConnection();

//        //    var sql = @"
//        //SELECT g.*, COUNT(m.ScheduleID) AS ScheduleCount
//        //FROM ScheduleGroups g
//        //INNER JOIN UserGroupAccess u ON g.GroupID = u.GroupID
//        //LEFT JOIN ScheduleGroupMembers m ON g.GroupID = m.GroupID
//        //WHERE g.IsActive = 1 AND u.Username = @Username
//        //GROUP BY g.GroupID, g.GroupName, g.Description, g.IsActive, g.CreatedDate, g.CreatedBy
//        //ORDER BY g.GroupName";

//        //    var groups = await conn.QueryAsync<ScheduleGroup>(sql, new { Username = username });
//        //    return groups.ToList();
//        //}

//        // Get user accessible schedules
//        // Remove the duplicate GetUserAccessibleSchedulesAsync(string username) method
//        // and keep only this overloaded version that handles both cases:

//        /// <summary>
//        /// Get schedules that user has access to based on group membership
//        /// Admins see all schedules
//        /// </summary>
//        public async Task<List<Schedule>> GetUserAccessibleSchedulesAsync(string username, int? tenantId = null)
//        {
//            using var conn = CreateConnection();

//            // This query returns:
//            // 1. Schedules from groups the user has access to
//            // 2. Schedules not in any group IF user has "Ungrouped" access
//            var sql = @"
//        SELECT DISTINCT s.*, t.TenantName, t.TenantCode, t.IsActive as TenantIsActive
//        FROM Schedules s
//        INNER JOIN Tenants t ON s.TenantID = t.TenantID
//        LEFT JOIN ScheduleGroupMembers sgm ON s.ScheduleID = sgm.ScheduleID
//        LEFT JOIN UserGroupAccess uga ON sgm.GroupID = uga.GroupID AND uga.Username = @Username
//        WHERE (@TenantID IS NULL OR s.TenantID = @TenantID)
//            AND s.IsActive = 1
//            AND (
//                uga.Username IS NOT NULL
//                OR
//                (sgm.GroupID IS NULL AND EXISTS (
//                    SELECT 1 FROM UserGroupAccess 
//                    WHERE Username = @Username AND GroupID = -1
//                ))
//            )
//        ORDER BY s.ScheduleName";

//            var schedules = await conn.QueryAsync<Schedule, Tenant, Schedule>(
//                sql,
//                (schedule, tenant) =>
//                {
//                    schedule.Tenant = tenant;
//                    return schedule;
//                },
//                new { Username = username, TenantID = tenantId },
//                splitOn: "TenantName"
//            );

//            return schedules.ToList();
//        }

//        // Overload without tenant parameter - calls the main method
//        public async Task<List<Schedule>> GetUserAccessibleSchedulesAsync(string username)
//        {
//            return await GetUserAccessibleSchedulesAsync(username, null);
//        }

//        // Grant user access
//        public async Task<bool> GrantUserAccessAsync(string username, int groupId, string accessLevel, string grantedBy)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//        IF EXISTS (SELECT 1 FROM UserGroupAccess WHERE Username = @Username AND GroupID = @GroupID)
//        BEGIN
//            UPDATE UserGroupAccess 
//            SET AccessLevel = @AccessLevel
//            WHERE Username = @Username AND GroupID = @GroupID;
//        END
//        ELSE
//        BEGIN
//            INSERT INTO UserGroupAccess (Username, GroupID, AccessLevel, GrantedDate, GrantedBy)
//            VALUES (@Username, @GroupID, @AccessLevel, GETDATE(), @GrantedBy);
//        END";

//            await conn.ExecuteAsync(sql, new { Username = username, GroupID = groupId, AccessLevel = accessLevel, GrantedBy = grantedBy });
//            return true;
//        }

//        // Revoke user access
//        public async Task<bool> RevokeUserAccessAsync(string username, int groupId)
//        {
//            using var conn = CreateConnection();

//            var sql = "DELETE FROM UserGroupAccess WHERE Username = @Username AND GroupID = @GroupID";
//            var rows = await conn.ExecuteAsync(sql, new { Username = username, GroupID = groupId });
//            return rows > 0;
//        }

//        // Get user access level
//        public async Task<string?> GetUserAccessLevelAsync(string username, int groupId)
//        {
//            using var conn = CreateConnection();

//            var sql = "SELECT AccessLevel FROM UserGroupAccess WHERE Username = @Username AND GroupID = @GroupID";
//            return await conn.QueryFirstOrDefaultAsync<string>(sql, new { Username = username, GroupID = groupId });
//        }
//    }
//}


//using Dapper;
//using Microsoft.Data.SqlClient;
//using SchedulerWeb.Models;
//using SchedulerWeb.Models.ViewModels;
//using System.Data;

//namespace SchedulerWeb.Data
//{
//    public class ScheduleRepository : IScheduleRepository
//    {
//        private readonly string _connectionString;

//        public ScheduleRepository(IConfiguration configuration)
//        {
//            _connectionString = configuration.GetConnectionString("DefaultConnection")
//                ?? throw new ArgumentNullException("Connection string not found");
//        }

//        private IDbConnection CreateConnection() => new SqlConnection(_connectionString);

//        // Get all schedules
//        public async Task<IEnumerable<Schedule>> GetAllSchedulesAsync(int? tenantId = null)
//        {
//            var sql = @"
//        SELECT s.*, t.TenantName, t.TenantCode, t.IsActive as TenantIsActive
//        FROM Schedules s
//        INNER JOIN Tenants t ON s.TenantID = t.TenantID
//        WHERE (@TenantID IS NULL OR s.TenantID = @TenantID)
//            AND s.IsActive = 1
//        ORDER BY t.TenantName, s.ScheduleName";

//            using var connection = new SqlConnection(_connectionString);
//            var schedules = await connection.QueryAsync<Schedule, Tenant, Schedule>(
//                sql,
//                (schedule, tenant) =>
//                {
//                    schedule.Tenant = tenant;
//                    return schedule;
//                },
//                new { TenantID = tenantId },
//                splitOn: "TenantName"
//            );

//            return schedules;
//        }
//        //public async Task<List<Schedule>> GetAllSchedulesAsync(int? tenantId = null)
//        //{
//        //    using var conn = CreateConnection();

//        //    var sql = @"
//        //        SELECT s.*, t.*
//        //        FROM Schedules s
//        //        INNER JOIN Tenants t ON s.TenantID = t.TenantID
//        //        WHERE s.IsActive = 1
//        //            AND (@TenantID IS NULL OR s.TenantID = @TenantID)
//        //        ORDER BY s.ScheduleName";

//        //    var schedules = await conn.QueryAsync<Schedule, Tenant, Schedule>(
//        //        sql,
//        //        (schedule, tenant) =>
//        //        {
//        //            schedule.Tenant = tenant;
//        //            return schedule;
//        //        },
//        //        new { TenantID = tenantId },
//        //        splitOn: "TenantID"
//        //    );

//        //    return schedules.ToList();
//        //}


//        // Add these methods to the existing ScheduleRepository class

//        // Get all user access for a specific group (with user details)
//        public async Task<List<UserGroupAccessItem>> GetGroupUserAccessAsync(int groupId)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//        SELECT 
//            uga.AccessID,
//            uga.Username,
//            uga.GroupID,
//            uga.AccessLevel,
//            uga.GrantedDate,
//            uga.GrantedBy,
//            sg.GroupName,
//            u.DisplayName
//        FROM UserGroupAccess uga
//        INNER JOIN ScheduleGroups sg ON uga.GroupID = sg.GroupID
//        LEFT JOIN Users u ON uga.Username = u.Username
//        WHERE uga.GroupID = @GroupID
//        ORDER BY uga.Username";

//            var result = await conn.QueryAsync<UserGroupAccessItem>(sql, new { GroupID = groupId });
//            return result.ToList();
//        }

//        // Check if user has any access to a group
//        public async Task<bool> HasUserGroupAccessAsync(string username, int groupId)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//        SELECT COUNT(*) 
//        FROM UserGroupAccess 
//        WHERE Username = @Username AND GroupID = @GroupID";

//            var count = await conn.ExecuteScalarAsync<int>(sql, new { Username = username, GroupID = groupId });
//            return count > 0;
//        }

//        // Get user's access level for a group
//        public async Task<string?> GetUserGroupAccessLevelAsync(string username, int groupId)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//        SELECT AccessLevel 
//        FROM UserGroupAccess 
//        WHERE Username = @Username AND GroupID = @GroupID";

//            return await conn.QueryFirstOrDefaultAsync<string>(sql, new { Username = username, GroupID = groupId });
//        }

//        // Get schedule by ID
//        public async Task<Schedule?> GetScheduleByIdAsync(int scheduleId)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//                SELECT s.*, t.*
//                FROM Schedules s
//                INNER JOIN Tenants t ON s.TenantID = t.TenantID
//                WHERE s.ScheduleID = @ScheduleID";

//            var schedules = await conn.QueryAsync<Schedule, Tenant, Schedule>(
//                sql,
//                (schedule, tenant) =>
//                {
//                    schedule.Tenant = tenant;
//                    return schedule;
//                },
//                new { ScheduleID = scheduleId },
//                splitOn: "TenantID"
//            );

//            return schedules.FirstOrDefault();
//        }

//        // Create schedule
//        public async Task<int> CreateScheduleAsync(Schedule schedule)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//                INSERT INTO Schedules (TenantID, ScheduleName, Description, TimeZone, IsActive, CreatedDate, ModifiedDate, CreatedBy)
//                VALUES (@TenantID, @ScheduleName, @Description, @TimeZone, @IsActive, GETDATE(), GETDATE(), @CreatedBy);
//                SELECT CAST(SCOPE_IDENTITY() as int);";

//            return await conn.ExecuteScalarAsync<int>(sql, schedule);
//        }

//        // Update schedule
//        public async Task<bool> UpdateScheduleAsync(Schedule schedule)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//                UPDATE Schedules
//                SET ScheduleName = @ScheduleName,
//                    Description = @Description,
//                    TimeZone = @TimeZone,
//                    IsActive = @IsActive,
//                    ModifiedDate = GETDATE(),
//                    ModifiedBy = @ModifiedBy
//                WHERE ScheduleID = @ScheduleID";

//            var rows = await conn.ExecuteAsync(sql, schedule);
//            return rows > 0;
//        }

//        // Delete schedule
//        public async Task<bool> DeleteScheduleAsync(int scheduleId)
//        {
//            using var conn = CreateConnection();

//            var sql = "UPDATE Schedules SET IsActive = 0 WHERE ScheduleID = @ScheduleID";
//            var rows = await conn.ExecuteAsync(sql, new { ScheduleID = scheduleId });
//            return rows > 0;
//        }

//        // Get opening hours
//        public async Task<List<OpeningHours>> GetOpeningHoursAsync(int scheduleId)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//                SELECT *
//                FROM OpeningHours
//                WHERE ScheduleID = @ScheduleID
//                ORDER BY DayOfWeek";

//            var hours = await conn.QueryAsync<OpeningHours>(sql, new { ScheduleID = scheduleId });
//            return hours.ToList();
//        }

//        // Save opening hours
//        // Save opening hours
//        public async Task<bool> SaveOpeningHoursAsync(int scheduleId, List<OpeningHours> hours)
//        {
//            using var conn = CreateConnection();

//            // Delete existing and insert new
//            await conn.ExecuteAsync("DELETE FROM OpeningHours WHERE ScheduleID = @ScheduleID", new { ScheduleID = scheduleId });

//            var sql = @"
//        INSERT INTO OpeningHours (
//            ScheduleID, 
//            DayOfWeek, 
//            Period1_StartTime, 
//            Period1_EndTime, 
//            Period2_StartTime, 
//            Period2_EndTime, 
//            IsClosed,
//            ClosedMessagePrompt,
//            ClosedMessageAudioFile,
//            RedirectToNumber
//        )
//        VALUES (
//            @ScheduleID, 
//            @DayOfWeek, 
//            @Period1_StartTime, 
//            @Period1_EndTime, 
//            @Period2_StartTime, 
//            @Period2_EndTime, 
//            @IsClosed,
//            @ClosedMessagePrompt,
//            @ClosedMessageAudioFile,
//            @RedirectToNumber
//        )";

//            await conn.ExecuteAsync(sql, hours);
//            return true;
//        }


//        public async Task<Tenant?> GetTenantByIdAsync(int tenantId)
//        {
//            var sql = "SELECT * FROM Tenants WHERE TenantID = @TenantID";

//            using var connection = new SqlConnection(_connectionString);
//            return await connection.QueryFirstOrDefaultAsync<Tenant>(sql, new { TenantID = tenantId });
//        }

//        public async Task DeleteRecurringExceptionsAsync(Guid recurrenceGroupId)
//        {
//            var sql = "DELETE FROM ScheduleExceptions WHERE RecurrenceGroupID = @RecurrenceGroupID";

//            using var connection = new SqlConnection(_connectionString);
//            await connection.ExecuteAsync(sql, new { RecurrenceGroupID = recurrenceGroupId });
//        }

//        // Add these methods to the existing ScheduleRepository class

//        /// <summary>
//        /// Get schedules that user has access to based on group membership
//        /// Admins see all schedules
//        /// </summary>
//        //public async Task<List<Schedule>> GetUserAccessibleSchedulesAsync(string username, int? tenantId = null)
//        //{
//        //    using var conn = CreateConnection();

//        //    // This query returns:
//        //    // 1. Schedules from groups the user has access to
//        //    // 2. Schedules not in any group IF user has "Ungrouped" access
//        //    var sql = @"
//        //SELECT DISTINCT s.*, t.*
//        //FROM Schedules s
//        //INNER JOIN Tenants t ON s.TenantID = t.TenantID
//        //LEFT JOIN ScheduleGroupMembers sgm ON s.ScheduleID = sgm.ScheduleID
//        //LEFT JOIN UserGroupAccess uga ON sgm.GroupID = uga.GroupID AND uga.Username = @Username
//        //WHERE s.IsActive = 1
//        //    AND (@TenantID IS NULL OR s.TenantID = @TenantID)
//        //    AND (
//        //        -- User has access to a group containing this schedule
//        //        uga.Username IS NOT NULL
//        //        OR
//        //        -- Schedule is ungrouped AND user has ungrouped access
//        //        (sgm.GroupID IS NULL AND EXISTS (
//        //            SELECT 1 FROM UserGroupAccess 
//        //            WHERE Username = @Username AND GroupID = -1
//        //        ))
//        //    )
//        //ORDER BY s.ScheduleName";

//        //    var schedules = await conn.QueryAsync<Schedule, Tenant, Schedule>(
//        //        sql,
//        //        (schedule, tenant) =>
//        //        {
//        //            schedule.Tenant = tenant;
//        //            return schedule;
//        //        },
//        //        new { Username = username, TenantID = tenantId },
//        //        splitOn: "TenantID"
//        //    );

//        //    return schedules.ToList();
//        //}

//        /// <summary>
//        /// Get schedules that are not in any group
//        /// </summary>
//        public async Task<List<Schedule>> GetUngroupedSchedulesAsync(int? tenantId = null)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//        SELECT s.*, t.*
//        FROM Schedules s
//        INNER JOIN Tenants t ON s.TenantID = t.TenantID
//        WHERE (@TenantID IS NULL OR s.TenantID = @TenantID)
//            AND s.IsActive = 1
//            AND NOT EXISTS (
//                SELECT 1 FROM ScheduleGroupMembers sgm 
//                WHERE sgm.ScheduleID = s.ScheduleID
//            )
//        ORDER BY s.ScheduleName";

//            var schedules = await conn.QueryAsync<Schedule, Tenant, Schedule>(
//                sql,
//                (schedule, tenant) =>
//                {
//                    schedule.Tenant = tenant;
//                    return schedule;
//                },
//                new { TenantID = tenantId },
//                splitOn: "TenantID"
//            );

//            return schedules.ToList();
//        }

//        /// <summary>
//        /// Get groups user has access to (excluding the virtual Ungrouped group)
//        /// </summary>
//        public async Task<List<ScheduleGroup>> GetUserAccessibleGroupsAsync(string username)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//        SELECT g.*, COUNT(DISTINCT m.ScheduleID) AS ScheduleCount
//        FROM ScheduleGroups g
//        INNER JOIN UserGroupAccess u ON g.GroupID = u.GroupID
//        LEFT JOIN ScheduleGroupMembers m ON g.GroupID = m.GroupID
//        WHERE g.IsActive = 1 AND u.Username = @Username
//        GROUP BY g.GroupID, g.GroupName, g.Description, g.IsActive, g.CreatedDate, g.CreatedBy
//        ORDER BY g.GroupName";

//            var groups = await conn.QueryAsync<ScheduleGroup>(sql, new { Username = username });
//            return groups.ToList();
//        }

//        /// <summary>
//        /// Check if user can access a specific schedule
//        /// </summary>
//        public async Task<bool> CanUserAccessScheduleAsync(string username, int scheduleId)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//        SELECT COUNT(*)
//        FROM Schedules s
//        LEFT JOIN ScheduleGroupMembers sgm ON s.ScheduleID = sgm.ScheduleID
//        LEFT JOIN UserGroupAccess uga ON sgm.GroupID = uga.GroupID
//        WHERE s.ScheduleID = @ScheduleID
//            AND s.IsActive = 1
//            AND (
//                -- User has access via group
//                uga.Username = @Username
//                OR
//                -- Schedule is ungrouped AND user has ungrouped access
//                (sgm.GroupID IS NULL AND EXISTS (
//                    SELECT 1 FROM UserGroupAccess 
//                    WHERE Username = @Username AND GroupID = -1
//                ))
//            )";

//            var count = await conn.ExecuteScalarAsync<int>(sql, new { ScheduleID = scheduleId, Username = username });
//            return count > 0;
//        }

//        /// <summary>
//        /// Check if user can edit a specific schedule
//        /// </summary>
//        public async Task<bool> CanUserEditScheduleAsync(string username, int scheduleId)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//        SELECT COUNT(*)
//        FROM Schedules s
//        LEFT JOIN ScheduleGroupMembers sgm ON s.ScheduleID = sgm.ScheduleID
//        LEFT JOIN UserGroupAccess uga ON sgm.GroupID = uga.GroupID
//        WHERE s.ScheduleID = @ScheduleID
//            AND s.IsActive = 1
//            AND (
//                -- User has edit access via group
//                (uga.Username = @Username AND uga.AccessLevel IN ('Edit', 'Admin'))
//                OR
//                -- Schedule is ungrouped AND user has ungrouped edit access
//                (sgm.GroupID IS NULL AND EXISTS (
//                    SELECT 1 FROM UserGroupAccess 
//                    WHERE Username = @Username 
//                        AND GroupID = -1 
//                        AND AccessLevel IN ('Edit', 'Admin')
//                ))
//            )";

//            var count = await conn.ExecuteScalarAsync<int>(sql, new { ScheduleID = scheduleId, Username = username });
//            return count > 0;
//        }






//        //public async Task<bool> SaveOpeningHoursAsync(int scheduleId, List<OpeningHours> hours)
//        //{
//        //    using var conn = CreateConnection();

//        //    // Delete existing and insert new
//        //    await conn.ExecuteAsync("DELETE FROM OpeningHours WHERE ScheduleID = @ScheduleID", new { ScheduleID = scheduleId });

//        //    var sql = @"
//        //        INSERT INTO OpeningHours (ScheduleID, DayOfWeek, Period1_StartTime, Period1_EndTime, Period2_StartTime, Period2_EndTime, IsClosed)
//        //        VALUES (@ScheduleID, @DayOfWeek, @Period1_StartTime, @Period1_EndTime, @Period2_StartTime, @Period2_EndTime, @IsClosed)";

//        //    await conn.ExecuteAsync(sql, hours);
//        //    return true;
//        //}

//        // Get exceptions
//        public async Task<List<ScheduleException>> GetExceptionsAsync(int scheduleId, DateTime? startDate = null, DateTime? endDate = null)
//        {
//            using var conn = CreateConnection();

//            startDate ??= DateTime.Now.AddMonths(-1);
//            endDate ??= DateTime.Now.AddMonths(6);

//            var sql = @"
//        SELECT *
//        FROM ScheduleExceptions
//        WHERE ScheduleID = @ScheduleID
//            AND EndDateTime >= @StartDate
//            AND StartDateTime <= @EndDate
//        ORDER BY StartDateTime";

//            var exceptions = await conn.QueryAsync<ScheduleException>(sql, new
//            {
//                ScheduleID = scheduleId,
//                StartDate = startDate,
//                EndDate = endDate
//            });

//            return exceptions.ToList();
//        }

//        // Get exception by ID
//        public async Task<ScheduleException?> GetExceptionByIdAsync(int exceptionId)
//        {
//            using var conn = CreateConnection();

//            var sql = "SELECT * FROM ScheduleExceptions WHERE ExceptionID = @ExceptionID";
//            return await conn.QueryFirstOrDefaultAsync<ScheduleException>(sql, new { ExceptionID = exceptionId });
//        }

//        // Create exception
//        public async Task<int> CreateExceptionAsync(ScheduleException exception)
//        {
//            using var conn = CreateConnection();
//            var sql = @"
//                INSERT INTO ScheduleExceptions (
//                    ScheduleID, ExceptionName, StartDateTime, EndDateTime, ExceptionType, Status,
//                    ClosedMessagePrompt, ClosedMessageAudioFile, RedirectToNumber, ClearCall, 
//                    IsRecurring, RecurrencePattern, RecurrenceGroupID,
//                    IsActive, CreatedDate, ModifiedDate, CreatedBy
//                )
//                VALUES (
//                    @ScheduleID, @ExceptionName, @StartDateTime, @EndDateTime, @ExceptionType, @Status,
//                    @ClosedMessagePrompt, @ClosedMessageAudioFile, @RedirectToNumber, @ClearCall,
//                    @IsRecurring, @RecurrencePattern, @RecurrenceGroupID,
//                    @IsActive, GETDATE(), GETDATE(), @CreatedBy
//                );
//                SELECT CAST(SCOPE_IDENTITY() as int);";
//            //    var sql = @"
//            //INSERT INTO ScheduleExceptions (
//            //    ScheduleID, ExceptionName, StartDateTime, EndDateTime, ExceptionType, Status,
//            //    ClosedMessagePrompt, ClosedMessageAudioFile, RedirectToNumber, ClearCall, IsRecurring, RecurrencePattern,
//            //    IsActive, CreatedDate, ModifiedDate, CreatedBy
//            //)
//            //VALUES (
//            //    @ScheduleID, @ExceptionName, @StartDateTime, @EndDateTime, @ExceptionType, @Status,
//            //    @ClosedMessagePrompt, @ClosedMessageAudioFile, @RedirectToNumber, @ClearCall, @IsRecurring, @RecurrencePattern,
//            //    @IsActive, GETDATE(), GETDATE(), @CreatedBy
//            //);
//            //SELECT CAST(SCOPE_IDENTITY() as int);";

//            return await conn.ExecuteScalarAsync<int>(sql, exception);
//        }

//        // Update exception
//        public async Task<bool> UpdateExceptionAsync(ScheduleException exception)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//        UPDATE ScheduleExceptions
//        SET ExceptionName = @ExceptionName,
//            StartDateTime = @StartDateTime,
//            EndDateTime = @EndDateTime,
//            ExceptionType = @ExceptionType,
//            Status = @Status,
//            ClosedMessagePrompt = @ClosedMessagePrompt,
//            ClosedMessageAudioFile = @ClosedMessageAudioFile,
//            RedirectToNumber = @RedirectToNumber,
//            ClearCall = @ClearCall,
//            IsRecurring = @IsRecurring,
//            RecurrencePattern = @RecurrencePattern,
//            ModifiedDate = GETDATE(),
//            ModifiedBy = @ModifiedBy
//        WHERE ExceptionID = @ExceptionID";

//            var rows = await conn.ExecuteAsync(sql, exception);
//            return rows > 0;
//        }

//        // Delete entire recurring series
//        public async Task<bool> DeleteRecurringSeriesAsync(Guid recurrenceGroupId)
//        {
//            using var conn = CreateConnection();

//            var sql = "UPDATE ScheduleExceptions SET IsActive = 0 WHERE RecurrenceGroupID = @RecurrenceGroupID";
//            var rows = await conn.ExecuteAsync(sql, new { RecurrenceGroupID = recurrenceGroupId });
//            return rows > 0;
//        }

//        // Get count of exceptions in a series
//        public async Task<int> GetRecurringSeriesCountAsync(Guid recurrenceGroupId)
//        {
//            using var conn = CreateConnection();

//            var sql = "SELECT COUNT(*) FROM ScheduleExceptions WHERE RecurrenceGroupID = @RecurrenceGroupID AND IsActive = 1";
//            return await conn.ExecuteScalarAsync<int>(sql, new { RecurrenceGroupID = recurrenceGroupId });
//        }

//        // Delete exception
//        public async Task<bool> DeleteExceptionAsync(int exceptionId)
//        {
//            using var conn = CreateConnection();

//            var sql = "UPDATE ScheduleExceptions SET IsActive = 0 WHERE ExceptionID = @ExceptionID";
//            var rows = await conn.ExecuteAsync(sql, new { ExceptionID = exceptionId });
//            return rows > 0;
//        }

//        // Get schedule status
//        public async Task<ScheduleStatusResult> GetScheduleStatusAsync(int scheduleId, DateTime? checkDateTime = null)
//        {
//            using var conn = CreateConnection();

//            var result = await conn.QueryFirstOrDefaultAsync<ScheduleStatusResult>(
//                "usp_GetScheduleStatus",
//                new { ScheduleID = scheduleId, CheckDateTime = checkDateTime },
//                commandType: CommandType.StoredProcedure
//            );

//            return result ?? new ScheduleStatusResult();
//        }

//        // Get all tenants
//        public async Task<List<Tenant>> GetAllTenantsAsync()
//        {
//            using var conn = CreateConnection();

//            var sql = "SELECT * FROM Tenants WHERE IsActive = 1 ORDER BY TenantName";
//            var tenants = await conn.QueryAsync<Tenant>(sql);
//            return tenants.ToList();
//        }

//        // Get all groups
//        public async Task<List<ScheduleGroup>> GetAllGroupsAsync()
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//        SELECT g.*, COUNT(m.ScheduleID) AS ScheduleCount
//        FROM ScheduleGroups g
//        LEFT JOIN ScheduleGroupMembers m ON g.GroupID = m.GroupID
//        WHERE g.IsActive = 1
//        GROUP BY g.GroupID, g.GroupName, g.Description, g.IsActive, g.CreatedDate, g.CreatedBy
//        ORDER BY g.GroupName";

//            var groups = await conn.QueryAsync<ScheduleGroup>(sql);
//            return groups.ToList();
//        }

//        // Get group by ID with schedules
//        public async Task<ScheduleGroup?> GetGroupByIdAsync(int groupId)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//        SELECT * FROM ScheduleGroups WHERE GroupID = @GroupID";

//            var group = await conn.QueryFirstOrDefaultAsync<ScheduleGroup>(sql, new { GroupID = groupId });

//            if (group != null)
//            {
//                group.Schedules = (await GetSchedulesInGroupAsync(groupId)).ToList();
//            }

//            return group;
//        }

//        // Create group
//        public async Task<int> CreateGroupAsync(ScheduleGroup group)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//        INSERT INTO ScheduleGroups (GroupName, Description, IsActive, CreatedDate, CreatedBy)
//        VALUES (@GroupName, @Description, @IsActive, GETDATE(), @CreatedBy);
//        SELECT CAST(SCOPE_IDENTITY() as int);";

//            return await conn.ExecuteScalarAsync<int>(sql, group);
//        }

//        // Update group
//        public async Task<bool> UpdateGroupAsync(ScheduleGroup group)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//        UPDATE ScheduleGroups
//        SET GroupName = @GroupName,
//            Description = @Description,
//            IsActive = @IsActive
//        WHERE GroupID = @GroupID";

//            var rows = await conn.ExecuteAsync(sql, group);
//            return rows > 0;
//        }

//        // Delete group
//        public async Task<bool> DeleteGroupAsync(int groupId)
//        {
//            using var conn = CreateConnection();

//            var sql = "UPDATE ScheduleGroups SET IsActive = 0 WHERE GroupID = @GroupID";
//            var rows = await conn.ExecuteAsync(sql, new { GroupID = groupId });
//            return rows > 0;
//        }

//        // Get schedules in group
//        public async Task<List<Schedule>> GetSchedulesInGroupAsync(int groupId)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//        SELECT s.*, t.*
//        FROM Schedules s
//        INNER JOIN Tenants t ON s.TenantID = t.TenantID
//        INNER JOIN ScheduleGroupMembers m ON s.ScheduleID = m.ScheduleID
//        WHERE m.GroupID = @GroupID
//            AND s.IsActive = 1
//        ORDER BY s.ScheduleName";

//            var schedules = await conn.QueryAsync<Schedule, Tenant, Schedule>(
//                sql,
//                (schedule, tenant) =>
//                {
//                    schedule.Tenant = tenant;
//                    return schedule;
//                },
//                new { GroupID = groupId },
//                splitOn: "TenantID"
//            );

//            return schedules.ToList();
//        }

//        // Add schedule to group
//        public async Task<bool> AddScheduleToGroupAsync(int groupId, int scheduleId, string addedBy)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//        IF NOT EXISTS (SELECT 1 FROM ScheduleGroupMembers WHERE GroupID = @GroupID AND ScheduleID = @ScheduleID)
//        BEGIN
//            INSERT INTO ScheduleGroupMembers (GroupID, ScheduleID, AddedDate, AddedBy)
//            VALUES (@GroupID, @ScheduleID, GETDATE(), @AddedBy);
//        END";

//            await conn.ExecuteAsync(sql, new { GroupID = groupId, ScheduleID = scheduleId, AddedBy = addedBy });
//            return true;
//        }

//        // Remove schedule from group
//        public async Task<bool> RemoveScheduleFromGroupAsync(int groupId, int scheduleId)
//        {
//            using var conn = CreateConnection();

//            var sql = "DELETE FROM ScheduleGroupMembers WHERE GroupID = @GroupID AND ScheduleID = @ScheduleID";
//            var rows = await conn.ExecuteAsync(sql, new { GroupID = groupId, ScheduleID = scheduleId });
//            return rows > 0;
//        }

//        // Get user accessible groups
//        //public async Task<List<ScheduleGroup>> GetUserAccessibleGroupsAsync(string username)
//        //{
//        //    using var conn = CreateConnection();

//        //    var sql = @"
//        //SELECT g.*, COUNT(m.ScheduleID) AS ScheduleCount
//        //FROM ScheduleGroups g
//        //INNER JOIN UserGroupAccess u ON g.GroupID = u.GroupID
//        //LEFT JOIN ScheduleGroupMembers m ON g.GroupID = m.GroupID
//        //WHERE g.IsActive = 1 AND u.Username = @Username
//        //GROUP BY g.GroupID, g.GroupName, g.Description, g.IsActive, g.CreatedDate, g.CreatedBy
//        //ORDER BY g.GroupName";

//        //    var groups = await conn.QueryAsync<ScheduleGroup>(sql, new { Username = username });
//        //    return groups.ToList();
//        //}

//        // Get user accessible schedules
//        // Remove the duplicate GetUserAccessibleSchedulesAsync(string username) method
//        // and keep only this overloaded version that handles both cases:

//        /// <summary>
//        /// Get schedules that user has access to based on group membership
//        /// Admins see all schedules
//        /// </summary>
//        public async Task<List<Schedule>> GetUserAccessibleSchedulesAsync(string username, int? tenantId = null)
//        {
//            using var conn = CreateConnection();

//            // This query returns:
//            // 1. Schedules from groups the user has access to
//            // 2. Schedules not in any group IF user has "Ungrouped" access
//            var sql = @"
//        SELECT DISTINCT s.*, t.TenantName, t.TenantCode, t.IsActive as TenantIsActive
//        FROM Schedules s
//        INNER JOIN Tenants t ON s.TenantID = t.TenantID
//        LEFT JOIN ScheduleGroupMembers sgm ON s.ScheduleID = sgm.ScheduleID
//        LEFT JOIN UserGroupAccess uga ON sgm.GroupID = uga.GroupID AND uga.Username = @Username
//        WHERE (@TenantID IS NULL OR s.TenantID = @TenantID)
//            AND s.IsActive = 1
//            AND (
//                uga.Username IS NOT NULL
//                OR
//                (sgm.GroupID IS NULL AND EXISTS (
//                    SELECT 1 FROM UserGroupAccess 
//                    WHERE Username = @Username AND GroupID = -1
//                ))
//            )
//        ORDER BY s.ScheduleName";

//            var schedules = await conn.QueryAsync<Schedule, Tenant, Schedule>(
//                sql,
//                (schedule, tenant) =>
//                {
//                    schedule.Tenant = tenant;
//                    return schedule;
//                },
//                new { Username = username, TenantID = tenantId },
//                splitOn: "TenantName"
//            );

//            return schedules.ToList();
//        }

//        // Overload without tenant parameter - calls the main method
//        public async Task<List<Schedule>> GetUserAccessibleSchedulesAsync(string username)
//        {
//            return await GetUserAccessibleSchedulesAsync(username, null);
//        }

//        // Grant user access
//        public async Task<bool> GrantUserAccessAsync(string username, int groupId, string accessLevel, string grantedBy)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//        IF EXISTS (SELECT 1 FROM UserGroupAccess WHERE Username = @Username AND GroupID = @GroupID)
//        BEGIN
//            UPDATE UserGroupAccess 
//            SET AccessLevel = @AccessLevel
//            WHERE Username = @Username AND GroupID = @GroupID;
//        END
//        ELSE
//        BEGIN
//            INSERT INTO UserGroupAccess (Username, GroupID, AccessLevel, GrantedDate, GrantedBy)
//            VALUES (@Username, @GroupID, @AccessLevel, GETDATE(), @GrantedBy);
//        END";

//            await conn.ExecuteAsync(sql, new { Username = username, GroupID = groupId, AccessLevel = accessLevel, GrantedBy = grantedBy });
//            return true;
//        }

//        // Revoke user access
//        public async Task<bool> RevokeUserAccessAsync(string username, int groupId)
//        {
//            using var conn = CreateConnection();

//            var sql = "DELETE FROM UserGroupAccess WHERE Username = @Username AND GroupID = @GroupID";
//            var rows = await conn.ExecuteAsync(sql, new { Username = username, GroupID = groupId });
//            return rows > 0;
//        }

//        // Get user access level
//        public async Task<string?> GetUserAccessLevelAsync(string username, int groupId)
//        {
//            using var conn = CreateConnection();

//            var sql = "SELECT AccessLevel FROM UserGroupAccess WHERE Username = @Username AND GroupID = @GroupID";
//            return await conn.QueryFirstOrDefaultAsync<string>(sql, new { Username = username, GroupID = groupId });
//        }
//    }
//}



//using Dapper;
//using Microsoft.Data.SqlClient;
//using SchedulerWeb.Models;
//using SchedulerWeb.Models.ViewModels;
//using System.Data;

//namespace SchedulerWeb.Data
//{
//    public class ScheduleRepository : IScheduleRepository
//    {
//        private readonly string _connectionString;

//        public ScheduleRepository(IConfiguration configuration)
//        {
//            _connectionString = configuration.GetConnectionString("DefaultConnection")
//                ?? throw new ArgumentNullException("Connection string not found");
//        }

//        private IDbConnection CreateConnection() => new SqlConnection(_connectionString);

//        // Get all schedules
//        public async Task<IEnumerable<Schedule>> GetAllSchedulesAsync(int? tenantId = null)
//        {
//            var sql = @"
//        SELECT s.*, t.TenantName, t.TenantCode, t.IsActive as TenantIsActive
//        FROM Schedules s
//        INNER JOIN Tenants t ON s.TenantID = t.TenantID
//        WHERE (@TenantID IS NULL OR s.TenantID = @TenantID)
//            AND s.IsActive = 1
//        ORDER BY t.TenantName, s.ScheduleName";

//            using var connection = new SqlConnection(_connectionString);
//            var schedules = await connection.QueryAsync<Schedule, Tenant, Schedule>(
//                sql,
//                (schedule, tenant) =>
//                {
//                    schedule.Tenant = tenant;
//                    return schedule;
//                },
//                new { TenantID = tenantId },
//                splitOn: "TenantName"
//            );

//            return schedules;
//        }
//        //public async Task<List<Schedule>> GetAllSchedulesAsync(int? tenantId = null)
//        //{
//        //    using var conn = CreateConnection();

//        //    var sql = @"
//        //        SELECT s.*, t.*
//        //        FROM Schedules s
//        //        INNER JOIN Tenants t ON s.TenantID = t.TenantID
//        //        WHERE s.IsActive = 1
//        //            AND (@TenantID IS NULL OR s.TenantID = @TenantID)
//        //        ORDER BY s.ScheduleName";

//        //    var schedules = await conn.QueryAsync<Schedule, Tenant, Schedule>(
//        //        sql,
//        //        (schedule, tenant) =>
//        //        {
//        //            schedule.Tenant = tenant;
//        //            return schedule;
//        //        },
//        //        new { TenantID = tenantId },
//        //        splitOn: "TenantID"
//        //    );

//        //    return schedules.ToList();
//        //}


//        // Add these methods to the existing ScheduleRepository class

//        // Get all user access for a specific group (with user details)
//        public async Task<List<UserGroupAccessItem>> GetGroupUserAccessAsync(int groupId)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//        SELECT 
//            uga.AccessID,
//            uga.Username,
//            uga.GroupID,
//            uga.AccessLevel,
//            uga.GrantedDate,
//            uga.GrantedBy,
//            sg.GroupName,
//            u.DisplayName
//        FROM UserGroupAccess uga
//        INNER JOIN ScheduleGroups sg ON uga.GroupID = sg.GroupID
//        LEFT JOIN Users u ON uga.Username = u.Username
//        WHERE uga.GroupID = @GroupID
//        ORDER BY uga.Username";

//            var result = await conn.QueryAsync<UserGroupAccessItem>(sql, new { GroupID = groupId });
//            return result.ToList();
//        }

//        // Check if user has any access to a group
//        public async Task<bool> HasUserGroupAccessAsync(string username, int groupId)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//        SELECT COUNT(*) 
//        FROM UserGroupAccess 
//        WHERE Username = @Username AND GroupID = @GroupID";

//            var count = await conn.ExecuteScalarAsync<int>(sql, new { Username = username, GroupID = groupId });
//            return count > 0;
//        }

//        // Get user's access level for a group
//        public async Task<string?> GetUserGroupAccessLevelAsync(string username, int groupId)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//        SELECT AccessLevel 
//        FROM UserGroupAccess 
//        WHERE Username = @Username AND GroupID = @GroupID";

//            return await conn.QueryFirstOrDefaultAsync<string>(sql, new { Username = username, GroupID = groupId });
//        }

//        // Get schedule by ID
//        public async Task<Schedule?> GetScheduleByIdAsync(int scheduleId)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//                SELECT s.*, t.*
//                FROM Schedules s
//                INNER JOIN Tenants t ON s.TenantID = t.TenantID
//                WHERE s.ScheduleID = @ScheduleID";

//            var schedules = await conn.QueryAsync<Schedule, Tenant, Schedule>(
//                sql,
//                (schedule, tenant) =>
//                {
//                    schedule.Tenant = tenant;
//                    return schedule;
//                },
//                new { ScheduleID = scheduleId },
//                splitOn: "TenantID"
//            );

//            return schedules.FirstOrDefault();
//        }

//        // Create schedule
//        public async Task<int> CreateScheduleAsync(Schedule schedule)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//                INSERT INTO Schedules (TenantID, ScheduleName, Description, TimeZone, IsActive, CreatedDate, ModifiedDate, CreatedBy)
//                VALUES (@TenantID, @ScheduleName, @Description, @TimeZone, @IsActive, GETDATE(), GETDATE(), @CreatedBy);
//                SELECT CAST(SCOPE_IDENTITY() as int);";

//            return await conn.ExecuteScalarAsync<int>(sql, schedule);
//        }

//        // Update schedule
//        public async Task<bool> UpdateScheduleAsync(Schedule schedule)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//                UPDATE Schedules
//                SET ScheduleName = @ScheduleName,
//                    Description = @Description,
//                    TimeZone = @TimeZone,
//                    IsActive = @IsActive,
//                    ModifiedDate = GETDATE(),
//                    ModifiedBy = @ModifiedBy
//                WHERE ScheduleID = @ScheduleID";

//            var rows = await conn.ExecuteAsync(sql, schedule);
//            return rows > 0;
//        }

//        // Delete schedule
//        public async Task<bool> DeleteScheduleAsync(int scheduleId)
//        {
//            using var conn = CreateConnection();

//            var sql = "UPDATE Schedules SET IsActive = 0 WHERE ScheduleID = @ScheduleID";
//            var rows = await conn.ExecuteAsync(sql, new { ScheduleID = scheduleId });
//            return rows > 0;
//        }

//        // Get opening hours
//        public async Task<List<OpeningHours>> GetOpeningHoursAsync(int scheduleId)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//                SELECT *
//                FROM OpeningHours
//                WHERE ScheduleID = @ScheduleID
//                ORDER BY DayOfWeek";

//            var hours = await conn.QueryAsync<OpeningHours>(sql, new { ScheduleID = scheduleId });
//            return hours.ToList();
//        }

//        // Save opening hours
//        // Save opening hours
//        public async Task<bool> SaveOpeningHoursAsync(int scheduleId, List<OpeningHours> hours)
//        {
//            using var conn = CreateConnection();

//            // Delete existing and insert new
//            await conn.ExecuteAsync("DELETE FROM OpeningHours WHERE ScheduleID = @ScheduleID", new { ScheduleID = scheduleId });

//            var sql = @"
//        INSERT INTO OpeningHours (
//            ScheduleID, 
//            DayOfWeek, 
//            Period1_StartTime, 
//            Period1_EndTime, 
//            Period2_StartTime, 
//            Period2_EndTime, 
//            IsClosed,
//            ClosedMessagePrompt,
//            ClosedMessageAudioFile,
//            RedirectToNumber
//        )
//        VALUES (
//            @ScheduleID, 
//            @DayOfWeek, 
//            @Period1_StartTime, 
//            @Period1_EndTime, 
//            @Period2_StartTime, 
//            @Period2_EndTime, 
//            @IsClosed,
//            @ClosedMessagePrompt,
//            @ClosedMessageAudioFile,
//            @RedirectToNumber
//        )";

//            await conn.ExecuteAsync(sql, hours);
//            return true;
//        }


//        public async Task<Tenant?> GetTenantByIdAsync(int tenantId)
//        {
//            var sql = "SELECT * FROM Tenants WHERE TenantID = @TenantID";

//            using var connection = new SqlConnection(_connectionString);
//            return await connection.QueryFirstOrDefaultAsync<Tenant>(sql, new { TenantID = tenantId });
//        }

//        public async Task DeleteRecurringExceptionsAsync(Guid recurrenceGroupId)
//        {
//            var sql = "DELETE FROM ScheduleExceptions WHERE RecurrenceGroupID = @RecurrenceGroupID";

//            using var connection = new SqlConnection(_connectionString);
//            await connection.ExecuteAsync(sql, new { RecurrenceGroupID = recurrenceGroupId });
//        }

//        // Add these methods to the existing ScheduleRepository class

//        /// <summary>
//        /// Get schedules that user has access to based on group membership
//        /// Admins see all schedules
//        /// </summary>
//        //public async Task<List<Schedule>> GetUserAccessibleSchedulesAsync(string username, int? tenantId = null)
//        //{
//        //    using var conn = CreateConnection();

//        //    // This query returns:
//        //    // 1. Schedules from groups the user has access to
//        //    // 2. Schedules not in any group IF user has "Ungrouped" access
//        //    var sql = @"
//        //SELECT DISTINCT s.*, t.*
//        //FROM Schedules s
//        //INNER JOIN Tenants t ON s.TenantID = t.TenantID
//        //LEFT JOIN ScheduleGroupMembers sgm ON s.ScheduleID = sgm.ScheduleID
//        //LEFT JOIN UserGroupAccess uga ON sgm.GroupID = uga.GroupID AND uga.Username = @Username
//        //WHERE s.IsActive = 1
//        //    AND (@TenantID IS NULL OR s.TenantID = @TenantID)
//        //    AND (
//        //        -- User has access to a group containing this schedule
//        //        uga.Username IS NOT NULL
//        //        OR
//        //        -- Schedule is ungrouped AND user has ungrouped access
//        //        (sgm.GroupID IS NULL AND EXISTS (
//        //            SELECT 1 FROM UserGroupAccess 
//        //            WHERE Username = @Username AND GroupID = -1
//        //        ))
//        //    )
//        //ORDER BY s.ScheduleName";

//        //    var schedules = await conn.QueryAsync<Schedule, Tenant, Schedule>(
//        //        sql,
//        //        (schedule, tenant) =>
//        //        {
//        //            schedule.Tenant = tenant;
//        //            return schedule;
//        //        },
//        //        new { Username = username, TenantID = tenantId },
//        //        splitOn: "TenantID"
//        //    );

//        //    return schedules.ToList();
//        //}

//        /// <summary>
//        /// Get schedules that are not in any group
//        /// </summary>
//        public async Task<List<Schedule>> GetUngroupedSchedulesAsync(int? tenantId = null)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//        SELECT s.*, t.*
//        FROM Schedules s
//        INNER JOIN Tenants t ON s.TenantID = t.TenantID
//        WHERE (@TenantID IS NULL OR s.TenantID = @TenantID)
//            AND NOT EXISTS (
//                SELECT 1 FROM ScheduleGroupMembers sgm 
//                WHERE sgm.ScheduleID = s.ScheduleID
//            )
//        ORDER BY s.ScheduleName";

//            var schedules = await conn.QueryAsync<Schedule, Tenant, Schedule>(
//                sql,
//                (schedule, tenant) =>
//                {
//                    schedule.Tenant = tenant;
//                    return schedule;
//                },
//                new { TenantID = tenantId },
//                splitOn: "TenantID"
//            );

//            return schedules.ToList();
//        }

//        /// <summary>
//        /// Get groups user has access to (excluding the virtual Ungrouped group)
//        /// </summary>
//        public async Task<List<ScheduleGroup>> GetUserAccessibleGroupsAsync(string username)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//        SELECT g.*, COUNT(DISTINCT m.ScheduleID) AS ScheduleCount
//        FROM ScheduleGroups g
//        INNER JOIN UserGroupAccess u ON g.GroupID = u.GroupID
//        LEFT JOIN ScheduleGroupMembers m ON g.GroupID = m.GroupID
//        WHERE g.IsActive = 1 AND u.Username = @Username
//        GROUP BY g.GroupID, g.GroupName, g.Description, g.IsActive, g.CreatedDate, g.CreatedBy
//        ORDER BY g.GroupName";

//            var groups = await conn.QueryAsync<ScheduleGroup>(sql, new { Username = username });
//            return groups.ToList();
//        }

//        /// <summary>
//        /// Check if user can access a specific schedule
//        /// </summary>
//        public async Task<bool> CanUserAccessScheduleAsync(string username, int scheduleId)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//        SELECT COUNT(*)
//        FROM Schedules s
//        LEFT JOIN ScheduleGroupMembers sgm ON s.ScheduleID = sgm.ScheduleID
//        LEFT JOIN UserGroupAccess uga ON sgm.GroupID = uga.GroupID
//        WHERE s.ScheduleID = @ScheduleID
//            AND (
//                -- User has access via group
//                uga.Username = @Username
//                OR
//                -- Schedule is ungrouped AND user has ungrouped access
//                (sgm.GroupID IS NULL AND EXISTS (
//                    SELECT 1 FROM UserGroupAccess 
//                    WHERE Username = @Username AND GroupID = -1
//                ))
//            )";

//            var count = await conn.ExecuteScalarAsync<int>(sql, new { ScheduleID = scheduleId, Username = username });
//            return count > 0;
//        }

//        /// <summary>
//        /// Check if user can edit a specific schedule
//        /// </summary>
//        public async Task<bool> CanUserEditScheduleAsync(string username, int scheduleId)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//        SELECT COUNT(*)
//        FROM Schedules s
//        LEFT JOIN ScheduleGroupMembers sgm ON s.ScheduleID = sgm.ScheduleID
//        LEFT JOIN UserGroupAccess uga ON sgm.GroupID = uga.GroupID
//        WHERE s.ScheduleID = @ScheduleID
//            AND (
//                -- User has edit access via group
//                (uga.Username = @Username AND uga.AccessLevel IN ('Edit', 'Admin'))
//                OR
//                -- Schedule is ungrouped AND user has ungrouped edit access
//                (sgm.GroupID IS NULL AND EXISTS (
//                    SELECT 1 FROM UserGroupAccess 
//                    WHERE Username = @Username 
//                        AND GroupID = -1 
//                        AND AccessLevel IN ('Edit', 'Admin')
//                ))
//            )";

//            var count = await conn.ExecuteScalarAsync<int>(sql, new { ScheduleID = scheduleId, Username = username });
//            return count > 0;
//        }






//        //public async Task<bool> SaveOpeningHoursAsync(int scheduleId, List<OpeningHours> hours)
//        //{
//        //    using var conn = CreateConnection();

//        //    // Delete existing and insert new
//        //    await conn.ExecuteAsync("DELETE FROM OpeningHours WHERE ScheduleID = @ScheduleID", new { ScheduleID = scheduleId });

//        //    var sql = @"
//        //        INSERT INTO OpeningHours (ScheduleID, DayOfWeek, Period1_StartTime, Period1_EndTime, Period2_StartTime, Period2_EndTime, IsClosed)
//        //        VALUES (@ScheduleID, @DayOfWeek, @Period1_StartTime, @Period1_EndTime, @Period2_StartTime, @Period2_EndTime, @IsClosed)";

//        //    await conn.ExecuteAsync(sql, hours);
//        //    return true;
//        //}

//        // Get exceptions
//        public async Task<List<ScheduleException>> GetExceptionsAsync(int scheduleId, DateTime? startDate = null, DateTime? endDate = null)
//        {
//            using var conn = CreateConnection();

//            startDate ??= DateTime.Now.AddMonths(-1);
//            endDate ??= DateTime.Now.AddMonths(6);

//            var sql = @"
//        SELECT *
//        FROM ScheduleExceptions
//        WHERE ScheduleID = @ScheduleID
//            AND EndDateTime >= @StartDate
//            AND StartDateTime <= @EndDate
//        ORDER BY StartDateTime";

//            var exceptions = await conn.QueryAsync<ScheduleException>(sql, new
//            {
//                ScheduleID = scheduleId,
//                StartDate = startDate,
//                EndDate = endDate
//            });

//            return exceptions.ToList();
//        }

//        // Get exception by ID
//        public async Task<ScheduleException?> GetExceptionByIdAsync(int exceptionId)
//        {
//            using var conn = CreateConnection();

//            var sql = "SELECT * FROM ScheduleExceptions WHERE ExceptionID = @ExceptionID";
//            return await conn.QueryFirstOrDefaultAsync<ScheduleException>(sql, new { ExceptionID = exceptionId });
//        }

//        // Create exception
//        public async Task<int> CreateExceptionAsync(ScheduleException exception)
//        {
//            using var conn = CreateConnection();
//            var sql = @"
//                INSERT INTO ScheduleExceptions (
//                    ScheduleID, ExceptionName, StartDateTime, EndDateTime, ExceptionType, Status,
//                    ClosedMessagePrompt, ClosedMessageAudioFile, RedirectToNumber, ClearCall, 
//                    IsRecurring, RecurrencePattern, RecurrenceGroupID,
//                    IsActive, CreatedDate, ModifiedDate, CreatedBy
//                )
//                VALUES (
//                    @ScheduleID, @ExceptionName, @StartDateTime, @EndDateTime, @ExceptionType, @Status,
//                    @ClosedMessagePrompt, @ClosedMessageAudioFile, @RedirectToNumber, @ClearCall,
//                    @IsRecurring, @RecurrencePattern, @RecurrenceGroupID,
//                    @IsActive, GETDATE(), GETDATE(), @CreatedBy
//                );
//                SELECT CAST(SCOPE_IDENTITY() as int);";
//            //    var sql = @"
//            //INSERT INTO ScheduleExceptions (
//            //    ScheduleID, ExceptionName, StartDateTime, EndDateTime, ExceptionType, Status,
//            //    ClosedMessagePrompt, ClosedMessageAudioFile, RedirectToNumber, ClearCall, IsRecurring, RecurrencePattern,
//            //    IsActive, CreatedDate, ModifiedDate, CreatedBy
//            //)
//            //VALUES (
//            //    @ScheduleID, @ExceptionName, @StartDateTime, @EndDateTime, @ExceptionType, @Status,
//            //    @ClosedMessagePrompt, @ClosedMessageAudioFile, @RedirectToNumber, @ClearCall, @IsRecurring, @RecurrencePattern,
//            //    @IsActive, GETDATE(), GETDATE(), @CreatedBy
//            //);
//            //SELECT CAST(SCOPE_IDENTITY() as int);";

//            return await conn.ExecuteScalarAsync<int>(sql, exception);
//        }

//        // Update exception
//        public async Task<bool> UpdateExceptionAsync(ScheduleException exception)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//        UPDATE ScheduleExceptions
//        SET ExceptionName = @ExceptionName,
//            StartDateTime = @StartDateTime,
//            EndDateTime = @EndDateTime,
//            ExceptionType = @ExceptionType,
//            Status = @Status,
//            ClosedMessagePrompt = @ClosedMessagePrompt,
//            ClosedMessageAudioFile = @ClosedMessageAudioFile,
//            RedirectToNumber = @RedirectToNumber,
//            ClearCall = @ClearCall,
//            IsRecurring = @IsRecurring,
//            RecurrencePattern = @RecurrencePattern,
//            ModifiedDate = GETDATE(),
//            ModifiedBy = @ModifiedBy
//        WHERE ExceptionID = @ExceptionID";

//            var rows = await conn.ExecuteAsync(sql, exception);
//            return rows > 0;
//        }

//        // Delete entire recurring series
//        public async Task<bool> DeleteRecurringSeriesAsync(Guid recurrenceGroupId)
//        {
//            using var conn = CreateConnection();

//            var sql = "UPDATE ScheduleExceptions SET IsActive = 0 WHERE RecurrenceGroupID = @RecurrenceGroupID";
//            var rows = await conn.ExecuteAsync(sql, new { RecurrenceGroupID = recurrenceGroupId });
//            return rows > 0;
//        }

//        // Get count of exceptions in a series
//        public async Task<int> GetRecurringSeriesCountAsync(Guid recurrenceGroupId)
//        {
//            using var conn = CreateConnection();

//            var sql = "SELECT COUNT(*) FROM ScheduleExceptions WHERE RecurrenceGroupID = @RecurrenceGroupID AND IsActive = 1";
//            return await conn.ExecuteScalarAsync<int>(sql, new { RecurrenceGroupID = recurrenceGroupId });
//        }

//        // Delete exception
//        public async Task<bool> DeleteExceptionAsync(int exceptionId)
//        {
//            using var conn = CreateConnection();

//            var sql = "UPDATE ScheduleExceptions SET IsActive = 0 WHERE ExceptionID = @ExceptionID";
//            var rows = await conn.ExecuteAsync(sql, new { ExceptionID = exceptionId });
//            return rows > 0;
//        }

//        // Get schedule status
//        public async Task<ScheduleStatusResult> GetScheduleStatusAsync(int scheduleId, DateTime? checkDateTime = null)
//        {
//            using var conn = CreateConnection();

//            var result = await conn.QueryFirstOrDefaultAsync<ScheduleStatusResult>(
//                "usp_GetScheduleStatus",
//                new { ScheduleID = scheduleId, CheckDateTime = checkDateTime },
//                commandType: CommandType.StoredProcedure
//            );

//            return result ?? new ScheduleStatusResult();
//        }

//        // Get all tenants
//        public async Task<List<Tenant>> GetAllTenantsAsync()
//        {
//            using var conn = CreateConnection();

//            var sql = "SELECT * FROM Tenants WHERE IsActive = 1 ORDER BY TenantName";
//            var tenants = await conn.QueryAsync<Tenant>(sql);
//            return tenants.ToList();
//        }

//        // Get all groups
//        public async Task<List<ScheduleGroup>> GetAllGroupsAsync()
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//        SELECT g.*, COUNT(m.ScheduleID) AS ScheduleCount
//        FROM ScheduleGroups g
//        LEFT JOIN ScheduleGroupMembers m ON g.GroupID = m.GroupID
//        WHERE g.IsActive = 1
//        GROUP BY g.GroupID, g.GroupName, g.Description, g.IsActive, g.CreatedDate, g.CreatedBy
//        ORDER BY g.GroupName";

//            var groups = await conn.QueryAsync<ScheduleGroup>(sql);
//            return groups.ToList();
//        }

//        // Get group by ID with schedules
//        public async Task<ScheduleGroup?> GetGroupByIdAsync(int groupId)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//        SELECT * FROM ScheduleGroups WHERE GroupID = @GroupID";

//            var group = await conn.QueryFirstOrDefaultAsync<ScheduleGroup>(sql, new { GroupID = groupId });

//            if (group != null)
//            {
//                group.Schedules = (await GetSchedulesInGroupAsync(groupId)).ToList();
//            }

//            return group;
//        }

//        // Create group
//        public async Task<int> CreateGroupAsync(ScheduleGroup group)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//        INSERT INTO ScheduleGroups (GroupName, Description, IsActive, CreatedDate, CreatedBy)
//        VALUES (@GroupName, @Description, @IsActive, GETDATE(), @CreatedBy);
//        SELECT CAST(SCOPE_IDENTITY() as int);";

//            return await conn.ExecuteScalarAsync<int>(sql, group);
//        }

//        // Update group
//        public async Task<bool> UpdateGroupAsync(ScheduleGroup group)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//        UPDATE ScheduleGroups
//        SET GroupName = @GroupName,
//            Description = @Description,
//            IsActive = @IsActive
//        WHERE GroupID = @GroupID";

//            var rows = await conn.ExecuteAsync(sql, group);
//            return rows > 0;
//        }

//        // Delete group
//        public async Task<bool> DeleteGroupAsync(int groupId)
//        {
//            using var conn = CreateConnection();

//            var sql = "UPDATE ScheduleGroups SET IsActive = 0 WHERE GroupID = @GroupID";
//            var rows = await conn.ExecuteAsync(sql, new { GroupID = groupId });
//            return rows > 0;
//        }

//        // Get schedules in group
//        public async Task<List<Schedule>> GetSchedulesInGroupAsync(int groupId)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//        SELECT s.*, t.*
//        FROM Schedules s
//        INNER JOIN Tenants t ON s.TenantID = t.TenantID
//        INNER JOIN ScheduleGroupMembers m ON s.ScheduleID = m.ScheduleID
//        WHERE m.GroupID = @GroupID
//        ORDER BY s.ScheduleName";

//            var schedules = await conn.QueryAsync<Schedule, Tenant, Schedule>(
//                sql,
//                (schedule, tenant) =>
//                {
//                    schedule.Tenant = tenant;
//                    return schedule;
//                },
//                new { GroupID = groupId },
//                splitOn: "TenantID"
//            );

//            return schedules.ToList();
//        }

//        // Add schedule to group
//        public async Task<bool> AddScheduleToGroupAsync(int groupId, int scheduleId, string addedBy)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//        IF NOT EXISTS (SELECT 1 FROM ScheduleGroupMembers WHERE GroupID = @GroupID AND ScheduleID = @ScheduleID)
//        BEGIN
//            INSERT INTO ScheduleGroupMembers (GroupID, ScheduleID, AddedDate, AddedBy)
//            VALUES (@GroupID, @ScheduleID, GETDATE(), @AddedBy);
//        END";

//            await conn.ExecuteAsync(sql, new { GroupID = groupId, ScheduleID = scheduleId, AddedBy = addedBy });
//            return true;
//        }

//        // Remove schedule from group
//        public async Task<bool> RemoveScheduleFromGroupAsync(int groupId, int scheduleId)
//        {
//            using var conn = CreateConnection();

//            var sql = "DELETE FROM ScheduleGroupMembers WHERE GroupID = @GroupID AND ScheduleID = @ScheduleID";
//            var rows = await conn.ExecuteAsync(sql, new { GroupID = groupId, ScheduleID = scheduleId });
//            return rows > 0;
//        }

//        // Get user accessible groups
//        //public async Task<List<ScheduleGroup>> GetUserAccessibleGroupsAsync(string username)
//        //{
//        //    using var conn = CreateConnection();

//        //    var sql = @"
//        //SELECT g.*, COUNT(m.ScheduleID) AS ScheduleCount
//        //FROM ScheduleGroups g
//        //INNER JOIN UserGroupAccess u ON g.GroupID = u.GroupID
//        //LEFT JOIN ScheduleGroupMembers m ON g.GroupID = m.GroupID
//        //WHERE g.IsActive = 1 AND u.Username = @Username
//        //GROUP BY g.GroupID, g.GroupName, g.Description, g.IsActive, g.CreatedDate, g.CreatedBy
//        //ORDER BY g.GroupName";

//        //    var groups = await conn.QueryAsync<ScheduleGroup>(sql, new { Username = username });
//        //    return groups.ToList();
//        //}

//        // Get user accessible schedules
//        // Remove the duplicate GetUserAccessibleSchedulesAsync(string username) method
//        // and keep only this overloaded version that handles both cases:

//        /// <summary>
//        /// Get schedules that user has access to based on group membership
//        /// Admins see all schedules
//        /// </summary>
//        public async Task<List<Schedule>> GetUserAccessibleSchedulesAsync(string username, int? tenantId = null)
//        {
//            using var conn = CreateConnection();

//            // This query returns:
//            // 1. Schedules from groups the user has access to
//            // 2. Schedules not in any group IF user has "Ungrouped" access
//            var sql = @"
//        SELECT DISTINCT s.*, t.TenantName, t.TenantCode, t.IsActive as TenantIsActive
//        FROM Schedules s
//        INNER JOIN Tenants t ON s.TenantID = t.TenantID
//        LEFT JOIN ScheduleGroupMembers sgm ON s.ScheduleID = sgm.ScheduleID
//        LEFT JOIN UserGroupAccess uga ON sgm.GroupID = uga.GroupID AND uga.Username = @Username
//        WHERE (@TenantID IS NULL OR s.TenantID = @TenantID)
//            AND s.IsActive = 1
//            AND (
//                uga.Username IS NOT NULL
//                OR
//                (sgm.GroupID IS NULL AND EXISTS (
//                    SELECT 1 FROM UserGroupAccess 
//                    WHERE Username = @Username AND GroupID = -1
//                ))
//            )
//        ORDER BY s.ScheduleName";

//            var schedules = await conn.QueryAsync<Schedule, Tenant, Schedule>(
//                sql,
//                (schedule, tenant) =>
//                {
//                    schedule.Tenant = tenant;
//                    return schedule;
//                },
//                new { Username = username, TenantID = tenantId },
//                splitOn: "TenantName"
//            );

//            return schedules.ToList();
//        }

//        // Overload without tenant parameter - calls the main method
//        public async Task<List<Schedule>> GetUserAccessibleSchedulesAsync(string username)
//        {
//            return await GetUserAccessibleSchedulesAsync(username, null);
//        }

//        // Grant user access
//        public async Task<bool> GrantUserAccessAsync(string username, int groupId, string accessLevel, string grantedBy)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//        IF EXISTS (SELECT 1 FROM UserGroupAccess WHERE Username = @Username AND GroupID = @GroupID)
//        BEGIN
//            UPDATE UserGroupAccess 
//            SET AccessLevel = @AccessLevel
//            WHERE Username = @Username AND GroupID = @GroupID;
//        END
//        ELSE
//        BEGIN
//            INSERT INTO UserGroupAccess (Username, GroupID, AccessLevel, GrantedDate, GrantedBy)
//            VALUES (@Username, @GroupID, @AccessLevel, GETDATE(), @GrantedBy);
//        END";

//            await conn.ExecuteAsync(sql, new { Username = username, GroupID = groupId, AccessLevel = accessLevel, GrantedBy = grantedBy });
//            return true;
//        }

//        // Revoke user access
//        public async Task<bool> RevokeUserAccessAsync(string username, int groupId)
//        {
//            using var conn = CreateConnection();

//            var sql = "DELETE FROM UserGroupAccess WHERE Username = @Username AND GroupID = @GroupID";
//            var rows = await conn.ExecuteAsync(sql, new { Username = username, GroupID = groupId });
//            return rows > 0;
//        }

//        // Get user access level
//        public async Task<string?> GetUserAccessLevelAsync(string username, int groupId)
//        {
//            using var conn = CreateConnection();

//            var sql = "SELECT AccessLevel FROM UserGroupAccess WHERE Username = @Username AND GroupID = @GroupID";
//            return await conn.QueryFirstOrDefaultAsync<string>(sql, new { Username = username, GroupID = groupId });
//        }
//    }
//}

//using Dapper;
//using Microsoft.Data.SqlClient;
//using SchedulerWeb.Models;
//using SchedulerWeb.Models.ViewModels;
//using System.Data;

//namespace SchedulerWeb.Data
//{
//    public class ScheduleRepository : IScheduleRepository
//    {
//        private readonly string _connectionString;

//        public ScheduleRepository(IConfiguration configuration)
//        {
//            _connectionString = configuration.GetConnectionString("DefaultConnection")
//                ?? throw new ArgumentNullException("Connection string not found");
//        }

//        private IDbConnection CreateConnection() => new SqlConnection(_connectionString);

//        // Get all schedules
//        public async Task<IEnumerable<Schedule>> GetAllSchedulesAsync(int? tenantId = null)
//        {
//            var sql = @"
//        SELECT s.*, t.TenantName, t.TenantCode, t.IsActive as TenantIsActive
//        FROM Schedules s
//        INNER JOIN Tenants t ON s.TenantID = t.TenantID
//        WHERE (@TenantID IS NULL OR s.TenantID = @TenantID)
//        ORDER BY t.TenantName, s.ScheduleName";

//            using var connection = new SqlConnection(_connectionString);
//            var schedules = await connection.QueryAsync<Schedule, Tenant, Schedule>(
//                sql,
//                (schedule, tenant) =>
//                {
//                    schedule.Tenant = tenant;
//                    return schedule;
//                },
//                new { TenantID = tenantId },
//                splitOn: "TenantName"
//            );

//            return schedules;
//        }
//        //public async Task<List<Schedule>> GetAllSchedulesAsync(int? tenantId = null)
//        //{
//        //    using var conn = CreateConnection();

//        //    var sql = @"
//        //        SELECT s.*, t.*
//        //        FROM Schedules s
//        //        INNER JOIN Tenants t ON s.TenantID = t.TenantID
//        //        WHERE s.IsActive = 1
//        //            AND (@TenantID IS NULL OR s.TenantID = @TenantID)
//        //        ORDER BY s.ScheduleName";

//        //    var schedules = await conn.QueryAsync<Schedule, Tenant, Schedule>(
//        //        sql,
//        //        (schedule, tenant) =>
//        //        {
//        //            schedule.Tenant = tenant;
//        //            return schedule;
//        //        },
//        //        new { TenantID = tenantId },
//        //        splitOn: "TenantID"
//        //    );

//        //    return schedules.ToList();
//        //}


//        // Add these methods to the existing ScheduleRepository class

//        // Get all user access for a specific group (with user details)
//        public async Task<List<UserGroupAccessItem>> GetGroupUserAccessAsync(int groupId)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//        SELECT 
//            uga.AccessID,
//            uga.Username,
//            uga.GroupID,
//            uga.AccessLevel,
//            uga.GrantedDate,
//            uga.GrantedBy,
//            sg.GroupName,
//            u.DisplayName
//        FROM UserGroupAccess uga
//        INNER JOIN ScheduleGroups sg ON uga.GroupID = sg.GroupID
//        LEFT JOIN Users u ON uga.Username = u.Username
//        WHERE uga.GroupID = @GroupID
//        ORDER BY uga.Username";

//            var result = await conn.QueryAsync<UserGroupAccessItem>(sql, new { GroupID = groupId });
//            return result.ToList();
//        }

//        // Check if user has any access to a group
//        public async Task<bool> HasUserGroupAccessAsync(string username, int groupId)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//        SELECT COUNT(*) 
//        FROM UserGroupAccess 
//        WHERE Username = @Username AND GroupID = @GroupID";

//            var count = await conn.ExecuteScalarAsync<int>(sql, new { Username = username, GroupID = groupId });
//            return count > 0;
//        }

//        // Get user's access level for a group
//        public async Task<string?> GetUserGroupAccessLevelAsync(string username, int groupId)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//        SELECT AccessLevel 
//        FROM UserGroupAccess 
//        WHERE Username = @Username AND GroupID = @GroupID";

//            return await conn.QueryFirstOrDefaultAsync<string>(sql, new { Username = username, GroupID = groupId });
//        }

//        // Get schedule by ID
//        public async Task<Schedule?> GetScheduleByIdAsync(int scheduleId)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//                SELECT s.*, t.*
//                FROM Schedules s
//                INNER JOIN Tenants t ON s.TenantID = t.TenantID
//                WHERE s.ScheduleID = @ScheduleID";

//            var schedules = await conn.QueryAsync<Schedule, Tenant, Schedule>(
//                sql,
//                (schedule, tenant) =>
//                {
//                    schedule.Tenant = tenant;
//                    return schedule;
//                },
//                new { ScheduleID = scheduleId },
//                splitOn: "TenantID"
//            );

//            return schedules.FirstOrDefault();
//        }

//        // Create schedule
//        public async Task<int> CreateScheduleAsync(Schedule schedule)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//                INSERT INTO Schedules (TenantID, ScheduleName, Description, TimeZone, IsActive, CreatedDate, ModifiedDate, CreatedBy)
//                VALUES (@TenantID, @ScheduleName, @Description, @TimeZone, @IsActive, GETDATE(), GETDATE(), @CreatedBy);
//                SELECT CAST(SCOPE_IDENTITY() as int);";

//            return await conn.ExecuteScalarAsync<int>(sql, schedule);
//        }

//        // Update schedule
//        public async Task<bool> UpdateScheduleAsync(Schedule schedule)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//                UPDATE Schedules
//                SET ScheduleName = @ScheduleName,
//                    Description = @Description,
//                    TimeZone = @TimeZone,
//                    IsActive = @IsActive,
//                    ModifiedDate = GETDATE(),
//                    ModifiedBy = @ModifiedBy
//                WHERE ScheduleID = @ScheduleID";

//            var rows = await conn.ExecuteAsync(sql, schedule);
//            return rows > 0;
//        }

//        // Delete schedule
//        public async Task<bool> DeleteScheduleAsync(int scheduleId)
//        {
//            using var conn = CreateConnection();

//            var sql = "UPDATE Schedules SET IsActive = 0 WHERE ScheduleID = @ScheduleID";
//            var rows = await conn.ExecuteAsync(sql, new { ScheduleID = scheduleId });
//            return rows > 0;
//        }

//        // Get opening hours
//        public async Task<List<OpeningHours>> GetOpeningHoursAsync(int scheduleId)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//                SELECT *
//                FROM OpeningHours
//                WHERE ScheduleID = @ScheduleID
//                ORDER BY DayOfWeek";

//            var hours = await conn.QueryAsync<OpeningHours>(sql, new { ScheduleID = scheduleId });
//            return hours.ToList();
//        }

//        // Save opening hours
//        // Save opening hours
//        public async Task<bool> SaveOpeningHoursAsync(int scheduleId, List<OpeningHours> hours)
//        {
//            using var conn = CreateConnection();

//            // Delete existing and insert new
//            await conn.ExecuteAsync("DELETE FROM OpeningHours WHERE ScheduleID = @ScheduleID", new { ScheduleID = scheduleId });

//            var sql = @"
//        INSERT INTO OpeningHours (
//            ScheduleID, 
//            DayOfWeek, 
//            Period1_StartTime, 
//            Period1_EndTime, 
//            Period2_StartTime, 
//            Period2_EndTime, 
//            IsClosed,
//            ClosedMessagePrompt,
//            ClosedMessageAudioFile,
//            RedirectToNumber
//        )
//        VALUES (
//            @ScheduleID, 
//            @DayOfWeek, 
//            @Period1_StartTime, 
//            @Period1_EndTime, 
//            @Period2_StartTime, 
//            @Period2_EndTime, 
//            @IsClosed,
//            @ClosedMessagePrompt,
//            @ClosedMessageAudioFile,
//            @RedirectToNumber
//        )";

//            await conn.ExecuteAsync(sql, hours);
//            return true;
//        }


//        public async Task<Tenant?> GetTenantByIdAsync(int tenantId)
//        {
//            var sql = "SELECT * FROM Tenants WHERE TenantID = @TenantID";

//            using var connection = new SqlConnection(_connectionString);
//            return await connection.QueryFirstOrDefaultAsync<Tenant>(sql, new { TenantID = tenantId });
//        }

//        public async Task DeleteRecurringExceptionsAsync(Guid recurrenceGroupId)
//        {
//            var sql = "DELETE FROM ScheduleExceptions WHERE RecurrenceGroupID = @RecurrenceGroupID";

//            using var connection = new SqlConnection(_connectionString);
//            await connection.ExecuteAsync(sql, new { RecurrenceGroupID = recurrenceGroupId });
//        }

//        // Add these methods to the existing ScheduleRepository class

//        /// <summary>
//        /// Get schedules that user has access to based on group membership
//        /// Admins see all schedules
//        /// </summary>
//        //public async Task<List<Schedule>> GetUserAccessibleSchedulesAsync(string username, int? tenantId = null)
//        //{
//        //    using var conn = CreateConnection();

//        //    // This query returns:
//        //    // 1. Schedules from groups the user has access to
//        //    // 2. Schedules not in any group IF user has "Ungrouped" access
//        //    var sql = @"
//        //SELECT DISTINCT s.*, t.*
//        //FROM Schedules s
//        //INNER JOIN Tenants t ON s.TenantID = t.TenantID
//        //LEFT JOIN ScheduleGroupMembers sgm ON s.ScheduleID = sgm.ScheduleID
//        //LEFT JOIN UserGroupAccess uga ON sgm.GroupID = uga.GroupID AND uga.Username = @Username
//        //WHERE s.IsActive = 1
//        //    AND (@TenantID IS NULL OR s.TenantID = @TenantID)
//        //    AND (
//        //        -- User has access to a group containing this schedule
//        //        uga.Username IS NOT NULL
//        //        OR
//        //        -- Schedule is ungrouped AND user has ungrouped access
//        //        (sgm.GroupID IS NULL AND EXISTS (
//        //            SELECT 1 FROM UserGroupAccess 
//        //            WHERE Username = @Username AND GroupID = -1
//        //        ))
//        //    )
//        //ORDER BY s.ScheduleName";

//        //    var schedules = await conn.QueryAsync<Schedule, Tenant, Schedule>(
//        //        sql,
//        //        (schedule, tenant) =>
//        //        {
//        //            schedule.Tenant = tenant;
//        //            return schedule;
//        //        },
//        //        new { Username = username, TenantID = tenantId },
//        //        splitOn: "TenantID"
//        //    );

//        //    return schedules.ToList();
//        //}

//        /// <summary>
//        /// Get schedules that are not in any group
//        /// </summary>
//        public async Task<List<Schedule>> GetUngroupedSchedulesAsync(int? tenantId = null)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//        SELECT s.*, t.*
//        FROM Schedules s
//        INNER JOIN Tenants t ON s.TenantID = t.TenantID
//        WHERE (@TenantID IS NULL OR s.TenantID = @TenantID)
//            AND NOT EXISTS (
//                SELECT 1 FROM ScheduleGroupMembers sgm 
//                WHERE sgm.ScheduleID = s.ScheduleID
//            )
//        ORDER BY s.ScheduleName";

//            var schedules = await conn.QueryAsync<Schedule, Tenant, Schedule>(
//                sql,
//                (schedule, tenant) =>
//                {
//                    schedule.Tenant = tenant;
//                    return schedule;
//                },
//                new { TenantID = tenantId },
//                splitOn: "TenantID"
//            );

//            return schedules.ToList();
//        }

//        /// <summary>
//        /// Get groups user has access to (excluding the virtual Ungrouped group)
//        /// </summary>
//        public async Task<List<ScheduleGroup>> GetUserAccessibleGroupsAsync(string username)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//        SELECT g.*, COUNT(DISTINCT m.ScheduleID) AS ScheduleCount
//        FROM ScheduleGroups g
//        INNER JOIN UserGroupAccess u ON g.GroupID = u.GroupID
//        LEFT JOIN ScheduleGroupMembers m ON g.GroupID = m.GroupID
//        WHERE g.IsActive = 1 AND u.Username = @Username
//        GROUP BY g.GroupID, g.GroupName, g.Description, g.IsActive, g.CreatedDate, g.CreatedBy
//        ORDER BY g.GroupName";

//            var groups = await conn.QueryAsync<ScheduleGroup>(sql, new { Username = username });
//            return groups.ToList();
//        }

//        /// <summary>
//        /// Check if user can access a specific schedule
//        /// </summary>
//        public async Task<bool> CanUserAccessScheduleAsync(string username, int scheduleId)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//        SELECT COUNT(*)
//        FROM Schedules s
//        LEFT JOIN ScheduleGroupMembers sgm ON s.ScheduleID = sgm.ScheduleID
//        LEFT JOIN UserGroupAccess uga ON sgm.GroupID = uga.GroupID
//        WHERE s.ScheduleID = @ScheduleID
//            AND (
//                -- User has access via group
//                uga.Username = @Username
//                OR
//                -- Schedule is ungrouped AND user has ungrouped access
//                (sgm.GroupID IS NULL AND EXISTS (
//                    SELECT 1 FROM UserGroupAccess 
//                    WHERE Username = @Username AND GroupID = -1
//                ))
//            )";

//            var count = await conn.ExecuteScalarAsync<int>(sql, new { ScheduleID = scheduleId, Username = username });
//            return count > 0;
//        }

//        /// <summary>
//        /// Check if user can edit a specific schedule
//        /// </summary>
//        public async Task<bool> CanUserEditScheduleAsync(string username, int scheduleId)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//        SELECT COUNT(*)
//        FROM Schedules s
//        LEFT JOIN ScheduleGroupMembers sgm ON s.ScheduleID = sgm.ScheduleID
//        LEFT JOIN UserGroupAccess uga ON sgm.GroupID = uga.GroupID
//        WHERE s.ScheduleID = @ScheduleID
//            AND (
//                -- User has edit access via group
//                (uga.Username = @Username AND uga.AccessLevel IN ('Edit', 'Admin'))
//                OR
//                -- Schedule is ungrouped AND user has ungrouped edit access
//                (sgm.GroupID IS NULL AND EXISTS (
//                    SELECT 1 FROM UserGroupAccess 
//                    WHERE Username = @Username 
//                        AND GroupID = -1 
//                        AND AccessLevel IN ('Edit', 'Admin')
//                ))
//            )";

//            var count = await conn.ExecuteScalarAsync<int>(sql, new { ScheduleID = scheduleId, Username = username });
//            return count > 0;
//        }






//        //public async Task<bool> SaveOpeningHoursAsync(int scheduleId, List<OpeningHours> hours)
//        //{
//        //    using var conn = CreateConnection();

//        //    // Delete existing and insert new
//        //    await conn.ExecuteAsync("DELETE FROM OpeningHours WHERE ScheduleID = @ScheduleID", new { ScheduleID = scheduleId });

//        //    var sql = @"
//        //        INSERT INTO OpeningHours (ScheduleID, DayOfWeek, Period1_StartTime, Period1_EndTime, Period2_StartTime, Period2_EndTime, IsClosed)
//        //        VALUES (@ScheduleID, @DayOfWeek, @Period1_StartTime, @Period1_EndTime, @Period2_StartTime, @Period2_EndTime, @IsClosed)";

//        //    await conn.ExecuteAsync(sql, hours);
//        //    return true;
//        //}

//        // Get exceptions
//        public async Task<List<ScheduleException>> GetExceptionsAsync(int scheduleId, DateTime? startDate = null, DateTime? endDate = null)
//        {
//            using var conn = CreateConnection();

//            startDate ??= DateTime.Now.AddMonths(-1);
//            endDate ??= DateTime.Now.AddMonths(6);

//            var sql = @"
//        SELECT *
//        FROM ScheduleExceptions
//        WHERE ScheduleID = @ScheduleID
//            AND EndDateTime >= @StartDate
//            AND StartDateTime <= @EndDate
//        ORDER BY StartDateTime";

//            var exceptions = await conn.QueryAsync<ScheduleException>(sql, new
//            {
//                ScheduleID = scheduleId,
//                StartDate = startDate,
//                EndDate = endDate
//            });

//            return exceptions.ToList();
//        }

//        // Get exception by ID
//        public async Task<ScheduleException?> GetExceptionByIdAsync(int exceptionId)
//        {
//            using var conn = CreateConnection();

//            var sql = "SELECT * FROM ScheduleExceptions WHERE ExceptionID = @ExceptionID";
//            return await conn.QueryFirstOrDefaultAsync<ScheduleException>(sql, new { ExceptionID = exceptionId });
//        }

//        // Create exception
//        public async Task<int> CreateExceptionAsync(ScheduleException exception)
//        {
//            using var conn = CreateConnection();
//            var sql = @"
//                INSERT INTO ScheduleExceptions (
//                    ScheduleID, ExceptionName, StartDateTime, EndDateTime, ExceptionType, Status,
//                    ClosedMessagePrompt, ClosedMessageAudioFile, RedirectToNumber, ClearCall, 
//                    IsRecurring, RecurrencePattern, RecurrenceGroupID,
//                    IsActive, CreatedDate, ModifiedDate, CreatedBy
//                )
//                VALUES (
//                    @ScheduleID, @ExceptionName, @StartDateTime, @EndDateTime, @ExceptionType, @Status,
//                    @ClosedMessagePrompt, @ClosedMessageAudioFile, @RedirectToNumber, @ClearCall,
//                    @IsRecurring, @RecurrencePattern, @RecurrenceGroupID,
//                    @IsActive, GETDATE(), GETDATE(), @CreatedBy
//                );
//                SELECT CAST(SCOPE_IDENTITY() as int);";
//            //    var sql = @"
//            //INSERT INTO ScheduleExceptions (
//            //    ScheduleID, ExceptionName, StartDateTime, EndDateTime, ExceptionType, Status,
//            //    ClosedMessagePrompt, ClosedMessageAudioFile, RedirectToNumber, ClearCall, IsRecurring, RecurrencePattern,
//            //    IsActive, CreatedDate, ModifiedDate, CreatedBy
//            //)
//            //VALUES (
//            //    @ScheduleID, @ExceptionName, @StartDateTime, @EndDateTime, @ExceptionType, @Status,
//            //    @ClosedMessagePrompt, @ClosedMessageAudioFile, @RedirectToNumber, @ClearCall, @IsRecurring, @RecurrencePattern,
//            //    @IsActive, GETDATE(), GETDATE(), @CreatedBy
//            //);
//            //SELECT CAST(SCOPE_IDENTITY() as int);";

//            return await conn.ExecuteScalarAsync<int>(sql, exception);
//        }

//        // Update exception
//        public async Task<bool> UpdateExceptionAsync(ScheduleException exception)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//        UPDATE ScheduleExceptions
//        SET ExceptionName = @ExceptionName,
//            StartDateTime = @StartDateTime,
//            EndDateTime = @EndDateTime,
//            ExceptionType = @ExceptionType,
//            Status = @Status,
//            ClosedMessagePrompt = @ClosedMessagePrompt,
//            ClosedMessageAudioFile = @ClosedMessageAudioFile,
//            RedirectToNumber = @RedirectToNumber,
//            ClearCall = @ClearCall,
//            IsRecurring = @IsRecurring,
//            RecurrencePattern = @RecurrencePattern,
//            ModifiedDate = GETDATE(),
//            ModifiedBy = @ModifiedBy
//        WHERE ExceptionID = @ExceptionID";

//            var rows = await conn.ExecuteAsync(sql, exception);
//            return rows > 0;
//        }

//        // Delete entire recurring series
//        public async Task<bool> DeleteRecurringSeriesAsync(Guid recurrenceGroupId)
//        {
//            using var conn = CreateConnection();

//            var sql = "UPDATE ScheduleExceptions SET IsActive = 0 WHERE RecurrenceGroupID = @RecurrenceGroupID";
//            var rows = await conn.ExecuteAsync(sql, new { RecurrenceGroupID = recurrenceGroupId });
//            return rows > 0;
//        }

//        // Get count of exceptions in a series
//        public async Task<int> GetRecurringSeriesCountAsync(Guid recurrenceGroupId)
//        {
//            using var conn = CreateConnection();

//            var sql = "SELECT COUNT(*) FROM ScheduleExceptions WHERE RecurrenceGroupID = @RecurrenceGroupID AND IsActive = 1";
//            return await conn.ExecuteScalarAsync<int>(sql, new { RecurrenceGroupID = recurrenceGroupId });
//        }

//        // Delete exception
//        public async Task<bool> DeleteExceptionAsync(int exceptionId)
//        {
//            using var conn = CreateConnection();

//            var sql = "UPDATE ScheduleExceptions SET IsActive = 0 WHERE ExceptionID = @ExceptionID";
//            var rows = await conn.ExecuteAsync(sql, new { ExceptionID = exceptionId });
//            return rows > 0;
//        }

//        // Get schedule status
//        public async Task<ScheduleStatusResult> GetScheduleStatusAsync(int scheduleId, DateTime? checkDateTime = null)
//        {
//            using var conn = CreateConnection();

//            var result = await conn.QueryFirstOrDefaultAsync<ScheduleStatusResult>(
//                "usp_GetScheduleStatus",
//                new { ScheduleID = scheduleId, CheckDateTime = checkDateTime },
//                commandType: CommandType.StoredProcedure
//            );

//            return result ?? new ScheduleStatusResult();
//        }

//        // Get all tenants
//        public async Task<List<Tenant>> GetAllTenantsAsync()
//        {
//            using var conn = CreateConnection();

//            var sql = "SELECT * FROM Tenants WHERE IsActive = 1 ORDER BY TenantName";
//            var tenants = await conn.QueryAsync<Tenant>(sql);
//            return tenants.ToList();
//        }

//        // Get all groups
//        public async Task<List<ScheduleGroup>> GetAllGroupsAsync()
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//        SELECT g.*, COUNT(m.ScheduleID) AS ScheduleCount
//        FROM ScheduleGroups g
//        LEFT JOIN ScheduleGroupMembers m ON g.GroupID = m.GroupID
//        WHERE g.IsActive = 1
//        GROUP BY g.GroupID, g.GroupName, g.Description, g.IsActive, g.CreatedDate, g.CreatedBy
//        ORDER BY g.GroupName";

//            var groups = await conn.QueryAsync<ScheduleGroup>(sql);
//            return groups.ToList();
//        }

//        // Get group by ID with schedules
//        public async Task<ScheduleGroup?> GetGroupByIdAsync(int groupId)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//        SELECT * FROM ScheduleGroups WHERE GroupID = @GroupID";

//            var group = await conn.QueryFirstOrDefaultAsync<ScheduleGroup>(sql, new { GroupID = groupId });

//            if (group != null)
//            {
//                group.Schedules = (await GetSchedulesInGroupAsync(groupId)).ToList();
//            }

//            return group;
//        }

//        // Create group
//        public async Task<int> CreateGroupAsync(ScheduleGroup group)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//        INSERT INTO ScheduleGroups (GroupName, Description, IsActive, CreatedDate, CreatedBy)
//        VALUES (@GroupName, @Description, @IsActive, GETDATE(), @CreatedBy);
//        SELECT CAST(SCOPE_IDENTITY() as int);";

//            return await conn.ExecuteScalarAsync<int>(sql, group);
//        }

//        // Update group
//        public async Task<bool> UpdateGroupAsync(ScheduleGroup group)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//        UPDATE ScheduleGroups
//        SET GroupName = @GroupName,
//            Description = @Description,
//            IsActive = @IsActive
//        WHERE GroupID = @GroupID";

//            var rows = await conn.ExecuteAsync(sql, group);
//            return rows > 0;
//        }

//        // Delete group
//        public async Task<bool> DeleteGroupAsync(int groupId)
//        {
//            using var conn = CreateConnection();

//            var sql = "UPDATE ScheduleGroups SET IsActive = 0 WHERE GroupID = @GroupID";
//            var rows = await conn.ExecuteAsync(sql, new { GroupID = groupId });
//            return rows > 0;
//        }

//        // Get schedules in group
//        public async Task<List<Schedule>> GetSchedulesInGroupAsync(int groupId)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//        SELECT s.*, t.*
//        FROM Schedules s
//        INNER JOIN Tenants t ON s.TenantID = t.TenantID
//        INNER JOIN ScheduleGroupMembers m ON s.ScheduleID = m.ScheduleID
//        WHERE m.GroupID = @GroupID
//        ORDER BY s.ScheduleName";

//            var schedules = await conn.QueryAsync<Schedule, Tenant, Schedule>(
//                sql,
//                (schedule, tenant) =>
//                {
//                    schedule.Tenant = tenant;
//                    return schedule;
//                },
//                new { GroupID = groupId },
//                splitOn: "TenantID"
//            );

//            return schedules.ToList();
//        }

//        // Add schedule to group
//        public async Task<bool> AddScheduleToGroupAsync(int groupId, int scheduleId, string addedBy)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//        IF NOT EXISTS (SELECT 1 FROM ScheduleGroupMembers WHERE GroupID = @GroupID AND ScheduleID = @ScheduleID)
//        BEGIN
//            INSERT INTO ScheduleGroupMembers (GroupID, ScheduleID, AddedDate, AddedBy)
//            VALUES (@GroupID, @ScheduleID, GETDATE(), @AddedBy);
//        END";

//            await conn.ExecuteAsync(sql, new { GroupID = groupId, ScheduleID = scheduleId, AddedBy = addedBy });
//            return true;
//        }

//        // Remove schedule from group
//        public async Task<bool> RemoveScheduleFromGroupAsync(int groupId, int scheduleId)
//        {
//            using var conn = CreateConnection();

//            var sql = "DELETE FROM ScheduleGroupMembers WHERE GroupID = @GroupID AND ScheduleID = @ScheduleID";
//            var rows = await conn.ExecuteAsync(sql, new { GroupID = groupId, ScheduleID = scheduleId });
//            return rows > 0;
//        }

//        // Get user accessible groups
//        //public async Task<List<ScheduleGroup>> GetUserAccessibleGroupsAsync(string username)
//        //{
//        //    using var conn = CreateConnection();

//        //    var sql = @"
//        //SELECT g.*, COUNT(m.ScheduleID) AS ScheduleCount
//        //FROM ScheduleGroups g
//        //INNER JOIN UserGroupAccess u ON g.GroupID = u.GroupID
//        //LEFT JOIN ScheduleGroupMembers m ON g.GroupID = m.GroupID
//        //WHERE g.IsActive = 1 AND u.Username = @Username
//        //GROUP BY g.GroupID, g.GroupName, g.Description, g.IsActive, g.CreatedDate, g.CreatedBy
//        //ORDER BY g.GroupName";

//        //    var groups = await conn.QueryAsync<ScheduleGroup>(sql, new { Username = username });
//        //    return groups.ToList();
//        //}

//        // Get user accessible schedules
//        // Remove the duplicate GetUserAccessibleSchedulesAsync(string username) method
//        // and keep only this overloaded version that handles both cases:

//        /// <summary>
//        /// Get schedules that user has access to based on group membership
//        /// Admins see all schedules
//        /// </summary>
//        public async Task<List<Schedule>> GetUserAccessibleSchedulesAsync(string username, int? tenantId = null)
//        {
//            using var conn = CreateConnection();

//            // This query returns:
//            // 1. Schedules from groups the user has access to
//            // 2. Schedules not in any group IF user has "Ungrouped" access
//            var sql = @"
//        SELECT DISTINCT s.*, t.TenantName, t.TenantCode, t.IsActive as TenantIsActive
//        FROM Schedules s
//        INNER JOIN Tenants t ON s.TenantID = t.TenantID
//        LEFT JOIN ScheduleGroupMembers sgm ON s.ScheduleID = sgm.ScheduleID
//        LEFT JOIN UserGroupAccess uga ON sgm.GroupID = uga.GroupID AND uga.Username = @Username
//        WHERE (@TenantID IS NULL OR s.TenantID = @TenantID)
//            AND (
//                uga.Username IS NOT NULL
//                OR
//                (sgm.GroupID IS NULL AND EXISTS (
//                    SELECT 1 FROM UserGroupAccess 
//                    WHERE Username = @Username AND GroupID = -1
//                ))
//            )
//        ORDER BY s.ScheduleName";

//            var schedules = await conn.QueryAsync<Schedule, Tenant, Schedule>(
//                sql,
//                (schedule, tenant) =>
//                {
//                    schedule.Tenant = tenant;
//                    return schedule;
//                },
//                new { Username = username, TenantID = tenantId },
//                splitOn: "TenantName"
//            );

//            return schedules.ToList();
//        }

//        // Overload without tenant parameter - calls the main method
//        public async Task<List<Schedule>> GetUserAccessibleSchedulesAsync(string username)
//        {
//            return await GetUserAccessibleSchedulesAsync(username, null);
//        }

//        // Grant user access
//        public async Task<bool> GrantUserAccessAsync(string username, int groupId, string accessLevel, string grantedBy)
//        {
//            using var conn = CreateConnection();

//            var sql = @"
//        IF EXISTS (SELECT 1 FROM UserGroupAccess WHERE Username = @Username AND GroupID = @GroupID)
//        BEGIN
//            UPDATE UserGroupAccess 
//            SET AccessLevel = @AccessLevel
//            WHERE Username = @Username AND GroupID = @GroupID;
//        END
//        ELSE
//        BEGIN
//            INSERT INTO UserGroupAccess (Username, GroupID, AccessLevel, GrantedDate, GrantedBy)
//            VALUES (@Username, @GroupID, @AccessLevel, GETDATE(), @GrantedBy);
//        END";

//            await conn.ExecuteAsync(sql, new { Username = username, GroupID = groupId, AccessLevel = accessLevel, GrantedBy = grantedBy });
//            return true;
//        }

//        // Revoke user access
//        public async Task<bool> RevokeUserAccessAsync(string username, int groupId)
//        {
//            using var conn = CreateConnection();

//            var sql = "DELETE FROM UserGroupAccess WHERE Username = @Username AND GroupID = @GroupID";
//            var rows = await conn.ExecuteAsync(sql, new { Username = username, GroupID = groupId });
//            return rows > 0;
//        }

//        // Get user access level
//        public async Task<string?> GetUserAccessLevelAsync(string username, int groupId)
//        {
//            using var conn = CreateConnection();

//            var sql = "SELECT AccessLevel FROM UserGroupAccess WHERE Username = @Username AND GroupID = @GroupID";
//            return await conn.QueryFirstOrDefaultAsync<string>(sql, new { Username = username, GroupID = groupId });
//        }
//    }
//}
