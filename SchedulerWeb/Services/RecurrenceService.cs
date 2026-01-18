using SchedulerWeb.Models;

namespace SchedulerWeb.Services
{
    public class RecurrenceService
    {
        public List<ScheduleException> GenerateRecurringExceptions(ScheduleException template, int maxOccurrences = 100)
        {
            var exceptions = new List<ScheduleException>();

            if (!template.IsRecurring || string.IsNullOrEmpty(template.RecurrencePattern))
            {
                exceptions.Add(template);
                return exceptions;
            }

            var groupId = Guid.NewGuid(); // Generate unique ID for this series
            var duration = template.EndDateTime - template.StartDateTime;
            var currentStart = template.StartDateTime;
            var endDate = template.RecurrenceEndDate ?? template.StartDateTime.AddYears(5);
            int count = 0;

            while (currentStart <= endDate && count < maxOccurrences)
            {
                var exception = new ScheduleException
                {
                    ScheduleID = template.ScheduleID,
                    ExceptionName = template.ExceptionName,
                    StartDateTime = currentStart,
                    EndDateTime = currentStart + duration,
                    ExceptionType = template.ExceptionType,
                    Status = template.Status,
                    ClosedMessageAudioFile = template.ClosedMessageAudioFile,
                    RedirectToNumber = template.RedirectToNumber,
                    ClearCall = template.ClearCall,
                    IsRecurring = true,
                    RecurrencePattern = template.RecurrencePattern,
                    RecurrenceEndDate = template.RecurrenceEndDate,
                    RecurrenceGroupID = groupId,  // Add this line
                    CreatedBy = template.CreatedBy,
                    CreatedDate = DateTime.Now,
                    ModifiedDate = DateTime.Now,
                    IsActive = true
                };

                exceptions.Add(exception);
                count++;

                currentStart = GetNextOccurrence(currentStart, template.RecurrencePattern);

                if (currentStart == DateTime.MinValue)
                    break;
            }

            return exceptions;
        }

        private DateTime GetNextOccurrence(DateTime current, string pattern)
        {
            return pattern switch
            {
                "Daily" => current.AddDays(1),
                "Weekly" => current.AddDays(7),
                "Monthly" => current.AddMonths(1),
                "MonthlyDayOfWeek" => GetNextMonthSameDayOfWeek(current),
                "Annually" => current.AddYears(1),
                _ => DateTime.MinValue
            };
        }

        private DateTime GetNextMonthSameDayOfWeek(DateTime current)
        {
            // E.g., "1st Monday" of next month
            var dayOfWeek = current.DayOfWeek;
            var weekOfMonth = GetWeekOfMonth(current);

            var nextMonth = current.AddMonths(1);
            var firstDayOfMonth = new DateTime(nextMonth.Year, nextMonth.Month, 1);

            // Find the first occurrence of the target day of week
            var daysUntilTarget = ((int)dayOfWeek - (int)firstDayOfMonth.DayOfWeek + 7) % 7;
            var firstOccurrence = firstDayOfMonth.AddDays(daysUntilTarget);

            // Add weeks to get to the target week
            var targetDate = firstOccurrence.AddDays((weekOfMonth - 1) * 7);

            // Preserve the time from original
            return new DateTime(targetDate.Year, targetDate.Month, targetDate.Day,
                               current.Hour, current.Minute, current.Second);
        }

        private int GetWeekOfMonth(DateTime date)
        {
            var firstDay = new DateTime(date.Year, date.Month, 1);
            return (date.Day + (int)firstDay.DayOfWeek - 1) / 7 + 1;
        }
    }
}