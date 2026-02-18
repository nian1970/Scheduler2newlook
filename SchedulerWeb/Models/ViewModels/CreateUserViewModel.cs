using Microsoft.AspNetCore.Mvc.Rendering;
using System.ComponentModel.DataAnnotations;

namespace SchedulerWeb.Models.ViewModels
{
    public class CreateUserViewModel
    {
        [Display(Name = "Användarnamn")]
        [Required(ErrorMessage = "Fältet {0} är obligatoriskt.")]
        [StringLength(100, ErrorMessage = "{0} får vara max {1} tecken.")]
        public string Username { get; set; } = "";

        [Display(Name = "Visningsnamn")]
        [StringLength(200, ErrorMessage = "{0} får vara max {1} tecken.")]
        public string? DisplayName { get; set; }

        [Display(Name = "E-post")]
        [EmailAddress(ErrorMessage = "Ange en giltig e-postadress.")]
        [StringLength(200, ErrorMessage = "{0} får vara max {1} tecken.")]
        public string? Email { get; set; }

        [Display(Name = "PIN/Lösenord")]
        [Required(ErrorMessage = "Fältet {0} är obligatoriskt.")]
        [DataType(DataType.Password)]
        [StringLength(50, MinimumLength = 4, ErrorMessage = "{0} måste vara mellan {2} och {1} tecken.")]
        public string Pin { get; set; } = "";

        public bool IsAdmin { get; set; } = false;
        public bool IsActive { get; set; } = true;

        // Important: int is never null; Required won't reliably catch "0" (placeholder).
        // Use Range so "0" is invalid and the user must pick a real tenant.
        [Display(Name = "Tenant")]
        //[Range(1, int.MaxValue, ErrorMessage = "Välj tenant.")]
        [ValidTenantId(ErrorMessage = "Välj tenant.")]
        [Required(ErrorMessage = "Giltig tenant måste vara vald.")]
        //public int? TenantId { get; set; }
        public int TenantId { get; set; }

        public bool CanEdit { get; set; } = true;

        public List<SelectListItem> Tenants { get; set; } = new();

        public string? ErrorMessage { get; set; }
        public class ValidTenantIdAttribute : ValidationAttribute
        {
            protected override ValidationResult? IsValid(object? value, ValidationContext context)
            {
                if (value is int id && id != 0)
                    return ValidationResult.Success;
                return new ValidationResult(ErrorMessage ?? "Välj tenant.");
            }
        }
    }
}


//using System.ComponentModel.DataAnnotations;
//using Microsoft.AspNetCore.Mvc.Rendering;

//namespace SchedulerWeb.Models.ViewModels
//{
//    public class CreateUserViewModel
//    {
//        [Required]
//        [StringLength(100)]
//        public string Username { get; set; } = "";

//        [StringLength(200)]
//        public string? DisplayName { get; set; }

//        [EmailAddress]
//        [StringLength(200)]
//        public string? Email { get; set; }

//        [Required]
//        [DataType(DataType.Password)]
//        [StringLength(50, MinimumLength = 4)]
//        public string Pin { get; set; } = "";

//        public bool IsAdmin { get; set; } = false;
//        public bool IsActive { get; set; } = true;

//        [Required]
//        public int TenantId { get; set; }

//        public bool CanEdit { get; set; } = true;

//        public List<SelectListItem> Tenants { get; set; } = new();

//        public string? ErrorMessage { get; set; }
//    }
//}
