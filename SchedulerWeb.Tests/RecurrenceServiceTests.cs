using SchedulerWeb.Models;
using SchedulerWeb.Services;

namespace SchedulerWeb.Tests;

public class RecurrenceServiceTests
{
    private readonly RecurrenceService _sut = new();

    private static ScheduleException MakeTemplate(
        DateTime start, DateTime end,
        string pattern = "Weekly",
        string status = "Closed",
        bool isAvalanche = false,
        DateTime? recurrenceEndDate = null) => new()
    {
        ScheduleID = 1,
        ExceptionName = "Test",
        StartDateTime = start,
        EndDateTime = end,
        Status = status,
        ExceptionType = "Custom",
        IsRecurring = true,
        RecurrencePattern = pattern,
        RecurrenceEndDate = recurrenceEndDate,
        IsAvalanche = isAvalanche,
        IsActive = true,
        ClearCall = true,
        CreatedBy = "test"
    };

    // ─── First occurrence ──────────────────────────────────────────────────────

    [Fact]
    public void FirstOccurrence_IsIncluded_WhenNoExistingExceptions()
    {
        var start = new DateTime(2026, 4, 7, 8, 0, 0);   // Tuesday
        var template = MakeTemplate(start, start.AddHours(8), recurrenceEndDate: start.AddDays(14));

        var result = _sut.GenerateRecurringExceptions(template);

        Assert.Equal(start.Date, result[0].StartDateTime.Date);
    }

    [Fact]
    public void FirstOccurrence_IsIncluded_WhenOriginalIsExcludedFromExistingList()
    {
        // Simulates "convert to recurring": original row was filtered out before calling the service
        var start = new DateTime(2026, 4, 7, 8, 0, 0);
        var template = MakeTemplate(start, start.AddHours(8), recurrenceEndDate: start.AddDays(14));

        // existingExceptions does NOT contain the original (already filtered in controller)
        var result = _sut.GenerateRecurringExceptions(template, existingExceptions: new List<ScheduleException>());

        Assert.Equal(start.Date, result[0].StartDateTime.Date);
    }

    [Fact]
    public void FirstOccurrence_IsSkipped_WhenConflictingRegularExceptionExists()
    {
        var start = new DateTime(2026, 4, 7, 8, 0, 0);
        var template = MakeTemplate(start, start.AddHours(8), recurrenceEndDate: start.AddDays(14));

        var existing = new List<ScheduleException>
        {
            new() { StartDateTime = start, EndDateTime = start.AddHours(8), IsAvalanche = false, IsActive = true }
        };

        var result = _sut.GenerateRecurringExceptions(template, existingExceptions: existing);

        // First date should be skipped; next weekly occurrence is April 14
        Assert.NotEqual(start.Date, result[0].StartDateTime.Date);
        Assert.Equal(start.AddDays(7).Date, result[0].StartDateTime.Date);
    }

    // ─── Recurrence patterns ───────────────────────────────────────────────────

    [Fact]
    public void Weekly_GeneratesCorrectDates()
    {
        var start = new DateTime(2026, 4, 7, 9, 0, 0);
        var template = MakeTemplate(start, start.AddHours(1), "Weekly",
            recurrenceEndDate: start.AddDays(21));

        var result = _sut.GenerateRecurringExceptions(template);

        Assert.Equal(4, result.Count);
        for (int i = 0; i < result.Count; i++)
            Assert.Equal(start.AddDays(7 * i).Date, result[i].StartDateTime.Date);
    }

    [Fact]
    public void Daily_GeneratesCorrectDates()
    {
        var start = new DateTime(2026, 4, 7, 9, 0, 0);
        var template = MakeTemplate(start, start.AddHours(1), "Daily",
            recurrenceEndDate: start.AddDays(4));

        var result = _sut.GenerateRecurringExceptions(template);

        Assert.Equal(5, result.Count);
        for (int i = 0; i < result.Count; i++)
            Assert.Equal(start.AddDays(i).Date, result[i].StartDateTime.Date);
    }

    [Fact]
    public void Monthly_GeneratesCorrectDates()
    {
        var start = new DateTime(2026, 1, 15, 9, 0, 0);
        var template = MakeTemplate(start, start.AddHours(1), "Monthly",
            recurrenceEndDate: start.AddMonths(3));

        var result = _sut.GenerateRecurringExceptions(template);

        Assert.Equal(4, result.Count);
        for (int i = 0; i < result.Count; i++)
            Assert.Equal(start.AddMonths(i).Date, result[i].StartDateTime.Date);
    }

    [Fact]
    public void Annually_GeneratesCorrectDates()
    {
        var start = new DateTime(2026, 6, 15, 9, 0, 0);
        var template = MakeTemplate(start, start.AddHours(1), "Annually",
            recurrenceEndDate: start.AddYears(2));

        var result = _sut.GenerateRecurringExceptions(template);

        Assert.Equal(3, result.Count);
        for (int i = 0; i < result.Count; i++)
            Assert.Equal(start.AddYears(i).Date, result[i].StartDateTime.Date);
    }

