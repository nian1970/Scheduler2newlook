using Dapper;
using Microsoft.Data.SqlClient;
using System.Data;

namespace SchedulerWeb.Services
{
    public class TenantSyncService
    {
        private readonly string _schedulerConnection;
        private readonly string _tenantConnection;
        private readonly ILogger<TenantSyncService> _logger;

        public TenantSyncService(IConfiguration configuration, ILogger<TenantSyncService> logger)
        {
            _schedulerConnection = configuration.GetConnectionString("DefaultConnection")
                ?? throw new ArgumentNullException("DefaultConnection not found");
            _tenantConnection = configuration.GetConnectionString("TenantConnection")
                ?? throw new ArgumentNullException("TenantConnection not found");
            _logger = logger;
        }

        public async Task<List<ExternalTenant>> GetExternalTenantsAsync()
        {
            try
            {
                using var conn = new SqlConnection(_tenantConnection);

                // Query external tenant database
                // Adjust table/column names when you get the real schema
                var sql = @"
                    SELECT 
                        id AS TenantID,
                        name AS TenantName
                    FROM DefinedTenants
                    WHERE DeleteDate IS NULL OR DeleteDate > GETDATE()
                    ORDER BY name";

                var tenants = await conn.QueryAsync<ExternalTenant>(sql);
                return tenants.ToList();
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error fetching external tenants");
                return new List<ExternalTenant>();
            }
        }

        public async Task SyncTenantsAsync()
        {
            try
            {
                var externalTenants = await GetExternalTenantsAsync();

                using var conn = new SqlConnection(_schedulerConnection);

                foreach (var tenant in externalTenants)
                {
                    // Check if tenant exists
                    var exists = await conn.ExecuteScalarAsync<int>(
                        "SELECT COUNT(*) FROM Tenants WHERE TenantID = @TenantID",
                        new { tenant.TenantID }
                    );

                    if (exists == 0)
                    {
                        // Insert new tenant
                        await conn.ExecuteAsync(@"
                            INSERT INTO Tenants (TenantID, TenantName, TenantCode, IsActive, CreatedDate)
                            VALUES (@TenantID, @TenantName, @TenantCode, 1, GETDATE())",
                            new { tenant.TenantID, tenant.TenantName, TenantCode = tenant.TenantID.ToString() }
                        );
                    }
                    else
                    {
                        // Update existing tenant
                        await conn.ExecuteAsync(@"
                            UPDATE Tenants 
                            SET TenantName = @TenantName, IsActive = 1
                            WHERE TenantID = @TenantID",
                            new { tenant.TenantID, tenant.TenantName }
                        );
                    }
                }

                _logger.LogInformation("Synced {Count} tenants", externalTenants.Count);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error syncing tenants");
            }
        }
    }

    public class ExternalTenant
    {
        public int TenantID { get; set; }
        public string TenantName { get; set; } = string.Empty;
    }
}
