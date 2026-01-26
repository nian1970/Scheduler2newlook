using SchedulerWeb.Models;

namespace SchedulerWeb.Models.ViewModels
{
    public class ScheduleListItemViewModel
    {
        public Schedule Schedule { get; set; } = null!;
        public List<string> GroupNames { get; set; } = new();
        public string GroupsDisplay => GroupNames.Any() 
            ? string.Join(", ", GroupNames) 
            : "Ungrouped";
        public string Status { get; set; } = "Unknown";
        public string StatusBadgeClass => Status switch
        {
            "Open" => "bg-success",
            "Closed" => "bg-danger",
            "Exception" => "bg-warning text-dark",
            _ => "bg-secondary"
        };

        public string StatusDisplayName => Status switch
        {
            "Open" => "Öppet",
            "Closed" => "Stängt",
            "Exception" => "Undantag",
            _ => Status // Fallback to original string
        };

    }
    
    public class ScheduleStatusResult
    {
        public string Status { get; set; } = "Unknown";
        public string? Message { get; set; }
        public DateTime CheckedDateTime { get; set; }
    }
}
