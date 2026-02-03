using Dapper;
using Microsoft.AspNetCore.Identity;
using Microsoft.Data.SqlClient;
using SchedulerWeb.Models;
using System.Security.Claims;


namespace SchedulerWeb.Services
{
    public class UserService : IUserService
    {
        private readonly IHttpContextAccessor _httpContextAccessor;
        private readonly string _connectionString;

        public UserService(IHttpContextAccessor httpContextAccessor, IConfiguration configuration)
        {
            _httpContextAccessor = httpContextAccessor;
            _connectionString = configuration.GetConnectionString("DefaultConnection")
                ?? throw new ArgumentNullException("Connection string not found");
        }

        public async Task<AppUser?> GetCurrentUserAsync()
        {
            var username = _httpContextAccessor.HttpContext?.User?.Identity?.Name;
            if (string.IsNullOrEmpty(username))
                return null;

            return await GetUserByUsernameAsync(username);
        }

        //public async Task<AppUser?> GetUserByUsernameAsync(string username)
        //{
        //    using var conn = new SqlConnection(_connectionString);

        //    var sql = @"
        //        SELECT * FROM Users WHERE Username = @Username AND IsActive = 1";

        //    var user = await conn.QueryFirstOrDefaultAsync<AppUser>(sql, new { Username = username });

        //    if (user != null)
        //    {
        //        // Load tenant access
        //        var tenantAccessSql = @"
        //            SELECT ta.*, t.*
        //            FROM UserTenantAccess ta
        //            INNER JOIN Tenants t ON ta.TenantID = t.TenantID
        //            WHERE ta.UserID = @UserID AND t.IsActive = 1";

        //        var tenantAccess = await conn.QueryAsync<UserTenantAccess, Tenant, UserTenantAccess>(
        //            tenantAccessSql,
        //            (access, tenant) =>
        //            {
        //                access.Tenant = tenant;
        //                return access;
        //            },
        //            new { UserID = user.UserID },
        //            splitOn: "TenantID"
        //        );

        //        user.TenantAccess = tenantAccess.ToList();
        //    }

        //    return user;
        //}

        public async Task<AppUser?> GetUserByUsernameAsync(string username, int? tenantId = null)
        {
            using var conn = new SqlConnection(_connectionString);

            var sql = @"
        SELECT * FROM Users 
        WHERE Username = @Username 
          AND IsActive = 1
          AND (@TenantID IS NULL OR TenantID = @TenantID)";

            var user = await conn.QueryFirstOrDefaultAsync<AppUser>(sql, new
            {
                Username = username,
                TenantID = tenantId
            });

            if (user != null)
            {
                // Load tenant access
                var tenantAccessSql = @"
            SELECT ta.*, t.*
            FROM UserTenantAccess ta
            INNER JOIN Tenants t ON ta.TenantID = t.TenantID
            WHERE ta.UserID = @UserID AND t.IsActive = 1";

                var tenantAccess = await conn.QueryAsync<UserTenantAccess, Tenant, UserTenantAccess>(
                    tenantAccessSql,
                    (access, tenant) =>
                    {
                        access.Tenant = tenant;
                        return access;
                    },
                    new { UserID = user.UserID },
                    splitOn: "TenantID"
                );

                user.TenantAccess = tenantAccess.ToList();

                // NEW: Load the user's primary tenant
                var tenantSql = "SELECT * FROM Tenants WHERE TenantID = @TenantID";
                user.Tenant = await conn.QueryFirstOrDefaultAsync<Tenant>(tenantSql, new { TenantID = user.TenantID });
            }

            return user;
        }


        //public async Task<AppUser?> AuthenticateAsync(string username, string pin)
        //{
        //    using var conn = new SqlConnection(_connectionString);

        //    // Check if account is locked
        //    var lockCheckSql = @"
        //        SELECT LockoutEnd 
        //        FROM Users 
        //        WHERE Username = @Username AND IsActive = 1";

        //    var lockoutEnd = await conn.QueryFirstOrDefaultAsync<DateTime?>(lockCheckSql, new { Username = username });

