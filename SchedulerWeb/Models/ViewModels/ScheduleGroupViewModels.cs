using Microsoft.AspNetCore.Mvc.Rendering;

namespace SchedulerWeb.Models.ViewModels
{
    public class ScheduleGroupAccessViewModel
    {
        public ScheduleGroup Group { get; set; } = new();
        public List<UserGroupAccessItem> UserAccess { get; set; } = new();
        public List<AppUser> AvailableUsers { get; set; } = new();
    }

    public class UserGroupAccessItem
    {

        public int AccessID { get; set; }
        public int UserID { get; set; }              // ✅ Primary identifier
        public string Username { get; set; } = "";   // ✅ For display only
        public int GroupID { get; set; }
        public string AccessLevel { get; set; } = "";
        public DateTime GrantedDate { get; set; }
        public string? GrantedBy { get; set; }
        public string? GroupName { get; set; }
        public string? DisplayName { get; set; }

        //public int AccessID { get; set; }
        //public string Username { get; set; } = string.Empty;
        //public string? DisplayName { get; set; }
        //public int GroupID { get; set; }
        //public string GroupName { get; set; } = string.Empty;
        //public string AccessLevel { get; set; } = "Läsa";
        //public DateTime GrantedDate { get; set; }
        //public string? GrantedBy { get; set; }
    }

    public class GrantAccessViewModel
    {
        public int GroupID { get; set; }
        public string Username { get; set; } = string.Empty;
        public string AccessLevel { get; set; } = "Ändra";
        public List<SelectListItem> AvailableUsers { get; set; } = new();
    }
}