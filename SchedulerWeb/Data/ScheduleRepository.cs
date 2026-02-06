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

        #region Schedules - Basic CRUD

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

        public async Task<int> CreateScheduleAsync(Schedule schedule)
        {
            using var conn = CreateConnection();

            var sql = @"
                INSERT INTO Schedules (TenantID, ScheduleName, Description, TimeZone, IsActive, CreatedDate, ModifiedDate, CreatedBy)
                VALUES (@TenantID, @ScheduleName, @Description, @TimeZone, @IsActive, GETDATE(), GETDATE(), @CreatedBy);
                SELECT CAST(SCOPE_IDENTITY() as int);";

            return await conn.ExecuteScalarAsync<int>(sql, schedule);
        }

        public async Task<bool> ScheduleNameExistsAsync(int tenantId, string name, int? excludeScheduleId = null)
        {
            using var conn = CreateConnection();
            var sql = @"
        SELECT TOP 1 1 
        FROM Schedules 
        WHERE TenantID = @TenantID 
          AND ScheduleName = @ScheduleName 
          AND IsActive = 1 -- Only care about active ones!
          AND (@ExcludeID IS NULL OR ScheduleID <> @ExcludeID)";

            var result = await conn.ExecuteScalarAsync<int?>(sql, new
            {
                TenantID = tenantId,
                ScheduleName = name,
                ExcludeID = excludeScheduleId
            });

            return result.HasValue;
        }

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

        public async Task<bool> DeleteScheduleAsync(int scheduleId)
        {
            using var conn = CreateConnection();

            var sql = "UPDATE Schedules SET IsActive = 0 WHERE ScheduleID = @ScheduleID";
            var rows = await conn.ExecuteAsync(sql, new { ScheduleID = scheduleId });
            return rows > 0;
        }

        #endregion

        #region Opening Hours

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

        public async Task<bool> SaveOpeningHoursAsync(int scheduleId, List<OpeningHours> hours, string modifiedBy = null)
        {
            using var conn = CreateConnection();

            await conn.ExecuteAsync("DELETE FROM OpeningHours WHERE ScheduleID = @ScheduleID", new { ScheduleID = scheduleId });


            var sql = @"
        INSERT INTO OpeningHours (
            ScheduleID, DayOfWeek, 
            Period1_StartTime, Period1_EndTime, Period1_RedirectToNumber, -- Added
            Period2_StartTime, Period2_EndTime, Period2_RedirectToNumber, -- Added
            Period3_StartTime, Period3_EndTime, Period3_RedirectToNumber, -- Added
            Period4_StartTime, Period4_EndTime, Period4_RedirectToNumber, -- Added
            IsClosed,
            ClosedMessagePrompt, ClosedMessageAudioFile, RedirectToNumber, ClearCall,
            Closed1_MessageAudioFile, Closed1_RedirectToNumber, Closed1_ClearCall,
            Closed2_MessageAudioFile, Closed2_RedirectToNumber, Closed2_ClearCall,
            Closed3_MessageAudioFile, Closed3_RedirectToNumber, Closed3_ClearCall
        )
        VALUES (
            @ScheduleID, @DayOfWeek, 
            @Period1_StartTime, @Period1_EndTime, @Period1_RedirectToNumber, -- Added
            @Period2_StartTime, @Period2_EndTime, @Period2_RedirectToNumber, -- Added
            @Period3_StartTime, @Period3_EndTime, @Period3_RedirectToNumber, -- Added
            @Period4_StartTime, @Period4_EndTime, @Period4_RedirectToNumber, -- Added
            @IsClosed,
            @ClosedMessagePrompt, @ClosedMessageAudioFile, @RedirectToNumber, @ClearCall,
            @Closed1_MessageAudioFile, @Closed1_RedirectToNumber, @Closed1_ClearCall,
            @Closed2_MessageAudioFile, @Closed2_RedirectToNumber, @Closed2_ClearCall,
            @Closed3_MessageAudioFile, @Closed3_RedirectToNumber, @Closed3_ClearCall
        )";
            //var sql = @"
            //    INSERT INTO OpeningHours (
            //        ScheduleID, DayOfWeek, 
            //        Period1_StartTime, Period1_EndTime, 
            //        Period2_StartTime, Period2_EndTime, 
            //        Period3_StartTime, Period3_EndTime, 
            //        Period4_StartTime, Period4_EndTime, 
            //        IsClosed,
            //        ClosedMessagePrompt, ClosedMessageAudioFile, RedirectToNumber, ClearCall,
            //        Closed1_MessageAudioFile, Closed1_RedirectToNumber, Closed1_ClearCall,
            //        Closed2_MessageAudioFile, Closed2_RedirectToNumber, Closed2_ClearCall,
            //        Closed3_MessageAudioFile, Closed3_RedirectToNumber, Closed3_ClearCall
            //    )
            //    VALUES (
            //        @ScheduleID, @DayOfWeek, 
            //        @Period1_StartTime, @Period1_EndTime, 
            //        @Period2_StartTime, @Period2_EndTime, 
            //        @Period3_StartTime, @Period3_EndTime, 
            //        @Period4_StartTime, @Period4_EndTime, 
            //        @IsClosed,
            //        @ClosedMessagePrompt, @ClosedMessageAudioFile, @RedirectToNumber, @ClearCall,
            //        @Closed1_MessageAudioFile, @Closed1_RedirectToNumber, @Closed1_ClearCall,
            //        @Closed2_MessageAudioFile, @Closed2_RedirectToNumber, @Closed2_ClearCall,
            //        @Closed3_MessageAudioFile, @Closed3_RedirectToNumber, @Closed3_ClearCall
            //    )";

            await conn.ExecuteAsync(sql, hours);

            await conn.ExecuteAsync(@"
                UPDATE Schedules 
                SET ModifiedDate = GETDATE(), ModifiedBy = @ModifiedBy 
                WHERE ScheduleID = @ScheduleID",
                new { ScheduleID = scheduleId, ModifiedBy = modifiedBy }
            );

            return true;
        }

        #endregion

        #region Schedule Exceptions


        public async Task<List<ScheduleException>> GetExceptionsAsync(int scheduleId, DateTime? startDate = null, DateTime? endDate = null)
        {
            using var conn = CreateConnection();

            startDate ??= DateTime.Now.AddMonths(-1);
            endDate ??= DateTime.Now.AddMonths(6);

            var sql = @"
        SELECT 
            se.*,
            et.TypeName AS ExceptionTypeName
        FROM ScheduleExceptions se
        LEFT JOIN ExceptionTypes et ON se.ExceptionTypeID = et.ExceptionTypeID
        WHERE se.ScheduleID = @ScheduleID
            AND se.IsActive = 1
            AND se.EndDateTime >= @StartDate
            AND se.StartDateTime <= @EndDate
        ORDER BY se.StartDateTime";

            var exceptions = await conn.QueryAsync<ScheduleException>(sql, new
            {
                ScheduleID = scheduleId,
                StartDate = startDate,
                EndDate = endDate
            });

            return exceptions.ToList();
        }


        //public async Task<List<ScheduleException>> GetExceptionsAsync(int scheduleId, DateTime? startDate = null, DateTime? endDate = null)
        //{
        //    using var conn = CreateConnection();

        //    startDate ??= DateTime.Now.AddMonths(-1);
        //    endDate ??= DateTime.Now.AddMonths(6);

        //    var sql = @"
        //SELECT 
        //    se.ExceptionID,
        //    se.ScheduleID,
        //    se.ExceptionName,
        //    se.StartDateTime,
        //    se.EndDateTime,
        //    se.ExceptionType AS ExceptionTypeString,  -- ✅ Map to ExceptionTypeString
        //    se.ExceptionTypeID,
        //    se.Status,
        //    se.ClosedMessagePrompt,
        //    se.ClosedMessageAudioFile,
        //    se.RedirectToNumber,
        //    se.ClearCall,
        //    se.RecurrenceGroupID,
        //    se.IsRecurring,
        //    se.IsActive,
        //    se.CreatedDate,
        //    se.CreatedBy,
        //    se.ModifiedDate,
        //    se.ModifiedBy,
        //    -- ExceptionType navigation property columns
        //    et.ExceptionTypeID,
        //    et.TypeName,
        //    et.DefaultStatus,
        //    et.DefaultPrompt,
        //    et.DefaultAudioFile,
        //    et.DefaultRedirectNumber,
        //    et.TenantID,
        //    et.IsActive,
        //    et.CreatedDate
        //FROM ScheduleExceptions se
        //LEFT JOIN ExceptionTypes et ON se.ExceptionTypeID = et.ExceptionTypeID
        //WHERE se.ScheduleID = @ScheduleID
        //    AND se.IsActive = 1
        //    AND se.EndDateTime >= @StartDate
        //    AND se.StartDateTime <= @EndDate
        //ORDER BY se.StartDateTime";

        //    var exceptions = await conn.QueryAsync<ScheduleException, ExceptionType, ScheduleException>(
        //        sql,
        //        (exception, exceptionType) =>
        //        {
        //            exception.ExceptionType = exceptionType;  // ✅ Now works - assigns object to navigation property
        //            return exception;
        //        },
        //        new
        //        {
        //            ScheduleID = scheduleId,
        //            StartDate = startDate,
        //            EndDate = endDate
        //        },
        //        splitOn: "ExceptionTypeID"  // ✅ Split at first ExceptionTypeID of ExceptionTypes
        //    );

        //    return exceptions.ToList();
        //}
        //public async Task<List<ScheduleException>> GetExceptionsAsync(int scheduleId, DateTime? startDate = null, DateTime? endDate = null)
        //{
        //    using var conn = CreateConnection();

        //    startDate ??= DateTime.Now.AddMonths(-1);
        //    endDate ??= DateTime.Now.AddMonths(6);

        //    var sql = @"
        //SELECT 
        //    se.*,
        //    et.ExceptionTypeID AS ExceptionType_ExceptionTypeID,
        //    et.TypeName AS ExceptionType_TypeName,
        //    et.DefaultStatus AS ExceptionType_DefaultStatus,
        //    et.DefaultPrompt AS ExceptionType_DefaultPrompt,
        //    et.DefaultAudioFile AS ExceptionType_DefaultAudioFile,
        //    et.DefaultRedirectNumber AS ExceptionType_DefaultRedirectNumber,
        //    et.TenantID AS ExceptionType_TenantID,
        //    et.IsActive AS ExceptionType_IsActive,
        //    et.CreatedDate AS ExceptionType_CreatedDate
        //FROM ScheduleExceptions se
        //LEFT JOIN ExceptionTypes et ON se.ExceptionTypeID = et.ExceptionTypeID
        //WHERE se.ScheduleID = @ScheduleID
        //    AND se.IsActive = 1
        //    AND se.EndDateTime >= @StartDate
        //    AND se.StartDateTime <= @EndDate
        //ORDER BY se.StartDateTime";

        //    var exceptions = await conn.QueryAsync<ScheduleException, ExceptionType, ScheduleException>(
        //        sql,
        //        (exception, exceptionType) =>
        //        {
        //            exception.ExceptionType = exceptionType;
        //            return exception;
        //        },
        //        new
        //        {
        //            ScheduleID = scheduleId,
        //            StartDate = startDate,
        //            EndDate = endDate
        //        },
        //        splitOn: "ExceptionType_ExceptionTypeID"
        //    );

        //    return exceptions.ToList();
        //}

        //    public async Task<List<ScheduleException>> GetExceptionsAsync(int scheduleId, DateTime? startDate = null, DateTime? endDate = null)
        //    {
        //        using var conn = CreateConnection();

        //        startDate ??= DateTime.Now.AddMonths(-1);
        //        endDate ??= DateTime.Now.AddMonths(6);

        //        var sql = @"
        //SELECT 
        //    se.*,
        //    et.TypeName AS ExceptionTypeName
        //FROM ScheduleExceptions se
        //LEFT JOIN ExceptionTypes et ON se.ExceptionTypeID = et.ExceptionTypeID
        //WHERE se.ScheduleID = @ScheduleID
        //    AND se.IsActive = 1
        //    AND se.EndDateTime >= @StartDate
        //    AND se.StartDateTime <= @EndDate
        //ORDER BY se.StartDateTime";


        //        var exceptions = await conn.QueryAsync<ScheduleException>(sql, new
        //        {
        //            ScheduleID = scheduleId,
        //            StartDate = startDate,
        //            EndDate = endDate
        //        });

        //        return exceptions.ToList();
        //    }

        public async Task<ScheduleException?> GetExceptionByIdAsync(int exceptionId)
        {
            using var conn = CreateConnection();

            var sql = "SELECT * FROM ScheduleExceptions WHERE ExceptionID = @ExceptionID";
            return await conn.QueryFirstOrDefaultAsync<ScheduleException>(sql, new { ExceptionID = exceptionId });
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

            return await conn.QueryFirstOrDefaultAsync<ScheduleException>(sql, new { RecurrenceGroupId = recurrenceGroupId });
        }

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

            return await conn.ExecuteScalarAsync<int>(sql, exception);
        }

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
                    ClosedMessageAudioFile = @ClosedMessageAudioFile,
                    RedirectToNumber = @RedirectToNumber,
                    ClearCall = @ClearCall,
                    IsRecurring = @IsRecurring,
                    RecurrencePattern = @RecurrencePattern,
                    RecurrenceEndDate = @RecurrenceEndDate,
                    RecurrenceGroupID = @RecurrenceGroupID,
                    ModifiedDate = GETDATE(),
                    ModifiedBy = @ModifiedBy
                WHERE ExceptionID = @ExceptionID";

            var rows = await conn.ExecuteAsync(sql, exception);
            return rows > 0;
        }

        public async Task<int> UpdateRecurringSeriesAsync(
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
            string modifiedBy)
        {
            using var conn = CreateConnection();

            var sql = @"
                UPDATE ScheduleExceptions
                SET 
                    ExceptionName = @ExceptionName,
                    ExceptionType = @ExceptionType,
                    ExceptionTypeID = @ExceptionTypeID,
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
                ExceptionTypeID = exceptionTypeId,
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

        public async Task<bool> DeleteExceptionAsync(int exceptionId)
        {
            using var conn = CreateConnection();

            var sql = "UPDATE ScheduleExceptions SET IsActive = 0 WHERE ExceptionID = @ExceptionID";
            var rows = await conn.ExecuteAsync(sql, new { ExceptionID = exceptionId });
            return rows > 0;
        }

        public async Task<bool> DeleteRecurringSeriesAsync(Guid recurrenceGroupId)
        {
            using var conn = CreateConnection();

            var sql = "UPDATE ScheduleExceptions SET IsActive = 0 WHERE RecurrenceGroupID = @RecurrenceGroupID";
            var rows = await conn.ExecuteAsync(sql, new { RecurrenceGroupID = recurrenceGroupId });
            return rows > 0;
        }

        public async Task<int> GetRecurringSeriesCountAsync(Guid recurrenceGroupId)
        {
            using var conn = CreateConnection();

            var sql = "SELECT COUNT(*) FROM ScheduleExceptions WHERE RecurrenceGroupID = @RecurrenceGroupID AND IsActive = 1";
            return await conn.ExecuteScalarAsync<int>(sql, new { RecurrenceGroupID = recurrenceGroupId });
        }

        public async Task DeleteRecurringExceptionsAsync(Guid recurrenceGroupId)
        {
            var sql = "DELETE FROM ScheduleExceptions WHERE RecurrenceGroupID = @RecurrenceGroupID";

            using var connection = new SqlConnection(_connectionString);
            await connection.ExecuteAsync(sql, new { RecurrenceGroupID = recurrenceGroupId });
        }

        #endregion

        #region Exception Types

        public async Task<List<ExceptionType>> GetAllExceptionTypesAsync(int tenantId)
        {
            using var conn = CreateConnection();

            var sql = @"
                SELECT et.*, COUNT(se.ExceptionID) as ExceptionCount
                FROM ExceptionTypes et
                LEFT JOIN ScheduleExceptions se ON et.ExceptionTypeID = se.ExceptionTypeID
                WHERE et.TenantID = @TenantID
                GROUP BY et.ExceptionTypeID, et.TenantID, et.TypeName, et.Description, 
                         et.IsActive, et.SortOrder, et.CreatedDate, et.CreatedBy, 
                         et.ModifiedDate, et.ModifiedBy
                ORDER BY et.SortOrder, et.TypeName";

            var types = await conn.QueryAsync<ExceptionType>(sql, new { TenantID = tenantId });
            return types.ToList();
        }

        public async Task<List<ExceptionType>> GetActiveExceptionTypesAsync(int tenantId)
        {
            using var conn = CreateConnection();

            var sql = @"
                SELECT *
                FROM ExceptionTypes
                WHERE TenantID = @TenantID AND IsActive = 1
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

            if (exceptionType != null)
            {
                var exceptionsSql = @"
                    SELECT * FROM ScheduleExceptions WHERE ExceptionTypeID = @ExceptionTypeID";

                var exceptions = await conn.QueryAsync<ScheduleException>(exceptionsSql, new { ExceptionTypeID = exceptionTypeId });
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
                SortOrder = 99999,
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
                SortOrder = 0,
                ModifiedDate = GETDATE()
                WHERE ExceptionTypeID = @ExceptionTypeID";

            await conn.ExecuteAsync(sql, new { ExceptionTypeID = exceptionTypeId });
        }

        public async Task<int> GetExceptionCountByTypeAsync(int exceptionTypeId)
        {
            using var conn = CreateConnection();

            var sql = "SELECT COUNT(*) FROM ScheduleExceptions WHERE ExceptionTypeID = @ExceptionTypeID";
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

        #region Schedule Status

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

        public async Task<Dictionary<int, string>> GetScheduleStatusesBulkAsync(IEnumerable<int> scheduleIds, DateTime? checkDateTime = null)
        {
            using var conn = CreateConnection();

            var statusDict = new Dictionary<int, string>();
            var checkTime = checkDateTime ?? DateTime.Now;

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

        #endregion

        #region Tenants

        public async Task<List<Tenant>> GetAllTenantsAsync()
        {
            using var conn = CreateConnection();

            var sql = "SELECT * FROM Tenants WHERE IsActive = 1 ORDER BY TenantName";
            var tenants = await conn.QueryAsync<Tenant>(sql);
            return tenants.ToList();
        }

        public async Task<Tenant?> GetTenantByIdAsync(int tenantId)
        {
            var sql = "SELECT * FROM Tenants WHERE TenantID = @TenantID";

            using var connection = new SqlConnection(_connectionString);
            return await connection.QueryFirstOrDefaultAsync<Tenant>(sql, new { TenantID = tenantId });
        }

        #endregion

         // PART 2: User Access Methods - Phase 2 Updates
        
        #region PHASE 2: User Access - NEW UserID-based Methods

        /// <summary>
        /// PHASE 2: Get schedules user has access to (by UserID)
        /// Includes schedules from user's groups + ungrouped schedules
        /// </summary>
        public async Task<List<Schedule>> GetUserAccessibleSchedulesAsync(int userId, int? tenantId = null)
        {
            using var conn = CreateConnection();

            var sql = @"
                SELECT DISTINCT s.*, t.TenantName, t.TenantCode, t.IsActive as TenantIsActive
                FROM Schedules s
                INNER JOIN Tenants t ON s.TenantID = t.TenantID
                LEFT JOIN ScheduleGroupMembers sgm ON s.ScheduleID = sgm.ScheduleID
                LEFT JOIN UserGroupAccess uga ON sgm.GroupID = uga.GroupID AND uga.UserID = @UserID
                WHERE (@TenantID IS NULL OR s.TenantID = @TenantID)
                    AND s.IsActive = 1
                    AND (
                        uga.UserID IS NOT NULL
                        OR
                        sgm.GroupID IS NULL
                    )
                ORDER BY s.ScheduleName";

            var schedules = await conn.QueryAsync<Schedule, Tenant, Schedule>(
                sql,
                (schedule, tenant) =>
                {
                    schedule.Tenant = tenant;
                    return schedule;
                },
                new { UserID = userId, TenantID = tenantId },
                splitOn: "TenantName"
            );

            return schedules.ToList();
        }


        /// PHASE 2: Check if user can access schedule (by UserID)
        /// </summary>
        //public async Task<bool> CanUserAccessScheduleAsync(int userId, int scheduleId)
        //{
        //    using var conn = CreateConnection();

        //    var sql = @"
        //SELECT COUNT(*)
        //FROM Schedules s
        //LEFT JOIN ScheduleGroupMembers sgm ON s.ScheduleID = sgm.ScheduleID
        //LEFT JOIN UserGroupAccess uga ON sgm.GroupID = uga.GroupID
        //WHERE s.ScheduleID = @ScheduleID
        //    AND s.IsActive = 1
        //    AND (
        //        uga.UserID = @UserID
        //        OR
        //        sgm.GroupID IS NULL
        //    )";

        //    var count = await conn.ExecuteScalarAsync<int>(sql, new { ScheduleID = scheduleId, UserID = userId });
        //    return count > 0;
        //}

        /// <summary>
        /// PHASE 2: Check if user can edit schedule (by UserID)
        /// </summary>
        public async Task<bool> CanUserEditScheduleAsync(int userId, int scheduleId)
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
                (uga.UserID = @UserID AND uga.AccessLevel IN ('Edit', 'Admin'))
                OR
                sgm.GroupID IS NULL
            )";

            var count = await conn.ExecuteScalarAsync<int>(sql, new { ScheduleID = scheduleId, UserID = userId });
            return count > 0;
        }

        /// <summary>
        /// PHASE 2: Get schedules from user's groups only (by UserID)
        /// Does NOT include ungrouped schedules
        /// </summary>
        public async Task<List<Schedule>> GetSchedulesByUserGroupsAsync(int userId, int tenantId)
        {
            using var connection = new SqlConnection(_connectionString);

            var sql = @"
                SELECT DISTINCT s.*
                FROM Schedules s
                INNER JOIN ScheduleGroupMembers sgm ON s.ScheduleID = sgm.ScheduleID
                INNER JOIN UserGroupAccess uga ON sgm.GroupID = uga.GroupID
                WHERE s.TenantID = @TenantId
                  AND s.IsActive = 1
                  AND uga.UserID = @UserID
                ORDER BY s.ScheduleName";

            var schedules = await connection.QueryAsync<Schedule>(sql, new
            {
                UserID = userId,
                TenantId = tenantId
            });

            return schedules.AsList();
        }

        /// <summary>
        /// PHASE 2: Get groups user has access to (by UserID)
        /// </summary>
        public async Task<List<ScheduleGroup>> GetUserAccessibleGroupsAsync(int userId)
        {
            using var conn = CreateConnection();

            var sql = @"
                SELECT g.*, COUNT(DISTINCT s.ScheduleID) AS ScheduleCount
                FROM ScheduleGroups g
                INNER JOIN UserGroupAccess u ON g.GroupID = u.GroupID
                LEFT JOIN ScheduleGroupMembers m ON g.GroupID = m.GroupID
                LEFT JOIN Schedules s ON m.ScheduleID = s.ScheduleID AND s.IsActive = 1
                WHERE g.IsActive = 1 AND u.UserID = @UserID
                GROUP BY g.GroupID, g.GroupName, g.Description, g.TenantID, g.IsActive, g.CreatedDate, g.CreatedBy
                ORDER BY g.GroupName";

            var groups = await conn.QueryAsync<ScheduleGroup>(sql, new { UserID = userId });
            return groups.ToList();
        }

        /// <summary>
        /// PHASE 2: Check if user can edit schedule via group (by UserID)
        /// </summary>
        public async Task<bool> CanUserEditScheduleViaGroupAsync(int userId, int scheduleId)
        {
            using var connection = new SqlConnection(_connectionString);

            var sql = @"
                SELECT COUNT(*)
                FROM UserGroupAccess uga
                INNER JOIN ScheduleGroupMembers sgm ON uga.GroupID = sgm.GroupID
                WHERE uga.UserID = @UserID
                  AND sgm.ScheduleID = @ScheduleId
                  AND uga.AccessLevel IN ('Edit', 'Admin')";

            var count = await connection.ExecuteScalarAsync<int>(sql, new
            {
                UserID = userId,
                ScheduleId = scheduleId
            });

            return count > 0;
        }

        /// <summary>
        /// PHASE 2: Grant user access to group (by UserID)
        /// </summary>
        public async Task<bool> GrantUserAccessAsync(int userId, int groupId, string accessLevel, string grantedBy)
        {
            using var conn = CreateConnection();

            var checkSql = "SELECT COUNT(*) FROM UserGroupAccess WHERE UserID = @UserID AND GroupID = @GroupID";
            var exists = await conn.ExecuteScalarAsync<int>(checkSql, new { UserID = userId, GroupID = groupId }) > 0;

            if (exists)
            {
                var updateSql = @"
                    UPDATE UserGroupAccess
                    SET AccessLevel = @AccessLevel,
                        GrantedBy = @GrantedBy,
                        GrantedDate = GETDATE()
                    WHERE UserID = @UserID AND GroupID = @GroupID";

                var rows = await conn.ExecuteAsync(updateSql, new
                {
                    UserID = userId,
                    GroupID = groupId,
                    AccessLevel = accessLevel,
                    GrantedBy = grantedBy
                });

                return rows > 0;
            }
            else
            {
                // DELETE these 2 lines:
                var usernameSql = "SELECT Username FROM Users WHERE UserID = @UserID";
                var username = await conn.ExecuteScalarAsync<string>(usernameSql, new { UserID = userId });

                // CHANGE this INSERT:
                var insertSql = @"
        INSERT INTO UserGroupAccess (UserID, GroupID, AccessLevel, GrantedDate, GrantedBy)
        VALUES (@UserID, @GroupID, @AccessLevel, GETDATE(), @GrantedBy)";

                var rows = await conn.ExecuteAsync(insertSql, new
                {
                    UserID = userId,
                    // REMOVE: Username = username,
                    GroupID = groupId,
                    AccessLevel = accessLevel,
                    GrantedBy = grantedBy
                });

                return rows > 0;
            }
        }

        /// <summary>
        /// PHASE 2: Revoke user access from group (by UserID)
        /// </summary>
        public async Task<bool> RevokeUserAccessAsync(int userId, int groupId)
        {
            using var conn = CreateConnection();

            var sql = "DELETE FROM UserGroupAccess WHERE UserID = @UserID AND GroupID = @GroupID";
            var rows = await conn.ExecuteAsync(sql, new { UserID = userId, GroupID = groupId });
            return rows > 0;
        }

        /// <summary>
        /// PHASE 2: Check if user has access to group (by UserID)
        /// </summary>
        public async Task<bool> HasUserGroupAccessAsync(int userId, int groupId)
        {
            using var conn = CreateConnection();

            var sql = "SELECT COUNT(*) FROM UserGroupAccess WHERE UserID = @UserID AND GroupID = @GroupID";
            var count = await conn.ExecuteScalarAsync<int>(sql, new { UserID = userId, GroupID = groupId });
            return count > 0;
        }

        /// <summary>
        /// PHASE 2: Get user's access level for group (by UserID)
        /// </summary>
        public async Task<string?> GetUserGroupAccessLevelAsync(int userId, int groupId)
        {
            using var conn = CreateConnection();

            var sql = "SELECT AccessLevel FROM UserGroupAccess WHERE UserID = @UserID AND GroupID = @GroupID";
            return await conn.QueryFirstOrDefaultAsync<string>(sql, new { UserID = userId, GroupID = groupId });
        }

        #endregion
        /// <summary>
        /// Check if user can access schedule (by UserID)
        /// </summary>
        public async Task<bool> CanUserAccessScheduleAsync(int userId, int scheduleId)
        {
            using var conn = CreateConnection();

            var sql = @"
        SELECT COUNT(*)
        FROM Schedules s
        LEFT JOIN ScheduleGroupMembers sgm ON s.ScheduleID = sgm.ScheduleID
        LEFT JOIN UserGroupAccess uga ON sgm.GroupID = uga.GroupID AND uga.UserID = @UserID
        WHERE s.ScheduleID = @ScheduleID
            AND s.IsActive = 1
            AND (
                uga.UserID IS NOT NULL
                OR
                sgm.GroupID IS NULL
            )";

            var count = await conn.ExecuteScalarAsync<int>(sql, new { ScheduleID = scheduleId, UserID = userId });
            return count > 0;
        }

        /// <summary>
        /// Check if user can edit schedule (by UserID)
        /// </summary>
        //public async Task<bool> CanUserEditScheduleAsync(int userId, int scheduleId)
        //{
        //    using var conn = CreateConnection();

        //    var sql = @"
        //SELECT COUNT(*)
        //FROM Schedules s
        //LEFT JOIN ScheduleGroupMembers sgm ON s.ScheduleID = sgm.ScheduleID
        //LEFT JOIN UserGroupAccess uga ON sgm.GroupID = uga.GroupID AND uga.UserID = @UserID
        //WHERE s.ScheduleID = @ScheduleID
        //    AND s.IsActive = 1
        //    AND (
        //        (uga.UserID IS NOT NULL AND uga.AccessLevel IN ('Edit', 'Admin'))
        //        OR
        //        sgm.GroupID IS NULL
        //    )";

        //    var count = await conn.ExecuteScalarAsync<int>(sql, new { ScheduleID = scheduleId, UserID = userId });
        //    return count > 0;
        //}

        // ============================================================================
        // ALSO ADD THESE OLD USERNAME VERSIONS (backward compatibility wrapper)
        // ============================================================================

        public async Task<bool> CanUserAccessScheduleAsync(string username, int scheduleId)
        {
            using var conn = CreateConnection();

            var userId = await conn.ExecuteScalarAsync<int>(
                "SELECT UserID FROM Users WHERE Username = @Username",
                new { Username = username });

            if (userId == 0)
                return false;

            return await CanUserAccessScheduleAsync(userId, scheduleId);
        }

        public async Task<bool> CanUserEditScheduleAsync(string username, int scheduleId)
        {
            using var conn = CreateConnection();

            var userId = await conn.ExecuteScalarAsync<int>(
                "SELECT UserID FROM Users WHERE Username = @Username",
                new { Username = username });

            if (userId == 0)
                return false;

            return await CanUserEditScheduleAsync(userId, scheduleId);
        }






        #region PHASE 2: Backward Compatible - Username-based Methods

        /// <summary>
        /// BACKWARD COMPATIBLE: Get schedules user has access to (by Username)
        /// Converts Username to UserID and calls new method
        /// </summary>
        //public async Task<List<Schedule>> GetUserAccessibleSchedulesAsync(string username, int? tenantId = null)
        //{
        //    using var conn = CreateConnection();

        //    var userId = await conn.ExecuteScalarAsync<int>(
        //        "SELECT UserID FROM Users WHERE Username = @Username",
        //        new { Username = username });

        //    if (userId == 0)
        //        return new List<Schedule>();

        //    return await GetUserAccessibleSchedulesAsync(userId, tenantId);
        //}

        /// <summary>
        /// BACKWARD COMPATIBLE: Get schedules user has access to (by Username, no tenant)
        /// </summary>
        //public async Task<List<Schedule>> GetUserAccessibleSchedulesAsync(string username)
        //{
        //    return await GetUserAccessibleSchedulesAsync(username, null);
        //}

        /// <summary>
        /// BACKWARD COMPATIBLE: Get schedules from user's groups (by Username)
        /// </summary>
        //public async Task<List<Schedule>> GetSchedulesByUserGroupsAsync(string username, int tenantId)
        //{
        //    using var conn = CreateConnection();

        //    var userId = await conn.ExecuteScalarAsync<int>(
        //        "SELECT UserID FROM Users WHERE Username = @Username",
        //        new { Username = username });

        //    if (userId == 0)
        //        return new List<Schedule>();

        //    return await GetSchedulesByUserGroupsAsync(userId, tenantId);
        //}

        /// <summary>
        /// BACKWARD COMPATIBLE: Get groups user has access to (by Username)
        /// </summary>
        //public async Task<List<ScheduleGroup>> GetUserAccessibleGroupsAsync(string username)
        //{
        //    using var conn = CreateConnection();

        //    var userId = await conn.ExecuteScalarAsync<int>(
        //        "SELECT UserID FROM Users WHERE Username = @Username",
        //        new { Username = username });

        //    if (userId == 0)
        //        return new List<ScheduleGroup>();

        //    return await GetUserAccessibleGroupsAsync(userId);
        //}

        /// <summary>
        /// BACKWARD COMPATIBLE: Check if user can edit schedule (by Username)
        /// </summary>
        //public async Task<bool> CanUserEditScheduleViaGroupAsync(string username, int scheduleId)
        //{
        //    using var conn = CreateConnection();

        //    var userId = await conn.ExecuteScalarAsync<int>(
        //        "SELECT UserID FROM Users WHERE Username = @Username",
        //        new { Username = username });

        //    if (userId == 0)
        //        return false;

        //    return await CanUserEditScheduleViaGroupAsync(userId, scheduleId);
        //}

        /// <summary>
        /// BACKWARD COMPATIBLE: Grant user access (by Username)
        /// </summary>
        //public async Task<bool> GrantUserAccessAsync(string username, int groupId, string accessLevel, string grantedBy)
        //{
        //    using var conn = CreateConnection();

        //    var userId = await conn.ExecuteScalarAsync<int>(
        //        "SELECT UserID FROM Users WHERE Username = @Username",
        //        new { Username = username });

        //    if (userId == 0)
        //        return false;

        //    return await GrantUserAccessAsync(userId, groupId, accessLevel, grantedBy);
        //}

        /// <summary>
        /// BACKWARD COMPATIBLE: Revoke user access (by Username)
        /// </summary>
        //public async Task<bool> RevokeUserAccessAsync(string username, int groupId)
        //{
        //    using var conn = CreateConnection();

        //    var userId = await conn.ExecuteScalarAsync<int>(
        //        "SELECT UserID FROM Users WHERE Username = @Username",
        //        new { Username = username });

        //    if (userId == 0)
        //        return false;

        //    return await RevokeUserAccessAsync(userId, groupId);
        //}

        /// <summary>
        /// BACKWARD COMPATIBLE: Check if user has access (by Username)
        /// </summary>
        //public async Task<bool> HasUserGroupAccessAsync(string username, int groupId)
        //{
        //    using var conn = CreateConnection();

        //    var userId = await conn.ExecuteScalarAsync<int>(
        //        "SELECT UserID FROM Users WHERE Username = @Username",
        //        new { Username = username });

        //    if (userId == 0)
        //        return false;

        //    return await HasUserGroupAccessAsync(userId, groupId);
        //}

        /// <summary>
        /// BACKWARD COMPATIBLE: Get user access level (by Username) - Legacy method name
        /// </summary>
        //public async Task<string?> GetUserAccessLevelAsync(string username, int groupId)
        //{
        //    return await GetUserGroupAccessLevelAsync(username, groupId);
        //}

        ///// <summary>
        ///// BACKWARD COMPATIBLE: Get user access level (by Username)
        ///// </summary>
        //public async Task<string?> GetUserGroupAccessLevelAsync(string username, int groupId)
        //{
        //    using var conn = CreateConnection();

        //    var userId = await conn.ExecuteScalarAsync<int>(
        //        "SELECT UserID FROM Users WHERE Username = @Username",
        //        new { Username = username });

        //    if (userId == 0)
        //        return null;

        //    return await GetUserGroupAccessLevelAsync(userId, groupId);
        //}

        #endregion

        #region Schedule Groups

        public async Task<List<ScheduleGroup>> GetAllGroupsAsync()
        {
            using var conn = CreateConnection();

            var sql = @"
                SELECT g.*, COUNT(DISTINCT s.ScheduleID) AS ScheduleCount
                FROM ScheduleGroups g
                LEFT JOIN ScheduleGroupMembers m ON g.GroupID = m.GroupID
                LEFT JOIN Schedules s ON m.ScheduleID = s.ScheduleID AND s.IsActive = 1
                WHERE g.IsActive = 1
                GROUP BY g.GroupID, g.GroupName, g.Description, g.TenantID, g.IsActive, g.CreatedDate, g.CreatedBy
                ORDER BY g.GroupName";

            var groups = await conn.QueryAsync<ScheduleGroup>(sql);
            return groups.ToList();
        }

        public async Task<ScheduleGroup?> GetGroupByIdAsync(int groupId)
        {
            using var conn = CreateConnection();

            var sql = "SELECT * FROM ScheduleGroups WHERE GroupID = @GroupID";
            var group = await conn.QueryFirstOrDefaultAsync<ScheduleGroup>(sql, new { GroupID = groupId });

            if (group != null)
            {
                group.Schedules = (await GetSchedulesInGroupAsync(groupId)).ToList();
                group.ScheduleCount = group.Schedules.Count;  // ADD THIS LINE
            }

            return group;
        }

        public async Task<int> CreateGroupAsync(ScheduleGroup group)
        {
            using var conn = CreateConnection();

            var sql = @"
                INSERT INTO ScheduleGroups (GroupName, Description, TenantID, IsActive, CreatedDate, CreatedBy)
                VALUES (@GroupName, @Description, @TenantID, @IsActive, GETDATE(), @CreatedBy);
                SELECT CAST(SCOPE_IDENTITY() as int);";

            return await conn.ExecuteScalarAsync<int>(sql, group);
        }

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

        public async Task<bool> DeleteGroupAsync(int groupId)
        {
            using var conn = CreateConnection();

            await conn.ExecuteAsync("DELETE FROM ScheduleGroupMembers WHERE GroupID = @GroupID", new { GroupID = groupId });
            await conn.ExecuteAsync("DELETE FROM UserGroupAccess WHERE GroupID = @GroupID", new { GroupID = groupId });

            var deleteGroupSql = "DELETE FROM ScheduleGroups WHERE GroupID = @GroupID";
            var rows = await conn.ExecuteAsync(deleteGroupSql, new { GroupID = groupId });

            return rows > 0;
        }

        #endregion

        #region Group Members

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

        public async Task<bool> RemoveScheduleFromGroupAsync(int groupId, int scheduleId)
        {
            using var conn = CreateConnection();

            var sql = "DELETE FROM ScheduleGroupMembers WHERE GroupID = @GroupID AND ScheduleID = @ScheduleID";
            var rows = await conn.ExecuteAsync(sql, new { GroupID = groupId, ScheduleID = scheduleId });
            return rows > 0;
        }

        #endregion

        #region User Group Access Items

        public async Task<List<UserGroupAccessItem>> GetGroupUserAccessAsync(int groupId)
        {
            using var conn = CreateConnection();

            var sql = @"
                    SELECT 
                    uga.AccessID,
                    uga.UserID,    -- ✅ Use UserID instead
                    uga.GroupID,
                    uga.AccessLevel,
                    uga.GrantedDate,
                    uga.GrantedBy,
                    sg.GroupName,
                    u.Username,    -- ✅ Get from Users table
                    u.DisplayName
                    FROM UserGroupAccess uga
                    INNER JOIN ScheduleGroups sg ON uga.GroupID = sg.GroupID
                    INNER JOIN Users u ON uga.UserID = u.UserID  -- ✅ Join to Users
                    WHERE uga.GroupID = @GroupID
                    ORDER BY u.DisplayName, u.Username";

            var result = await conn.QueryAsync<UserGroupAccessItem>(sql, new { GroupID = groupId });
            return result.ToList();
        }

        #endregion

        #region Ungrouped Schedules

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

        #endregion

        #region Schedule Permissions

        //public async Task<bool> CanUserAccessScheduleAsync(string username, int scheduleId)
        //{
        //    using var conn = CreateConnection();

        //    var sql = @"
        //        SELECT COUNT(*)
        //        FROM Schedules s
        //        LEFT JOIN ScheduleGroupMembers sgm ON s.ScheduleID = sgm.ScheduleID
        //        LEFT JOIN UserGroupAccess uga ON sgm.GroupID = uga.GroupID
        //        WHERE s.ScheduleID = @ScheduleID
        //            AND s.IsActive = 1
        //            AND (
        //                uga.Username = @Username
        //                OR
        //                sgm.GroupID IS NULL
        //            )";

        //    var count = await conn.ExecuteScalarAsync<int>(sql, new { ScheduleID = scheduleId, Username = username });
        //    return count > 0;
        //}

        //public async Task<bool> CanUserEditScheduleAsync(string username, int scheduleId)
        //{
        //    using var conn = CreateConnection();

        //    var sql = @"
        //        SELECT COUNT(*)
        //        FROM Schedules s
        //        LEFT JOIN ScheduleGroupMembers sgm ON s.ScheduleID = sgm.ScheduleID
        //        LEFT JOIN UserGroupAccess uga ON sgm.GroupID = uga.GroupID
        //        WHERE s.ScheduleID = @ScheduleID
        //            AND s.IsActive = 1
        //            AND (
        //                (uga.Username = @Username AND uga.AccessLevel IN ('Edit', 'Admin'))
        //                OR
        //                sgm.GroupID IS NULL
        //            )";

        //    var count = await conn.ExecuteScalarAsync<int>(sql, new { ScheduleID = scheduleId, Username = username });
        //    return count > 0;
        //}

        #endregion

        #region Helper Methods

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

            return results
                .GroupBy(r => r.ScheduleID)
                .ToDictionary(
                    g => g.Key,
                    g => g.Select(x => x.GroupName).ToList()
                );
        }

        #endregion
    }
}
