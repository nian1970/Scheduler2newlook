using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace SchedulerWeb.Models.ViewModels
{
    public class CreateUserViewModel
    {
        [Required]
        [StringLength(100)]
        public string Username { get; set; } = "";

        [StringLength(200)]
        public string? DisplayName { get; set; }

        [EmailAddress]
        [StringLength(200)]
        public string? Email { get; set; }

        [Required]
        [DataType(DataType.Password)]
        [StringLength(50, MinimumLength = 4)]
        public string Pin { get; set; } = "";

        public bool IsAdmin { get; set; } = false;
        public bool IsActive { get; set; } = true;

        [Required]
        public int TenantId { get; set; }

        public bool CanEdit { get; set; } = true;

        public List<SelectListItem> Tenants { get; set; } = new();

        public string? ErrorMessage { get; set; }
    }
}
