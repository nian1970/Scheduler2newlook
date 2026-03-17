using SchedulerWeb.Models;

namespace SchedulerWeb.Services
{
    public class RecurrenceService
    {
        public List<ScheduleException> GenerateRecurringExceptions(ScheduleException template, int maxOccurrences = 100, List<OpeningHours>? openingHours = null, List<ScheduleException>? existingExceptions = null)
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

            // Build a set of closed weekdays from opening hours (0=Sunday..6=Saturday)
            var closedDays = new HashSet<DayOfWeek>();
            if (openingHours != null)
            {
                foreach (var oh in openingHours)
                {
                    if (oh.IsClosed && oh.DayOfWeek >= 0 && oh.DayOfWeek <= 6)
                        closedDays.Add((DayOfWeek)oh.DayOfWeek);
                }
            }

            // Pre-build existing exception list for overlap checking
            var existing = existingExceptions ?? new List<ScheduleException>();

            //// ✅ ADD THIS
            //Console.WriteLine("=== RECURRENCE SERVICE ===");
            //Console.WriteLine($"Template.RecurrenceEndDate: {template.RecurrenceEndDate}");
            //Console.WriteLine($"EndDate being used: {endDate}");


            int count = 0;
            //while (currentStart <= endDate && count < maxOccurrences)
            while (currentStart.Date <= endDate.Date && count < maxOccurrences)
            {
                // Skip dates that fall on closed days (only for non-Open exceptions)
                if (closedDays.Contains(currentStart.DayOfWeek) &&
                    !string.Equals(template.Status, "open", StringComparison.OrdinalIgnoreCase))
                {
                    currentStart = GetNextOccurrence(currentStart, template.RecurrencePattern);
                    if (currentStart == DateTime.MinValue) break;
                    continue;
                }

                // Skip if a time overlap exists with an already saved exception on this date
                var candidateEnd = currentStart + duration;
                bool hasOverlap = existing.Any(e =>
                    e.StartDateTime < candidateEnd &&
                    e.EndDateTime > currentStart);

                if (hasOverlap)
                {
                    currentStart = GetNextOccurrence(currentStart, template.RecurrencePattern);
                    if (currentStart == DateTime.MinValue) break;
                    continue;
                }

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
                // ✅ ADD THIS (first one only)
                if (count == 0)
                {
                    Console.WriteLine($"First exception.RecurrenceEndDate: {exception.RecurrenceEndDate}");
                }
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


    }
}

