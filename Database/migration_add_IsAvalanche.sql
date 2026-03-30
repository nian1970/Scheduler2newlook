-- ============================================================
-- Migration: Add IsAvalanche support to SchedulerWeb
-- Run this against the Scheduler2 database
-- ============================================================

-- Step 1: Add IsAvalanche column to ScheduleExceptions
-- (safe to run multiple times)
IF NOT EXISTS (
    SELECT 1 FROM INFORMATION_SCHEMA.COLUMNS
    WHERE TABLE_NAME = 'ScheduleExceptions' AND COLUMN_NAME = 'IsAvalanche'
)
BEGIN
    ALTER TABLE ScheduleExceptions ADD IsAvalanche BIT NOT NULL DEFAULT 0;
    PRINT 'Column IsAvalanche added to ScheduleExceptions.';
END
ELSE
BEGIN
    PRINT 'Column IsAvalanche already exists. Skipping.';
END
GO

-- Step 2: Update usp_GetScheduleStatus
--
-- Avalanche is ADDITIVE — it does NOT replace or override the existing
-- status, audio file, redirect, or ClearCall logic.
-- The stored procedure still returns the same fields as before.
-- Two new fields are added to the result:
--   IsAvalancheActive  BIT          — 1 if an active Avalanche exception exists right now
--   AvalancheAudioFile NVARCHAR(255) — the mandatory audio message to play before the normal message
--
-- The IVR is responsible for playing the Avalanche audio first,
-- then proceeding with normal call routing based on the unchanged fields.

CREATE OR ALTER PROCEDURE [dbo].[usp_GetScheduleStatus]
    @ScheduleID INT,
    @CheckDateTime DATETIME = NULL
