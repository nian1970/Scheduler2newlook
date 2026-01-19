using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SchedulerWeb.Data;
using SchedulerWeb.Models;
using SchedulerWeb.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllersWithViews();
builder.Services.AddHttpContextAccessor();

// Session
builder.Services.AddDistributedMemoryCache();
builder.Services.AddSession(options =>
{
    options.IdleTimeout = TimeSpan.FromHours(8); // Match cookie timeout
    options.Cookie.HttpOnly = true;
    options.Cookie.IsEssential = true;
    options.Cookie.Name = "SchedulerWeb.Session";
});

// DB
builder.Services.AddDbContext<SchedulerDbContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("DefaultConnection")));

// DI
builder.Services.AddScoped<IScheduleRepository, ScheduleRepository>();
builder.Services.AddScoped<IUserService, UserService>();
builder.Services.AddScoped<RecurrenceService>();

// Hashing for PINs
builder.Services.AddScoped<IPasswordHasher<AppUser>, PasswordHasher<AppUser>>();

// Cookie auth
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.LoginPath = "/Account/Login";
        options.LogoutPath = "/Account/Logout";
        options.AccessDeniedPath = "/Account/AccessDenied";

        options.ExpireTimeSpan = TimeSpan.FromHours(8);
        options.SlidingExpiration = true;

        options.Cookie.Name = "SchedulerWeb.Auth";
        options.Cookie.HttpOnly = true;
        options.Cookie.IsEssential = true;
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;

        // ✅ FIXED: Activity tracking for session refresh
        options.Events.OnValidatePrincipal = async context =>
        {
            var userService = context.HttpContext.RequestServices
                .GetRequiredService<IUserService>();
            var user = await userService.GetCurrentUserAsync();

            if (user != null)
            {
                // Update last activity every 5 minutes
                var lastUpdateKey = "LastUpdate";

                // ✅ CORRECT WAY: Use TryGetValue instead of GetValueOrDefault
                string? lastUpdateStr = null;
                context.Properties.Items.TryGetValue(lastUpdateKey, out lastUpdateStr);

                DateTime lastUpdate = DateTime.MinValue;
                if (!string.IsNullOrEmpty(lastUpdateStr))
                {
                    DateTime.TryParse(lastUpdateStr, out lastUpdate);
                }

                if (DateTime.UtcNow - lastUpdate > TimeSpan.FromMinutes(5))
                {
                    context.Properties.Items[lastUpdateKey] = DateTime.UtcNow.ToString("o");
                    context.ShouldRenew = true;
                }
            }
        };
    });

builder.Services.AddAuthorization();

var app = builder.Build();

// Optional: Seed admin user (comment out after first run)
/*
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<SchedulerDbContext>();
    var hasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher<AppUser>>();

    var username = "admin";
    var pin = "admin123";

    var user = db.AppUsers.FirstOrDefault(u => u.Username == username);
    if (user == null)
    {
        user = new AppUser
        {
            Username = username,
            DisplayName = "Administrator",
            IsAdmin = true,
            IsActive = true,
            CreatedDate = DateTime.Now
        };

        user.PinHash = hasher.HashPassword(user, pin);
        db.AppUsers.Add(user);
        db.SaveChanges();
        
        Console.WriteLine($"Admin user created: {username} / {pin}");
    }
}
*/

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();

app.UseRouting();

app.UseSession();

// IMPORTANT order
app.UseAuthentication();
app.UseAuthorization();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

app.Run();