        //    if (lockoutEnd.HasValue && lockoutEnd.Value > DateTime.Now)
        //    {
        //        return null;
        //    }

        //    // Get user first (need to verify hashed PIN)
        //    var sql = @"
        //        SELECT * 
        //        FROM Users 
        //        WHERE Username = @Username 
        //            AND IsActive = 1";

        //    var user = await conn.QueryFirstOrDefaultAsync<AppUser>(sql, new { Username = username });

        //    if (user == null)
        //    {
        //        await conn.ExecuteAsync(@"
        //            UPDATE Users 
        //            SET FailedLoginAttempts = ISNULL(FailedLoginAttempts, 0) + 1,
        //                LockoutEnd = CASE 
        //                    WHEN ISNULL(FailedLoginAttempts, 0) + 1 >= 5 
        //                    THEN DATEADD(MINUTE, 15, GETDATE())
        //                    ELSE NULL
        //                END
        //            WHERE Username = @Username",
        //            new { Username = username });

        //        return null;
        //    }

        //    // Verify hashed PIN
        //    var hasher = new PasswordHasher<AppUser>();
        //    var result = hasher.VerifyHashedPassword(user, user.PinHash ?? "", pin);


        //    if (result == PasswordVerificationResult.Success)
        //        //if (result == Microsoft.AspNetCore.Identity.PasswordVerificationResult.Success)
        //    {
        //        // Reset failed login attempts on successful login
        //        await conn.ExecuteAsync(
        //            "UPDATE Users SET FailedLoginAttempts = 0, LockoutEnd = NULL, LastLoginDate = GETDATE() WHERE Username = @Username",
        //            new { Username = username });

        //        // Load tenant access
        //        var tenantAccessSql = @"
        //            SELECT ta.*, t.*
        //            FROM UserTenantAccess ta
        //            INNER JOIN Tenants t ON ta.TenantID = t.TenantID
        //            WHERE ta.UserID = @UserID AND t.IsActive = 1";

        //        var tenantAccess = await conn.QueryAsync<UserTenantAccess, Tenant, UserTenantAccess>(
        //            tenantAccessSql,
        //            (access, tenant) =>
        //            {
        //                access.Tenant = tenant;
        //                return access;
        //            },
        //            new { UserID = user.UserID },
        //            splitOn: "TenantID"
        //        );

        //        user.TenantAccess = tenantAccess.ToList();
        //        return user;
        //    }
        //    else
        //    {
        //        // Increment failed login attempts
        //        await conn.ExecuteAsync(@"
        //            UPDATE Users 
        //            SET FailedLoginAttempts = ISNULL(FailedLoginAttempts, 0) + 1,
        //                LockoutEnd = CASE 
        //                    WHEN ISNULL(FailedLoginAttempts, 0) + 1 >= 5 
        //                    THEN DATEADD(MINUTE, 15, GETDATE())
        //                    ELSE NULL
        //                END
        //            WHERE Username = @Username",
        //            new { Username = username });

        //        return null;
        //    }
        //}


