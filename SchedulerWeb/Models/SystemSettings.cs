namespace SchedulerWeb.Models
{
    public class SystemSettings
    {
        public bool IsOAS { get; set; }
        public bool EnableQuickEditLinks { get; set; }

        public bool LocalUserCreation { get; set; } = true;
    }

}
