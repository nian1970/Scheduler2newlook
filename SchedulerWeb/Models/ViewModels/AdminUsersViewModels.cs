using Microsoft.AspNetCore.Mvc.Rendering;
using System.ComponentModel.DataAnnotations;
using SchedulerWeb.Models;

namespace SchedulerWeb.Models.ViewModels
{
    public class AdminUserListItem
    {
        public int UserID { get; set; }
        public string Username { get; set; } = "";
        public string? DisplayName { get; set; }
        public UserRole UserRole { get; set; }
        public bool IsActive { get; set; }
        public DateTime CreatedDate { get; set; }
        public DateTime? LastLoginDate { get; set; }
        public int TenantCount { get; set; }
        public string? DefaultTenantName { get; set; }
    }

    public class EditUserViewModel
    {
        public int UserID { get; set; }
        public string Username { get; set; } = "";

        [StringLength(200)]
        public string? DisplayName { get; set; }

        [EmailAddress]
        [StringLength(200)]
        public string? Email { get; set; }

        public UserRole UserRole { get; set; }
        public bool IsActive { get; set; }

        public DateTime CreatedDate { get; set; }
        public DateTime? LastLoginDate { get; set; }

        public List<UserTenantAccessItem> TenantAccess { get; set; } = new();

        // Add access UI
        public int AddTenantId { get; set; }
        public bool AddCanEdit { get; set; } = true;
        public bool AddIsDefault { get; set; } = false;
        public List<SelectListItem> AvailableTenants { get; set; } = new();

        // Roles the current editor is allowed to assign (populated by controller)
        public List<SelectListItem> AssignableRoles { get; set; } = new();
    }

    public class UserTenantAccessItem
    {
        public int AccessID { get; set; }
        public int TenantID { get; set; }
        public string TenantName { get; set; } = "";
        public bool IsDefault { get; set; }
        public bool CanEdit { get; set; }
    }

    public class ResetPinViewModel
    {
        public int UserID { get; set; }
        public string Username { get; set; } = "";

        [Required]
        [DataType(DataType.Password)]
        [StringLength(50, MinimumLength = 4)]
        public string NewPin { get; set; } = "";
    }
}