        public async Task<AppUser?> AuthenticateAsync(string username, string pin, int? tenantId = null)
        {
            using var conn = new SqlConnection(_connectionString);

            // Check if account is locked
            var lockCheckSql = @"
        SELECT LockoutEnd 
        FROM Users 
        WHERE Username = @Username 
          AND IsActive = 1
          AND (@TenantID IS NULL OR TenantID = @TenantID)";

            var lockoutEnd = await conn.QueryFirstOrDefaultAsync<DateTime?>(lockCheckSql, new
            {
                Username = username,
                TenantID = tenantId
            });

            if (lockoutEnd.HasValue && lockoutEnd.Value > DateTime.Now)
            {
                return null;
            }

            // Get user (with tenant filter if specified)
            var sql = @"
        SELECT * 
        FROM Users 
        WHERE Username = @Username 
            AND IsActive = 1
            AND (@TenantID IS NULL OR TenantID = @TenantID)";

            var user = await conn.QueryFirstOrDefaultAsync<AppUser>(sql, new
            {
                Username = username,
                TenantID = tenantId
            });

            if (user == null)
            {
                // Handle failed login attempt
                await conn.ExecuteAsync(@"
            UPDATE Users 
            SET FailedLoginAttempts = ISNULL(FailedLoginAttempts, 0) + 1,
                LockoutEnd = CASE 
                    WHEN ISNULL(FailedLoginAttempts, 0) + 1 >= 5 
                    THEN DATEADD(MINUTE, 15, GETDATE())
                    ELSE NULL
                END
            WHERE Username = @Username
              AND (@TenantID IS NULL OR TenantID = @TenantID)",
                    new { Username = username, TenantID = tenantId });

                return null;
            }

            // Verify hashed PIN
            var hasher = new PasswordHasher<AppUser>();
            var result = hasher.VerifyHashedPassword(user, user.PinHash ?? "", pin);

            if (result == PasswordVerificationResult.Success)
            {
                // Reset failed login attempts on successful login
                await conn.ExecuteAsync(
                    "UPDATE Users SET FailedLoginAttempts = 0, LockoutEnd = NULL, LastLoginDate = GETDATE() WHERE UserID = @UserID",
                    new { UserID = user.UserID });

                // Load tenant access
                var tenantAccessSql = @"
            SELECT ta.*, t.*
            FROM UserTenantAccess ta
            INNER JOIN Tenants t ON ta.TenantID = t.TenantID
            WHERE ta.UserID = @UserID AND t.IsActive = 1";

                var tenantAccess = await conn.QueryAsync<UserTenantAccess, Tenant, UserTenantAccess>(
                    tenantAccessSql,
                    (access, tenant) =>
                    {
                        access.Tenant = tenant;
                        return access;
                    },
                    new { UserID = user.UserID },
                    splitOn: "TenantID"
                );

                user.TenantAccess = tenantAccess.ToList();

                // NEW: Load the user's primary tenant
                var tenantSql = "SELECT * FROM Tenants WHERE TenantID = @TenantID";
                user.Tenant = await conn.QueryFirstOrDefaultAsync<Tenant>(tenantSql, new { TenantID = user.TenantID });

                return user;
            }
            else
            {
                // Increment failed login attempts
                await conn.ExecuteAsync(@"
            UPDATE Users 
            SET FailedLoginAttempts = ISNULL(FailedLoginAttempts, 0) + 1,
                LockoutEnd = CASE 
                    WHEN ISNULL(FailedLoginAttempts, 0) + 1 >= 5 
                    THEN DATEADD(MINUTE, 15, GETDATE())
                    ELSE NULL
                END
            WHERE UserID = @UserID",
                    new { UserID = user.UserID });

                return null;
            }
        }

        public async Task<AppUser> GetOrCreateUserAsync(string username, string displayName)
        {
            using var conn = new SqlConnection(_connectionString);

            var sql = "SELECT * FROM Users WHERE Username = @Username";
            var user = await conn.QueryFirstOrDefaultAsync<AppUser>(sql, new { Username = username });

            if (user == null)
            {
                var insertSql = @"
                    INSERT INTO Users (Username, DisplayName, IsAdmin, IsActive, CreatedDate)
                    VALUES (@Username, @DisplayName, 0, 1, GETDATE());
                    SELECT CAST(SCOPE_IDENTITY() as int);";

                var userId = await conn.ExecuteScalarAsync<int>(insertSql, new { Username = username, DisplayName = displayName });

                user = await conn.QueryFirstOrDefaultAsync<AppUser>("SELECT * FROM Users WHERE UserID = @UserID", new { UserID = userId });
            }

            return user!;
        }

        public async Task UpdateLastLoginAsync(int userId)
        {
            using var conn = new SqlConnection(_connectionString);
            await conn.ExecuteAsync("UPDATE Users SET LastLoginDate = GETDATE() WHERE UserID = @UserID", new { UserID = userId });
        }

        public async Task SetPinAsync(int userId, string pin)
        {
            using var conn = new SqlConnection(_connectionString);

            // Hash the PIN before storing
            var hasher = new PasswordHasher<AppUser>();
            var tempUser = new AppUser { UserID = userId };
            var hashedPin = hasher.HashPassword(tempUser, pin);

            await conn.ExecuteAsync("UPDATE Users SET PinHash = @Pin WHERE UserID = @UserID", new { UserID = userId, Pin = hashedPin });
        }