    [Fact]
    public void MaxOccurrences_IsCappedAt100()
    {
        var start = new DateTime(2026, 1, 1, 9, 0, 0);
        var template = MakeTemplate(start, start.AddHours(1), "Daily",
            recurrenceEndDate: start.AddYears(5));

        var result = _sut.GenerateRecurringExceptions(template);

        Assert.Equal(100, result.Count);
    }

    // ─── Closed days ───────────────────────────────────────────────────────────

    [Fact]
    public void ClosedDays_AreSkipped_ForClosedExceptions()
    {
        // Make a weekly exception that falls on Monday; mark Monday as closed
        var monday = new DateTime(2026, 4, 6, 9, 0, 0); // Monday
        Assert.Equal(DayOfWeek.Monday, monday.DayOfWeek);

        var template = MakeTemplate(monday, monday.AddHours(1), "Weekly",
            status: "Closed", recurrenceEndDate: monday.AddDays(21));

        var openingHours = new List<OpeningHours>
        {
            new() { DayOfWeek = (int)DayOfWeek.Monday, IsClosed = true }
        };

        var result = _sut.GenerateRecurringExceptions(template, openingHours: openingHours);

        Assert.Empty(result);
    }

    [Fact]
    public void ClosedDays_AreNotSkipped_ForOpenExceptions()
    {
        var monday = new DateTime(2026, 4, 6, 9, 0, 0);
        var template = MakeTemplate(monday, monday.AddHours(1), "Weekly",
            status: "Open", recurrenceEndDate: monday.AddDays(14));

        var openingHours = new List<OpeningHours>
        {
            new() { DayOfWeek = (int)DayOfWeek.Monday, IsClosed = true }
        };

        var result = _sut.GenerateRecurringExceptions(template, openingHours: openingHours);

        Assert.Equal(3, result.Count); // Open exceptions ignore closed-day rule
    }

    // ─── Avalanche overlap rules ───────────────────────────────────────────────

    [Fact]
    public void Avalanche_IsBlocked_ByExistingAvalanche()
    {
        var start = new DateTime(2026, 4, 7, 8, 0, 0);
        var template = MakeTemplate(start, start.AddHours(8), isAvalanche: true,
            recurrenceEndDate: start.AddDays(14));

        var existing = new List<ScheduleException>
        {
            new() { StartDateTime = start, EndDateTime = start.AddHours(8), IsAvalanche = true, IsActive = true }
        };

        var result = _sut.GenerateRecurringExceptions(template, existingExceptions: existing);

        // First slot (April 7) blocked; next weekly slot (April 14) is free
        Assert.NotEqual(start.Date, result[0].StartDateTime.Date);
    }

    [Fact]
    public void Avalanche_IsNotBlocked_ByExistingRegularException()
    {
        var start = new DateTime(2026, 4, 7, 8, 0, 0);
        var template = MakeTemplate(start, start.AddHours(8), isAvalanche: true,
            recurrenceEndDate: start.AddDays(7));

        var existing = new List<ScheduleException>
        {
            new() { StartDateTime = start, EndDateTime = start.AddHours(8), IsAvalanche = false, IsActive = true }
        };

        var result = _sut.GenerateRecurringExceptions(template, existingExceptions: existing);

        // Avalanche should land on April 7 despite the regular exception being there
        Assert.Equal(start.Date, result[0].StartDateTime.Date);
    }

    [Fact]
    public void RegularException_IsNotBlocked_ByExistingAvalanche()
    {
        var start = new DateTime(2026, 4, 7, 8, 0, 0);
        var template = MakeTemplate(start, start.AddHours(8), isAvalanche: false,
            recurrenceEndDate: start.AddDays(7));

        var existing = new List<ScheduleException>
        {
            new() { StartDateTime = start, EndDateTime = start.AddHours(8), IsAvalanche = true, IsActive = true }
        };

        var result = _sut.GenerateRecurringExceptions(template, existingExceptions: existing);

        Assert.Equal(start.Date, result[0].StartDateTime.Date);
    }

    // ─── RecurrenceGroupID ─────────────────────────────────────────────────────

    [Fact]
    public void AllOccurrences_ShareSameRecurrenceGroupId()
    {
        var start = new DateTime(2026, 4, 7, 9, 0, 0);
        var template = MakeTemplate(start, start.AddHours(1), recurrenceEndDate: start.AddDays(21));

        var result = _sut.GenerateRecurringExceptions(template);

        var groupId = result[0].RecurrenceGroupID;
        Assert.NotNull(groupId);
        Assert.All(result, e => Assert.Equal(groupId, e.RecurrenceGroupID));
    }

    // ─── Non-recurring passthrough ─────────────────────────────────────────────

    [Fact]
    public void NonRecurring_Template_IsReturnedAsIs()
    {
        var start = new DateTime(2026, 4, 7, 9, 0, 0);
        var template = MakeTemplate(start, start.AddHours(1));
        template.IsRecurring = false;
        template.RecurrencePattern = null;

        var result = _sut.GenerateRecurringExceptions(template);

        Assert.Single(result);
        Assert.Equal(template, result[0]);
    }
}
