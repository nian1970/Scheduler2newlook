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

            var groupId = Guid.NewGuid();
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
                    ExceptionTypeID = template.ExceptionTypeID,  // ← FIXED
                    Status = template.Status,
                    ClosedMessageAudioFile = template.ClosedMessageAudioFile,
                    RedirectToNumber = template.RedirectToNumber,
                    ClearCall = template.ClearCall,
                    IsRecurring = true,
                    RecurrencePattern = template.RecurrencePattern,
                    RecurrenceEndDate = template.RecurrenceEndDate,
                    RecurrenceGroupID = groupId,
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

        // ✅ COMPLETELY REWRITTEN METHOD
        private DateTime GetNextMonthSameDayOfWeek(DateTime current)
        {
            // Determine which occurrence this is (1st, 2nd, 3rd, 4th, or 5th)
            int occurrenceNumber = GetOccurrenceInMonth(current);
            DayOfWeek targetDayOfWeek = current.DayOfWeek;

            // Move to next month
            DateTime candidateDate = current.AddMonths(1);

            // Find the Nth occurrence of the target day in the new month
            DateTime result = GetNthDayOfWeekInMonth(
                candidateDate.Year,
                candidateDate.Month,
                targetDayOfWeek,
                occurrenceNumber
            );

            // If this occurrence doesn't exist in this month (e.g., 5th Friday in a month with only 4 Fridays)
            // Skip to next month
            if (result == DateTime.MinValue)
            {
                return GetNextMonthSameDayOfWeek(candidateDate);
            }

            // Preserve the original time
            return new DateTime(
                result.Year,
                result.Month,
                result.Day,
                current.Hour,
                current.Minute,
                current.Second
            );
        }

        // ✅ NEW: Determine which occurrence (1st, 2nd, 3rd, 4th, or 5th)
        private int GetOccurrenceInMonth(DateTime date)
        {
            DayOfWeek targetDay = date.DayOfWeek;
            int occurrence = 0;

            // Count backwards from the given date to find which occurrence it is
            for (int day = 1; day <= date.Day; day++)
            {
                DateTime checkDate = new DateTime(date.Year, date.Month, day);
                if (checkDate.DayOfWeek == targetDay)
                {
                    occurrence++;
                }
            }

            return occurrence;
        }

        // ✅ NEW: Get the Nth occurrence of a specific day of week in a given month
        private DateTime GetNthDayOfWeekInMonth(int year, int month, DayOfWeek dayOfWeek, int occurrence)
        {
            DateTime firstDayOfMonth = new DateTime(year, month, 1);
            int daysInMonth = DateTime.DaysInMonth(year, month);

            int count = 0;
            for (int day = 1; day <= daysInMonth; day++)
            {
                DateTime currentDate = new DateTime(year, month, day);
                if (currentDate.DayOfWeek == dayOfWeek)
                {
                    count++;
                    if (count == occurrence)
                    {
                        return currentDate;
                    }
                }
            }

            // This occurrence doesn't exist in this month
            return DateTime.MinValue;
        }

        // ❌ OLD METHOD - NO LONGER USED
        // Remove this method or keep it commented out for reference
        /*
        private DateTime GetNextMonthSameDayOfWeek_OLD(DateTime current)
        {
            var dayOfWeek = current.DayOfWeek;
            var weekOfMonth = GetWeekOfMonth(current);
            var nextMonth = current.AddMonths(1);
            var firstDayOfMonth = new DateTime(nextMonth.Year, nextMonth.Month, 1);
            var daysUntilTarget = ((int)dayOfWeek - (int)firstDayOfMonth.DayOfWeek + 7) % 7;
            var firstOccurrence = firstDayOfMonth.AddDays(daysUntilTarget);
            var targetDate = firstOccurrence.AddDays((weekOfMonth - 1) * 7);
            return new DateTime(targetDate.Year, targetDate.Month, targetDate.Day,
                               current.Hour, current.Minute, current.Second);
        }

        private int GetWeekOfMonth(DateTime date)
        {
            var firstDay = new DateTime(date.Year, date.Month, 1);
            return (date.Day + (int)firstDay.DayOfWeek - 1) / 7 + 1;
        }
        */
    }
}



//using SchedulerWeb.Models;

