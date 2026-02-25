using Microsoft.AspNetCore.Mvc.Rendering;
using SchedulerWeb.Models;

namespace SchedulerWeb.Models.ViewModels
{
    public class CcUserItem
    {
        public string LogonId { get; set; } = "";
        public string? FirstName { get; set; }
        public string? MiddleName { get; set; }
        public string? LastName { get; set; }

        public string DisplayName =>
            string.Join(" ", new[] { FirstName, MiddleName, LastName }
                .Where(s => !string.IsNullOrWhiteSpace(s))).Trim();
    }

    public class ImportCcUserViewModel
    {
        public int TenantId { get; set; }
        public string TenantName { get; set; } = "";
        public List<SelectListItem> Tenants { get; set; } = new();
        public List<CcUserItem> CcUsers { get; set; } = new();
        public string? SelectedLogonId { get; set; }

        // PIN generated server-side
        public string Pin { get; set; } = "";

        public UserRole UserRole { get; set; } = UserRole.BasicUser;
        public bool CanEdit { get; set; } = true;
        public bool IsDefault { get; set; } = true;

        public string? ErrorMessage { get; set; }
        public string? InfoMessage { get; set; }
    }
}