        //public async Task<bool> CanUserAccessTenantAsync(string username, int tenantId)
        //{
        //    using var conn = new SqlConnection(_connectionString);

        //    var sql = @"
        //        SELECT COUNT(*) 
        //        FROM UserTenantAccess ta
        //        INNER JOIN Users u ON ta.UserID = u.UserID
        //        WHERE u.Username = @Username AND ta.TenantID = @TenantID";

        //    var count = await conn.ExecuteScalarAsync<int>(sql, new { Username = username, TenantID = tenantId });
        //    return count > 0;
        //}

        // REPLACE IT WITH THIS:
        public async Task<bool> CanUserAccessTenantAsync(string username, int tenantId)
        {
            using var conn = new SqlConnection(_connectionString);

            var userId = await conn.ExecuteScalarAsync<int>(
                "SELECT UserID FROM Users WHERE Username = @Username",
                new { Username = username });

            if (userId == 0)
                return false;

            return await CanUserAccessTenantAsync(userId, tenantId);
        }


        // NEW: UserID-based version
        public async Task<bool> CanUserAccessTenantAsync(int userId, int tenantId)
        {
            using var conn = new SqlConnection(_connectionString);

            var sql = @"
        SELECT COUNT(*) 
        FROM UserTenantAccess 
        WHERE UserID = @UserID AND TenantID = @TenantID";

            var count = await conn.ExecuteScalarAsync<int>(sql, new { UserID = userId, TenantID = tenantId });
            return count > 0;
        }

        // NEW: UserID-based version
        public async Task<bool> CanUserEditTenantAsync(int userId, int tenantId)
        {
            using var conn = new SqlConnection(_connectionString);

            var sql = @"
        SELECT COUNT(*) 
        FROM UserTenantAccess 
        WHERE UserID = @UserID 
          AND TenantID = @TenantID 
          AND CanEdit = 1";

            var count = await conn.ExecuteScalarAsync<int>(sql, new { UserID = userId, TenantID = tenantId });
            return count > 0;
        }


        // REPLACE IT WITH THIS:
        public async Task<bool> CanUserEditTenantAsync(string username, int tenantId)
        {
            using var conn = new SqlConnection(_connectionString);

            var userId = await conn.ExecuteScalarAsync<int>(
                "SELECT UserID FROM Users WHERE Username = @Username",
                new { Username = username });

            if (userId == 0)
                return false;

            return await CanUserEditTenantAsync(userId, tenantId);
        }

        //public async Task<bool> CanUserEditTenantAsync(string username, int tenantId)
        //{
        //    using var conn = new SqlConnection(_connectionString);

        //    var sql = @"
        //        SELECT COUNT(*) 
        //        FROM UserTenantAccess ta
        //        INNER JOIN Users u ON ta.UserID = u.UserID
        //        WHERE u.Username = @Username AND ta.TenantID = @TenantID AND ta.CanEdit = 1";

        //    var count = await conn.ExecuteScalarAsync<int>(sql, new { Username = username, TenantID = tenantId });
        //    return count > 0;
        //}

        public async Task<List<AppUser>> GetAllUsersAsync()
        {
            using var conn = new SqlConnection(_connectionString);

            var sql = "SELECT * FROM Users WHERE IsActive = 1 ORDER BY DisplayName";
            var users = await conn.QueryAsync<AppUser>(sql);
            return users.ToList();
        }

        //public async Task<AppUser?> GetUserByIdAsync(int userId)
        //{
        //    using var conn = new SqlConnection(_connectionString);

        //    var sql = "SELECT * FROM Users WHERE UserID = @UserID";
        //    var user = await conn.QueryFirstOrDefaultAsync<AppUser>(sql, new { UserID = userId });