//namespace SchedulerWeb.Services
//{
//    public class RecurrenceService
//    {
//        public List<ScheduleException> GenerateRecurringExceptions(ScheduleException template, int maxOccurrences = 100)
//        {
//            var exceptions = new List<ScheduleException>();

//            if (!template.IsRecurring || string.IsNullOrEmpty(template.RecurrencePattern))
//            {
//                exceptions.Add(template);
//                return exceptions;
//            }

//            var groupId = Guid.NewGuid(); // Generate unique ID for this series
//            var duration = template.EndDateTime - template.StartDateTime;
//            var currentStart = template.StartDateTime;
//            var endDate = template.RecurrenceEndDate ?? template.StartDateTime.AddYears(5);
//            int count = 0;

//            while (currentStart <= endDate && count < maxOccurrences)
//            {
//                var exception = new ScheduleException
//                {
//                    ScheduleID = template.ScheduleID,
//                    ExceptionName = template.ExceptionName,
//                    StartDateTime = currentStart,
//                    EndDateTime = currentStart + duration,
//                    ExceptionType = template.ExceptionType,
//                    ExceptionTypeID = template.ExceptionTypeID,
//                    Status = template.Status,
//                    ClosedMessageAudioFile = template.ClosedMessageAudioFile,
//                    RedirectToNumber = template.RedirectToNumber,
//                    ClearCall = template.ClearCall,
//                    IsRecurring = true,
//                    RecurrencePattern = template.RecurrencePattern,
//                    RecurrenceEndDate = template.RecurrenceEndDate,
//                    RecurrenceGroupID = groupId,  // Add this line
//                    CreatedBy = template.CreatedBy,
//                    CreatedDate = DateTime.Now,
//                    ModifiedDate = DateTime.Now,
//                    IsActive = true
//                };

//                exceptions.Add(exception);
//                count++;

//                currentStart = GetNextOccurrence(currentStart, template.RecurrencePattern);

//                if (currentStart == DateTime.MinValue)
//                    break;
//            }

//            return exceptions;
//        }

//        private DateTime GetNextOccurrence(DateTime current, string pattern)
//        {
//            return pattern switch
//            {
//                "Daily" => current.AddDays(1),
//                "Weekly" => current.AddDays(7),
//                "Monthly" => current.AddMonths(1),
//                "MonthlyDayOfWeek" => GetNextMonthSameDayOfWeek(current),
//                "Annually" => current.AddYears(1),
//                _ => DateTime.MinValue
//            };
//        }

//        private DateTime GetNextMonthSameDayOfWeek(DateTime current)
//        {
//            // Get which occurrence this is (1st, 2nd, 3rd, 4th, or 5th Monday/Tuesday/etc)
//            int weekOfMonth = GetWeekOfMonth(current);
//            DayOfWeek targetDayOfWeek = current.DayOfWeek;

//            // Start with next month
//            DateTime nextMonth = current.AddMonths(1);
//            DateTime firstDayOfNextMonth = new DateTime(nextMonth.Year, nextMonth.Month, 1);

//            // Find the first occurrence of the target day of week in next month
//            int daysToAdd = ((int)targetDayOfWeek - (int)firstDayOfNextMonth.DayOfWeek + 7) % 7;
//            DateTime firstOccurrence = firstDayOfNextMonth.AddDays(daysToAdd);

//            // Jump to the correct week (e.g., 1st = week 1, 2nd = week 2, etc.)
//            DateTime targetDate = firstOccurrence.AddDays((weekOfMonth - 1) * 7);

//            // Check if this date exists in the target month
//            // (e.g., "5th Friday" might not exist in some months)
//            if (targetDate.Month != nextMonth.Month)
//            {
//                // This occurrence doesn't exist in this month, try the next month
//                return GetNextMonthSameDayOfWeek(nextMonth);
//            }

//            // Preserve the original time
//            return new DateTime(
//                targetDate.Year,
//                targetDate.Month,
//                targetDate.Day,
//                current.Hour,
//                current.Minute,
//                current.Second
//            );
//        }


//        private int GetWeekOfMonth(DateTime date)
//        {
//            var firstDay = new DateTime(date.Year, date.Month, 1);
//            return (date.Day + (int)firstDay.DayOfWeek - 1) / 7 + 1;
//        }
//    }
//}