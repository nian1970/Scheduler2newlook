using SchedulerWeb.Data;

public class AuditService : IAuditService
{
    private readonly ILogger<AuditService> _logger;
    private readonly SchedulerDbContext _db;

    public AuditService(ILogger<AuditService> logger, SchedulerDbContext db)
    {
        _logger = logger;
        _db = db;
    }

    public async Task LogLoginAsync(string username, bool success, string? reason = null)
    {
        _logger.LogInformation(
            "Login attempt: User={Username}, Success={Success}, Reason={Reason}",
            username, success, reason ?? "N/A"
        );

        // Optionally store in database
        // await _db.AuditLogs.AddAsync(new AuditLog { ... });
        // await _db.SaveChangesAsync();
    }

    public async Task LogAccessDeniedAsync(string username, string resource, string action)
    {
        _logger.LogWarning(
            "Access denied: User={Username}, Resource={Resource}, Action={Action}",
            username, resource, action
        );
    }

    public async Task LogPasswordChangeAsync(string username, string changedBy)
    {
        _logger.LogInformation(
            "Password changed: User={Username}, ChangedBy={ChangedBy}",
            username, changedBy
        );
    }
}
