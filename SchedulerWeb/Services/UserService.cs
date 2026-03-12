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
        private readonly string _nextccConnectionString;
        private readonly IHttpClientFactory _httpClientFactory;
        private readonly ILogger<UserService> _logger;

        public UserService(
            IHttpContextAccessor httpContextAccessor,
            IConfiguration configuration,
            IHttpClientFactory httpClientFactory,
            ILogger<UserService> logger)
        {
            _httpContextAccessor = httpContextAccessor;
            _connectionString = configuration.GetConnectionString("DefaultConnection")
                ?? throw new ArgumentNullException("DefaultConnection not found");
            _nextccConnectionString = configuration.GetConnectionString("TenantConnection")
                ?? throw new ArgumentNullException("TenantConnection not found");
            _httpClientFactory = httpClientFactory;
            _logger = logger;
        }

        public async Task<AppUser?> GetCurrentUserAsync()
        {
            var username = _httpContextAccessor.HttpContext?.User?.Identity?.Name;
            if (string.IsNullOrEmpty(username))
                return null;

            return await GetUserByUsernameAsync(username);
        }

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

                var tenantSql = "SELECT * FROM Tenants WHERE TenantID = @TenantID";
                user.Tenant = await conn.QueryFirstOrDefaultAsync<Tenant>(tenantSql, new { TenantID = user.TenantID });
            }

            return user;
        }

        public async Task<AppUser?> AuthenticateAsync(string username, string pin, int? tenantId = null)
        {
            using var conn = new SqlConnection(_connectionString);

            // Check lockout first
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
                return null;

            // Get user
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
                return null;

            bool authenticated = false;

            if (user.UserRole == UserRole.Sysadmin)
            {
                // Sysadmin: verify locally against PinHash
                var hasher = new PasswordHasher<AppUser>();
                var result = hasher.VerifyHashedPassword(user, user.PinHash ?? "", pin);
                authenticated = result == PasswordVerificationResult.Success;
                _logger.LogInformation("Sysadmin local auth for {Username}: {Result}", username, authenticated);
            }
            else
            {
                // All other users: encrypt password and verify against nextccdb.cc_user
                authenticated = await VerifyAgainstNextccdbAsync(username, pin, user.TenantID);
                _logger.LogInformation("nextccdb auth for {Username}: {Result}", username, authenticated);
            }

            if (authenticated)
            {
                await conn.ExecuteAsync(
                    "UPDATE Users SET FailedLoginAttempts = 0, LockoutEnd = NULL, LastLoginDate = GETDATE() WHERE UserID = @UserID",
                    new { UserID = user.UserID });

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

                var tenantSql = "SELECT * FROM Tenants WHERE TenantID = @TenantID";
                user.Tenant = await conn.QueryFirstOrDefaultAsync<Tenant>(tenantSql, new { TenantID = user.TenantID });

                return user;
            }
            else
            {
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

        //private async Task<bool> VerifyAgainstNextccdbAsync(string username, string password, int tenantId)
        //{
        //    try
        //    {
        //        var client = _httpClientFactory.CreateClient();

        //        // Get both encrypted versions
        //        string newEncrypted = await EncryptPasswordAsync(client, password, useNew: true);
        //        string oldEncrypted = await EncryptPasswordAsync(client, password, useNew: false);

        //        _logger.LogDebug("Verifying {Username} against nextccdb tenant {TenantId}", username, tenantId);

        //        using var conn = new SqlConnection(_nextccConnectionString);
        //        var sql = @"
        //    SELECT COUNT(*) 
        //    FROM cc_user 
        //    WHERE logon_id = @LogonId 
        //      AND (personal_id_num = @NewEncrypted OR personal_id_num = @OldEncrypted)
        //      AND tenant_id = @TenantId
        //      AND (delete_date IS NULL OR delete_date > GETDATE())
        //      AND (account_locked = 0 OR account_locked IS NULL)";

        //        var count = await conn.ExecuteScalarAsync<int>(sql, new
        //        {
        //            LogonId = username,
        //            NewEncrypted = newEncrypted,
        //            OldEncrypted = oldEncrypted,
        //            TenantId = tenantId
        //        });

        //        return count > 0;
        //    }
        //    catch (Exception ex)
        //    {
        //        _logger.LogError(ex, "Failed to verify user {Username} against nextccdb", username);
        //        return false;
        //    }
        //}

        //private async Task<string> EncryptPasswordAsync(HttpClient client, string password, bool useNew)
        //{
        //    // Temporarily set/remove registry key behavior by calling different logic
        //    // useNew=true  → needs registry key present on SecpwdService machine
        //    // useNew=false → needs registry key absent
        //    // Instead we add two endpoints to SecpwdService: /api/crypt/new and /api/crypt/old
        //    var url = useNew
        //        ? "http://localhost:5100/api/crypt/new"
        //        : "http://localhost:5100/api/crypt/old";

        //    var payload = new { password, encrypt = false };
        //    var response = await client.PostAsJsonAsync(url, payload);
        //    response.EnsureSuccessStatusCode();

        //    string rawJson = await response.Content.ReadAsStringAsync();
        //    var cryptResult = System.Text.Json.JsonSerializer.Deserialize<CryptResponse>(rawJson);
        //    return cryptResult?.Result ?? throw new Exception($"Empty response from {url}");
        //}

        // Changed 2026-03-11
        private async Task<bool> VerifyAgainstNextccdbAsync(string username, string password, int tenantId)
        {
            try
            {
                var client = _httpClientFactory.CreateClient();
                var payload = new { password, encrypt = false };
                var response = await client.PostAsJsonAsync("http://localhost:5100/api/crypt", payload);
                response.EnsureSuccessStatusCode();

                string rawJson = await response.Content.ReadAsStringAsync();
                var cryptResult = System.Text.Json.JsonSerializer.Deserialize<CryptResponse>(rawJson);
                string encryptedPassword = cryptResult?.Result
                    ?? throw new Exception("Empty response from crypt service.");

                _logger.LogWarning("Encrypted result: {Encrypted}", encryptedPassword);
                _logger.LogDebug("Verifying {Username} against nextccdb tenant {TenantId}", username, tenantId);

                using var conn = new SqlConnection(_nextccConnectionString);

                var sql = @"
                   SELECT COUNT(*) 
                   FROM cc_user 
                   WHERE logon_id = @LogonId 
                     AND personal_id_num = @EncryptedPassword
                     AND tenant_id = @TenantId
                     AND (delete_date IS NULL OR delete_date > GETDATE())
                     AND (account_locked = 0 OR account_locked IS NULL)";


                var count = await conn.ExecuteScalarAsync<int>(sql, new
                {
                    LogonId = username,
                    EncryptedPassword = encryptedPassword,
                    TenantId = tenantId
                });

                return count > 0;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to verify user {Username} against nextccdb", username);
                return false;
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
            var hasher = new PasswordHasher<AppUser>();
            var tempUser = new AppUser { UserID = userId };
            var hashedPin = hasher.HashPassword(tempUser, pin);
            await conn.ExecuteAsync("UPDATE Users SET PinHash = @Pin WHERE UserID = @UserID", new { UserID = userId, Pin = hashedPin });
        }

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

        public async Task<List<AppUser>> GetAllUsersAsync()
        {
            using var conn = new SqlConnection(_connectionString);
            var sql = "SELECT * FROM Users WHERE IsActive = 1 ORDER BY DisplayName";
            var users = await conn.QueryAsync<AppUser>(sql);
            return users.ToList();
        }

        public async Task<AppUser?> GetUserByIdAsync(int userId)
        {
            using var conn = new SqlConnection(_connectionString);

            var sql = "SELECT * FROM Users WHERE UserID = @UserID";
            var user = await conn.QueryFirstOrDefaultAsync<AppUser>(sql, new { UserID = userId });

            if (user != null)
            {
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

                var tenantSql = "SELECT * FROM Tenants WHERE TenantID = @TenantID";
                user.Tenant = await conn.QueryFirstOrDefaultAsync<Tenant>(tenantSql, new { TenantID = user.TenantID });
            }

            return user;
        }

        public int? GetCurrentUserId()
        {
            var userIdClaim = _httpContextAccessor.HttpContext?.User?.FindFirst(ClaimTypes.NameIdentifier);
            if (userIdClaim != null && int.TryParse(userIdClaim.Value, out int userId))
                return userId;
            return null;
        }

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