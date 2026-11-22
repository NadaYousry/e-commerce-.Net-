using ECommerce.Api.Data;
using ECommerce.Api.Entities;
using ECommerce.Api.Features.Carts;
using ECommerce.Api.Features.Catalog;
using ECommerce.Api.Features.Notifications;
using ECommerce.Api.Features.ProductImages;
using ECommerce.Api.Infrastructure.Email;
using ECommerce.Api.Infrastructure.BackgroundJobs;
using ECommerce.Api.OpenApi;
using ECommerce.Api.Seeding;
using ECommerce.Api.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using Microsoft.IdentityModel.Tokens;
using System.Security.Claims;
using System.Text;
using System.Text.Json.Serialization;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers()
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
        // Trims every incoming JSON string before validation (see TrimmingStringConverter).
        options.JsonSerializerOptions.Converters.Add(new TrimmingStringConverter());
    });
builder.Services.AddOpenApi(options =>
{
    options.AddDocumentTransformer<BearerSecuritySchemeTransformer>();
});
builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<ApiExceptionHandler>();
builder.Services.AddDbContext<ECommerceDbContext>(options =>
    options.UseSqlite(builder.Configuration.GetConnectionString("DefaultConnection")));

builder.Services.Configure<JwtSettings>(builder.Configuration.GetSection("JwtSettings"));
builder.Services.AddScoped<IJwtTokenService, JwtTokenService>();
builder.Services.AddScoped<IAuthService, AuthService>();
builder.Services.AddScoped<ICheckoutService, CheckoutService>();
builder.Services.AddScoped<IProductCatalogService, ProductCatalogService>();
builder.Services.AddScoped<IProductImageService, ProductImageService>();
builder.Services.AddScoped<IProductAdminService, ProductAdminService>();
builder.Services.AddScoped<ITemporaryUploadService, TemporaryUploadService>();
builder.Services.AddScoped<IOrderPricingService, OrderPricingService>();
builder.Services.AddScoped<IUserManagementService, UserManagementService>();
builder.Services.AddScoped<IOrderService, OrderService>();

// The clock as a service, so tests can control "now" (cart and upload expiry).
builder.Services.AddSingleton(TimeProvider.System);

// Database-backed cart for guests (cookie) and customers (token).
builder.Services.Configure<CartOptions>(builder.Configuration.GetSection("Cart"));
builder.Services.AddScoped<ICartService, CartService>();
builder.Services.AddSingleton<GuestCartCookie>();
builder.Services.AddSingleton<CartOwnerResolver>();

// Emails: templates -> outbox table (same transaction as the business change) -> background worker -> SMTP.
builder.Services.Configure<EmailOptions>(builder.Configuration.GetSection("Email"));
builder.Services.AddSingleton<EmailTemplateRenderer>();
builder.Services.AddScoped<INotificationEmails, NotificationEmails>();
builder.Services.AddScoped<EmailOutboxProcessor>();
builder.Services.AddSingleton<IEmailSender, SmtpEmailSender>();
builder.Services.AddHostedService<EmailOutboxWorker>();

// Periodic housekeeping (see MaintenanceWorker). Each task is a small class registered here.
builder.Services.Configure<MaintenanceOptions>(builder.Configuration.GetSection("Maintenance"));
builder.Services.AddHostedService<MaintenanceWorker>();
builder.Services.AddScoped<IMaintenanceTask, GuestCartCleanupTask>();
builder.Services.AddScoped<IMaintenanceTask, TemporaryUploadCleanupTask>();

// Swappable business rules / integrations: change the class here to change the behaviour app-wide.
// Delivery fees per country, read from the DeliveryCountries table (scoped: it uses the DbContext).
builder.Services.AddScoped<IDeliveryFeeCalculator, CountryDeliveryFeeCalculator>();
builder.Services.Configure<PaymentOptions>(builder.Configuration.GetSection("Payments"));
builder.Services.AddSingleton<IPaymentGateway, MockPaymentGateway>();

builder.Services.Configure<FileStorageOptions>(builder.Configuration.GetSection("FileStorage"));
builder.Services.Configure<ImageUploadOptions>(builder.Configuration.GetSection("ImageUpload"));
// Swap this registration to move uploads to cloud storage; nothing else needs to change.
builder.Services.AddSingleton<IFileStorage, LocalFileStorage>();

