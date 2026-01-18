using Microsoft.AspNetCore.Mvc.Rendering;
using System.ComponentModel.DataAnnotations;

namespace SchedulerWeb.Models.ViewModels
{
    public class LoginViewModel
    {
        [Required]
        public string Username { get; set; } = "";

        [Required]
        public string Pin { get; set; } = ""; // old system seems to use PIN

        [Required]
        public int TenantId { get; set; }

        public List<SelectListItem> Tenants { get; set; } = new();

        public string? ErrorMessage { get; set; }

        public string? ReturnUrl { get; set; }

    }
}
