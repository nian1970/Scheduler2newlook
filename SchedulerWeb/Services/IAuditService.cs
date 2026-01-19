public interface IAuditService
{
    Task LogLoginAsync(string username, bool success, string? reason = null);
    Task LogAccessDeniedAsync(string username, string resource, string action);
    Task LogPasswordChangeAsync(string username, string changedBy);
}