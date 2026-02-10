USE Scheduler2;
GO

DECLARE 
    @Username                nvarchar(256) = N'Admin3',
    @DisplayName             nvarchar(256) = N'Administrator',
    @Email                   nvarchar(256) = NULL,          -- or N'user@domain.com'
    @IsAdmin                 bit           = 1,
    @IsActive                bit           = 1,
    @Notes                   nvarchar(max) = NULL,
    @PinHash                 nvarchar(max) = N'AQAAAAIAAYagAAAAEIVWkrbLLtA4SbHe+X9Mck28eniP2H9WWlf2aYUXtTtaHYeta1xRIaykBvk1tdB6OA==',
    @ShowInactiveSchedules   bit           = 1,
    @TenantID                int           = 1;

IF EXISTS (SELECT 1 FROM dbo.Users WHERE Username = @Username)
BEGIN
    RAISERROR('User already exists: %s', 16, 1, @Username);
    RETURN;
END

INSERT INTO dbo.Users
(
    Username,
    DisplayName,
    Email,
    IsAdmin,
    IsActive,
    CreatedDate,
    LastLoginDate,
    Notes,
    PinHash,
    FailedLoginAttempts,
    LockoutEnd,
    ShowInactiveSchedules,
    TenantID
)
VALUES
(
    @Username,
    @DisplayName,
    @Email,
    @IsAdmin,
    @IsActive,
    SYSDATETIME(),
    NULL,
    @Notes,
    @PinHash,
    0,
    NULL,
    @ShowInactiveSchedules,
    @TenantID
);

SELECT *
FROM dbo.Users
WHERE Username = @Username;
GO