AS
BEGIN
    SET NOCOUNT ON;

    IF @CheckDateTime IS NULL
        SET @CheckDateTime = GETDATE();

    DECLARE @DayOfWeek INT = DATEPART(WEEKDAY, @CheckDateTime) - 1;
    DECLARE @CurrentTime TIME = CAST(@CheckDateTime AS TIME);
    DECLARE @Status NVARCHAR(20) = 'Closed';
    DECLARE @Message NVARCHAR(500) = '';
    DECLARE @MessageAudioFile NVARCHAR(255) = '';
    DECLARE @RedirectNumber NVARCHAR(20) = '';
    DECLARE @ClearCall BIT = 1;
    DECLARE @ExceptionFound BIT = 0;
    DECLARE @ExceptionType NVARCHAR(100) = '';

    -- ----------------------------------------------------------------
    -- EXISTING LOGIC: Regular exceptions (IsAvalanche = 0) — UNCHANGED
    -- ----------------------------------------------------------------
    IF EXISTS (
        SELECT 1 FROM ScheduleExceptions
        WHERE ScheduleID = @ScheduleID
            AND IsActive = 1
            AND IsAvalanche = 0
            AND @CheckDateTime BETWEEN StartDateTime AND EndDateTime
    )
    BEGIN
        SET @ExceptionFound = 1;
        SELECT TOP 1
            @Status = se.Status,
            @Message = ISNULL(se.ClosedMessagePrompt, ''),
            @MessageAudioFile = ISNULL(se.ClosedMessageAudioFile, ''),
            @RedirectNumber = ISNULL(se.RedirectToNumber, ''),
            @ClearCall = se.ClearCall,
            @ExceptionType = ISNULL(et.TypeName, se.ExceptionType)
        FROM ScheduleExceptions se
        LEFT JOIN ExceptionTypes et ON se.ExceptionTypeID = et.ExceptionTypeID
        WHERE se.ScheduleID = @ScheduleID
            AND se.IsActive = 1
            AND se.IsAvalanche = 0
            AND @CheckDateTime BETWEEN se.StartDateTime AND se.EndDateTime
        ORDER BY se.StartDateTime DESC;
    END

    -- If no regular exception, check standard opening hours
    IF @ExceptionFound = 0
    BEGIN
        DECLARE @IsClosed BIT;

        DECLARE @P1Start TIME, @P1End TIME;
        DECLARE @P2Start TIME, @P2End TIME;
        DECLARE @P3Start TIME, @P3End TIME;
        DECLARE @P4Start TIME, @P4End TIME;

        DECLARE @P1OpenRedirect NVARCHAR(50);
        DECLARE @P2OpenRedirect NVARCHAR(50);
        DECLARE @P3OpenRedirect NVARCHAR(50);
        DECLARE @P4OpenRedirect NVARCHAR(50);

        DECLARE @DefaultMsg NVARCHAR(500);
        DECLARE @DefaultAudioFile NVARCHAR(255);
        DECLARE @DefaultRedirect NVARCHAR(20);
        DECLARE @DefaultClearCall BIT;

        DECLARE @Closed1Msg NVARCHAR(500);
        DECLARE @Closed1Redirect NVARCHAR(20);
        DECLARE @Closed1ClearCall BIT;

        DECLARE @Closed2Msg NVARCHAR(500);
        DECLARE @Closed2Redirect NVARCHAR(20);
        DECLARE @Closed2ClearCall BIT;

        DECLARE @Closed3Msg NVARCHAR(500);
        DECLARE @Closed3Redirect NVARCHAR(20);
        DECLARE @Closed3ClearCall BIT;

        SELECT
            @IsClosed = IsClosed,
            @P1Start = Period1_StartTime, @P1End = Period1_EndTime, @P1OpenRedirect = Period1_RedirectToNumber,
            @P2Start = Period2_StartTime, @P2End = Period2_EndTime, @P2OpenRedirect = Period2_RedirectToNumber,
            @P3Start = Period3_StartTime, @P3End = Period3_EndTime, @P3OpenRedirect = Period3_RedirectToNumber,
            @P4Start = Period4_StartTime, @P4End = Period4_EndTime, @P4OpenRedirect = Period4_RedirectToNumber,
            @DefaultMsg = ClosedMessagePrompt,
            @DefaultAudioFile = ClosedMessageAudioFile,
            @DefaultRedirect = RedirectToNumber,
            @DefaultClearCall = ClearCall,
            @Closed1Msg = Closed1_MessageAudioFile,
            @Closed1Redirect = Closed1_RedirectToNumber,
            @Closed1ClearCall = ISNULL(Closed1_ClearCall, 1),
            @Closed2Msg = Closed2_MessageAudioFile,
            @Closed2Redirect = Closed2_RedirectToNumber,
            @Closed2ClearCall = ISNULL(Closed2_ClearCall, 1),
            @Closed3Msg = Closed3_MessageAudioFile,
            @Closed3Redirect = Closed3_RedirectToNumber,
            @Closed3ClearCall = ISNULL(Closed3_ClearCall, 1)
        FROM OpeningHours
        WHERE ScheduleID = @ScheduleID
            AND DayOfWeek = @DayOfWeek;

        IF @IsClosed = 1 OR (@P1Start IS NULL AND @P2Start IS NULL AND @P3Start IS NULL AND @P4Start IS NULL)
        BEGIN
            SET @Status = 'Closed';
            SET @Message = ISNULL(@DefaultMsg, '');
            SET @MessageAudioFile = ISNULL(@DefaultAudioFile, '');
            SET @RedirectNumber = ISNULL(@DefaultRedirect, '');
            SET @ClearCall = ISNULL(@DefaultClearCall, 1);
        END
        ELSE IF (@P1Start IS NOT NULL AND @CurrentTime BETWEEN @P1Start AND @P1End)
        BEGIN
            SET @Status = 'Open';
            SET @RedirectNumber = ISNULL(@P1OpenRedirect, '');
            SET @ClearCall = 0;
        END
        ELSE IF (@P2Start IS NOT NULL AND @CurrentTime BETWEEN @P2Start AND @P2End)
        BEGIN
            SET @Status = 'Open';
            SET @RedirectNumber = ISNULL(@P2OpenRedirect, '');
            SET @ClearCall = 0;
        END
        ELSE IF (@P3Start IS NOT NULL AND @CurrentTime BETWEEN @P3Start AND @P3End)
        BEGIN
            SET @Status = 'Open';
            SET @RedirectNumber = ISNULL(@P3OpenRedirect, '');
            SET @ClearCall = 0;
        END
        ELSE IF (@P4Start IS NOT NULL AND @CurrentTime BETWEEN @P4Start AND @P4End)
        BEGIN
            SET @Status = 'Open';
            SET @RedirectNumber = ISNULL(@P4OpenRedirect, '');
            SET @ClearCall = 0;
        END
        ELSE
        BEGIN
            SET @Status = 'Closed';

            DECLARE @LastPeriodEnd TIME;
            IF @P4Start IS NOT NULL SET @LastPeriodEnd = @P4End;
            ELSE IF @P3Start IS NOT NULL SET @LastPeriodEnd = @P3End;
            ELSE IF @P2Start IS NOT NULL SET @LastPeriodEnd = @P2End;
            ELSE IF @P1Start IS NOT NULL SET @LastPeriodEnd = @P1End;

            IF @CurrentTime < @P1Start OR @CurrentTime > @LastPeriodEnd
            BEGIN
                SET @Message = ISNULL(@DefaultMsg, '');
                SET @MessageAudioFile = ISNULL(@DefaultAudioFile, '');
                SET @RedirectNumber = ISNULL(@DefaultRedirect, '');
                SET @ClearCall = ISNULL(@DefaultClearCall, 1);
            END
            ELSE IF @P2Start IS NOT NULL AND @CurrentTime > @P1End AND @CurrentTime < @P2Start
            BEGIN
                SET @Message = '';
                SET @MessageAudioFile = ISNULL(@Closed1Msg, '');
                SET @RedirectNumber = ISNULL(@Closed1Redirect, '');
                SET @ClearCall = @Closed1ClearCall;
            END
            ELSE IF @P3Start IS NOT NULL AND @CurrentTime > @P2End AND @CurrentTime < @P3Start
            BEGIN
                SET @Message = '';
                SET @MessageAudioFile = ISNULL(@Closed2Msg, '');
                SET @RedirectNumber = ISNULL(@Closed2Redirect, '');
                SET @ClearCall = @Closed2ClearCall;
            END
            ELSE IF @P4Start IS NOT NULL AND @CurrentTime > @P3End AND @CurrentTime < @P4Start
            BEGIN
                SET @Message = '';
                SET @MessageAudioFile = ISNULL(@Closed3Msg, '');
                SET @RedirectNumber = ISNULL(@Closed3Redirect, '');
                SET @ClearCall = @Closed3ClearCall;
            END
            ELSE
            BEGIN
                SET @Message = ISNULL(@DefaultMsg, '');
                SET @MessageAudioFile = ISNULL(@DefaultAudioFile, '');
                SET @RedirectNumber = ISNULL(@DefaultRedirect, '');
                SET @ClearCall = ISNULL(@DefaultClearCall, 1);
            END
        END
    END

    -- ----------------------------------------------------------------
    -- AVALANCHE: Separate check — does NOT affect the fields above.
    -- If an active Avalanche exception exists, return its audio file.
    -- The IVR plays this message BEFORE the normal call routing.
    -- ----------------------------------------------------------------
    DECLARE @IsAvalancheActive BIT = 0;
    DECLARE @AvalancheAudioFile NVARCHAR(255) = '';

    IF EXISTS (
        SELECT 1 FROM ScheduleExceptions
        WHERE ScheduleID = @ScheduleID
            AND IsActive = 1
            AND IsAvalanche = 1
            AND @CheckDateTime BETWEEN StartDateTime AND EndDateTime
    )
    BEGIN
        SET @IsAvalancheActive = 1;
        SELECT TOP 1
            @AvalancheAudioFile = ISNULL(ClosedMessageAudioFile, '')
        FROM ScheduleExceptions
        WHERE ScheduleID = @ScheduleID
            AND IsActive = 1
            AND IsAvalanche = 1
            AND @CheckDateTime BETWEEN StartDateTime AND EndDateTime
        ORDER BY StartDateTime DESC;
    END

    -- Return all fields: unchanged original + new Avalanche fields
    SELECT
        @Status AS Status,
        @Message AS Message,
        @MessageAudioFile AS AudioFile,
        @RedirectNumber AS RedirectNumber,
        @ClearCall AS ClearCall,
        @ExceptionType AS ExceptionType,
        @CheckDateTime AS CheckedDateTime,
        @IsAvalancheActive AS IsAvalancheActive,
        @AvalancheAudioFile AS AvalancheAudioFile;
END;
GO

PRINT 'Migration complete. IsAvalanche column added and usp_GetScheduleStatus updated.';