        //    if (user != null)
        //    {
        //        // Load tenant access
        //        var tenantAccessSql = @"
        //            SELECT ta.*, t.*
        //            FROM UserTenantAccess ta
        //            INNER JOIN Tenants t ON ta.TenantID = t.TenantID
        //            WHERE ta.UserID = @UserID";

        //        var tenantAccess = await conn.QueryAsync<UserTenantAccess, Tenant, UserTenantAccess>(
        //            tenantAccessSql,
        //            (access, tenant) =>
        //            {
        //                access.Tenant = tenant;
        //                return access;
        //            },
        //            new { UserID = userId },
        //            splitOn: "TenantID"
        //        );

        //        user.TenantAccess = tenantAccess.ToList();
        //    }

        //    return user;
        //}

        public async Task<AppUser?> GetUserByIdAsync(int userId)
        {
            using var conn = new SqlConnection(_connectionString);

            var sql = "SELECT * FROM Users WHERE UserID = @UserID";
            var user = await conn.QueryFirstOrDefaultAsync<AppUser>(sql, new { UserID = userId });

            if (user != null)
            {
                // Load tenant access
                var tenantAccessSql = @"
            SELECT ta.*, t.*
            FROM UserTenantAccess ta
            INNER JOIN Tenants t ON ta.TenantID = t.TenantID
            WHERE ta.UserID = @UserID";

                var tenantAccess = await conn.QueryAsync<UserTenantAccess, Tenant, UserTenantAccess>(
                    tenantAccessSql,
                    (access, tenant) =>
                    {
                        access.Tenant = tenant;
                        return access;
                    },
                    new { UserID = userId },
                    splitOn: "TenantID"
                );

                user.TenantAccess = tenantAccess.ToList();

                // NEW: Load the user's primary tenant
                var tenantSql = "SELECT * FROM Tenants WHERE TenantID = @TenantID";
                user.Tenant = await conn.QueryFirstOrDefaultAsync<Tenant>(tenantSql, new { TenantID = user.TenantID });
            }

            return user;
        }

        public int? GetCurrentUserId()
        {
            var userIdClaim = _httpContextAccessor.HttpContext?.User?.FindFirst(ClaimTypes.NameIdentifier);
            if (userIdClaim != null && int.TryParse(userIdClaim.Value, out int userId))
            {
                return userId;
            }
            return null;
        }


        //public async Task<int> CreateUserAsync(AppUser user)
        //{
        //    using var conn = new SqlConnection(_connectionString);

        //    var sql = @"
        //        INSERT INTO Users (Username, DisplayName, PinHash, IsAdmin, IsActive, CreatedDate)
        //        VALUES (@Username, @DisplayName, @PinHash, @IsAdmin, @IsActive, GETDATE());
        //        SELECT CAST(SCOPE_IDENTITY() as int);";

        //    return await conn.ExecuteScalarAsync<int>(sql, user);
        //}


        public async Task<int> CreateUserAsync(AppUser user)
        {
            using var conn = new SqlConnection(_connectionString);

            var sql = @"
        INSERT INTO Users (Username, TenantID, DisplayName, PinHash, IsAdmin, IsActive, CreatedDate)
        VALUES (@Username, @TenantID, @DisplayName, @PinHash, @IsAdmin, @IsActive, GETDATE());
        SELECT CAST(SCOPE_IDENTITY() as int);";

            return await conn.ExecuteScalarAsync<int>(sql, user);
        }

        public async Task<bool> UpdateUserAsync(AppUser user)
        {
            using var conn = new SqlConnection(_connectionString);

            var sql = @"
                UPDATE Users
                SET DisplayName = @DisplayName,
                    PinHash = @PinHash,
                    IsAdmin = @IsAdmin,
                    IsActive = @IsActive
                WHERE UserID = @UserID";

            var rows = await conn.ExecuteAsync(sql, user);
            return rows > 0;
        }

        public async Task<bool> DeleteUserAsync(int userId)
        {
            using var conn = new SqlConnection(_connectionString);

            var sql = "UPDATE Users SET IsActive = 0 WHERE UserID = @UserID";
            var rows = await conn.ExecuteAsync(sql, new { UserID = userId });
            return rows > 0;
        }
    }
}