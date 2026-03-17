using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using SchedulerWeb.Data;
using SchedulerWeb.Models;
using SchedulerWeb.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllersWithViews();
builder.Services.AddHttpContextAccessor();

builder.Services.AddHttpClient(); // enables IHttpClientFactory
builder.Services.AddHttpClient<CryptService>(); // for direct CryptService injection

// Session
builder.Services.AddDistributedMemoryCache();
builder.Services.AddSession(options =>
{
    options.IdleTimeout = TimeSpan.FromHours(8);
    options.Cookie.HttpOnly = true;
    options.Cookie.IsEssential = true;
    options.Cookie.Name = "SchedulerWeb.Session";
});

// DB
builder.Services.AddDbContext<SchedulerDbContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("DefaultConnection")));

//builder.Services.AddDbContextFactory<SchedulerDbContext>(options =>
//    options.UseSqlServer(builder.Configuration.GetConnectionString("DefaultConnection")));
builder.Services.AddDbContextFactory<SchedulerDbContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("DefaultConnection")),
    ServiceLifetime.Scoped);




// DI
builder.Services.AddScoped<IScheduleRepository, ScheduleRepository>();
builder.Services.AddScoped<IUserService, UserService>();
builder.Services.AddScoped<RecurrenceService>();
builder.Services.AddScoped<IAuditService, AuditService>();

builder.Services.Configure<SystemSettings>(builder.Configuration.GetSection("SystemSettings"));

// PIN hashing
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

        options.Events.OnValidatePrincipal = async context =>
        {
            var userService = context.HttpContext.RequestServices
                .GetRequiredService<IUserService>();
            var user = await userService.GetCurrentUserAsync();

            if (user != null)
            {
                const string lastUpdateKey = "LastUpdate";
                context.Properties.Items.TryGetValue(lastUpdateKey, out var lastUpdateStr);

                DateTime lastUpdate = DateTime.MinValue;
                if (!string.IsNullOrEmpty(lastUpdateStr))
                    DateTime.TryParse(lastUpdateStr, out lastUpdate);

                if (DateTime.UtcNow - lastUpdate > TimeSpan.FromMinutes(5))
                {
                    context.Properties.Items[lastUpdateKey] = DateTime.UtcNow.ToString("o");
                    context.ShouldRenew = true;
                }
            }
        };
    });

// ── Authorization policies ────────────────────────────────────────────────────
builder.Services.AddAuthorization(options =>
{
    // Sysadmin only
    options.AddPolicy("Sysadmin", policy =>
        policy.RequireClaim("UserRole", "0"));

    // ITAdmin or above (Sysadmin=0, ITAdmin=1)
    options.AddPolicy("ITAdmin", policy =>
        policy.RequireClaim("UserRole", "0", "1"));

    // TenantAdmin or above (Sysadmin=0, ITAdmin=1, TenantAdmin=2)
    options.AddPolicy("TenantAdmin", policy =>
        policy.RequireClaim("UserRole", "0", "1", "2"));

    // Any authenticated user (all roles)
    options.AddPolicy("AnyUser", policy =>
        policy.RequireAuthenticatedUser());
});

var app = builder.Build();

//if (!app.Environment.IsDevelopment())
//{
//    app.UseExceptionHandler("/Home/Error");
//    app.UseHsts();
//}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    // app.UseHsts();        // remove if you don't want HSTS
}

//app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseRouting();
app.UseSession();
app.UseAuthentication();
app.UseAuthorization();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

app.Run();