builder.Services
    .AddIdentityCore<ApplicationUser>(options =>
    {
        options.User.RequireUniqueEmail = true;
        // Keep in sync with PASSWORD_RULES in frontend/src/validation.js.
        options.Password.RequiredLength = ValidationRules.PasswordMinLength;
        options.Password.RequireUppercase = true;
        options.Password.RequireLowercase = true;
        options.Password.RequireDigit = true;
        options.Password.RequireNonAlphanumeric = true;
    })
    .AddRoles<IdentityRole<Guid>>()
    .AddEntityFrameworkStores<ECommerceDbContext>()
    .AddSignInManager();

var jwtSettings = builder.Configuration.GetSection("JwtSettings").Get<JwtSettings>() ?? new JwtSettings();
var signingKey = Encoding.UTF8.GetBytes(jwtSettings.Key.PadRight(32, '0').Substring(0, 32));

builder.Services
    .AddAuthentication(options =>
    {
        options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
        options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
    })
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(signingKey),
            ValidateIssuer = true,
            ValidIssuer = jwtSettings.Issuer,
            ValidateAudience = true,
            ValidAudience = jwtSettings.Audience,
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromMinutes(1)
        };

        // A signature check alone would accept a token until it expires. This extra check (one small
        // query per request) rejects tokens of deactivated users and tokens issued before a role/email
        // change, because those changes give the user a new SecurityStamp.
        options.Events = new JwtBearerEvents
        {
            OnTokenValidated = async context =>
            {
                var userManager = context.HttpContext.RequestServices.GetRequiredService<UserManager<ApplicationUser>>();
                var userId = context.Principal?.FindFirstValue(ClaimTypes.NameIdentifier);
                var tokenStamp = context.Principal?.FindFirstValue(AppClaimTypes.SecurityStamp);
                var user = userId is null ? null : await userManager.FindByIdAsync(userId);

                if (user is null || !user.IsActive || string.IsNullOrEmpty(tokenStamp) || tokenStamp != user.SecurityStamp)
                {
                    context.Fail("This session is no longer valid. Please sign in again.");
                }
            },
        };
    });

builder.Services.AddAuthorization();

builder.Services.AddCors(options =>
{
    options.AddPolicy("Frontend", policy =>
    {
        policy.WithOrigins(builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? ["http://localhost:5173"])
            .AllowAnyHeader()
            .AllowAnyMethod()
            // Lets the browser send the guest cart cookie with cross-origin API calls. This is only allowed
            // together with an explicit list of origins (never "*"), which is what WithOrigins sets.
            .AllowCredentials();
    });
});

var app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.UseSwaggerUI(options =>
    {
        options.SwaggerEndpoint("/openapi/v1.json", "ECommerce API v1");
    });
}

// Serve product images, e.g. GET /uploads/products/3f2a....jpg. Only the products folder is public:
// temporary uploads (uploads/temp) are never reachable by URL.
var fileStorageOptions = app.Configuration.GetSection("FileStorage").Get<FileStorageOptions>() ?? new FileStorageOptions();
var productImagesRoot = Path.Combine(fileStorageOptions.ResolveRootPath(app.Environment.ContentRootPath), StorageFolders.Products);
Directory.CreateDirectory(productImagesRoot);
app.UseStaticFiles(new StaticFileOptions
{
    FileProvider = new PhysicalFileProvider(productImagesRoot),
    RequestPath = $"{fileStorageOptions.RequestPath.TrimEnd('/')}/{StorageFolders.Products}",
});

app.UseCors("Frontend");
app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();

// Roles must exist in every environment (registration assigns "Customer").
await using (var roleScope = app.Services.CreateAsyncScope())
{
    await RoleSeeder.SeedAsync(roleScope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<Guid>>>());
}

if (app.Environment.IsDevelopment())
{
    await using var scope = app.Services.CreateAsyncScope();
    var database = scope.ServiceProvider.GetRequiredService<ECommerceDbContext>();
    await DevelopmentProductSeeder.SeedAsync(database);
    await DevelopmentAdminSeeder.SeedAsync(
        scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<Guid>>>(),
        scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>(),
        app.Configuration);
}

app.Run();

public partial class Program { }
