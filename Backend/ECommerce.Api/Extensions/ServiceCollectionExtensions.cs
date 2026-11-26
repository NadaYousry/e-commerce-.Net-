using System.Security.Claims;
using System.Text.Json.Serialization;
using ECommerce.Api.Common;
using ECommerce.Api.Domain;
using ECommerce.Api.Features.Admin;
using ECommerce.Api.Features.Auth;
using ECommerce.Api.Features.Carts;
using ECommerce.Api.Features.Catalog;
using ECommerce.Api.Features.Checkout;
using ECommerce.Api.Features.Delivery;
using ECommerce.Api.Features.Notifications;
using ECommerce.Api.Features.Orders;
using ECommerce.Api.Features.ProductImages;
using ECommerce.Api.Infrastructure.BackgroundJobs;
using ECommerce.Api.Infrastructure.Email;
using ECommerce.Api.Infrastructure.FileStorage;
using ECommerce.Api.Infrastructure.Payments;
using ECommerce.Api.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

namespace ECommerce.Api.Extensions;

/// <summary>
/// Dependency injection setup, grouped by concern so Program.cs reads like a table of contents.
/// Lifetimes: Scoped = one instance per HTTP request (anything using the DbContext); Singleton = one for the whole app
/// (stateless helpers, settings readers).
/// </summary>
public static class ServiceCollectionExtensions
{
    /// <summary>Controllers, JSON settings, consistent error responses and OpenAPI.</summary>
    public static IServiceCollection AddApiDefaults(this IServiceCollection services)
    {
        services.AddControllers()
            .AddJsonOptions(options =>
            {
                options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
                // Trims every incoming JSON string before validation (see TrimmingStringConverter).
                options.JsonSerializerOptions.Converters.Add(new TrimmingStringConverter());
            });
        services.AddOpenApi(options => options.AddDocumentTransformer<BearerSecuritySchemeTransformer>());

        // Every error is an RFC 7807 ProblemDetails body; services throw, ApiExceptionHandler picks the status code.
        services.AddProblemDetails();
        services.AddExceptionHandler<ApiExceptionHandler>();

        // The clock as a service, so tests can control "now" (expiry of carts, uploads and payment attempts).
        services.AddSingleton(TimeProvider.System);
        return services;
    }

    public static IServiceCollection AddPersistence(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddDbContext<ECommerceDbContext>(options =>
            options.UseSqlite(configuration.GetConnectionString("DefaultConnection")));
        return services;
    }

    /// <summary>ASP.NET Core Identity (users, roles, password hashing, lockout) and JWT bearer authentication.</summary>
    public static IServiceCollection AddIdentityAndJwt(this IServiceCollection services, IConfiguration configuration)
    {
        services
            .AddIdentityCore<ApplicationUser>(options =>
            {
                options.User.RequireUniqueEmail = true;
                // Keep in sync with PASSWORD_RULES in frontend/src/validation.js.
                options.Password.RequiredLength = ValidationRules.PasswordMinLength;
                options.Password.RequireUppercase = true;
                options.Password.RequireLowercase = true;
                options.Password.RequireDigit = true;
                options.Password.RequireNonAlphanumeric = true;
                // Brute-force protection used by AuthService.LoginAsync. password attempts are tracked in the AspNetUsers.LockoutEnd column, which is automatically updated by UserManager.AccessFailedAsync.
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(5);
            })
            .AddRoles<IdentityRole<Guid>>()
            .AddEntityFrameworkStores<ECommerceDbContext>()
            // Signed, expiring tokens for the staff invitation link (Identity's password-reset tokens). A token
            // embeds the user's SecurityStamp, so it stops working once the password is set, or after a resend.
            .AddDefaultTokenProviders();
        services.Configure<DataProtectionTokenProviderOptions>(options => options.TokenLifespan = StaffInvitation.LinkLifetime);

        var jwtSection = configuration.GetSection("JwtSettings");
        services.Configure<JwtSettings>(jwtSection);
        var jwtSettings = jwtSection.Get<JwtSettings>() ?? new JwtSettings();
        var signingKey = jwtSettings.GetSigningKey(); // throws at startup if the key is missing or too short

        services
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
                    ClockSkew = TimeSpan.FromMinutes(1),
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
                        // validate the user securitystamp is still active and the token's SecurityStamp matches the current one in the database.
                        if (user is null || !user.IsActive || string.IsNullOrEmpty(tokenStamp) || tokenStamp != user.SecurityStamp)
                        {
                            context.Fail("This session is no longer valid. Please sign in again.");
                        }
                    },
                };
            });

        services.AddAuthorization();
        services.AddScoped<IJwtTokenService, JwtTokenService>();
        services.AddScoped<IAuthService, AuthService>();
        return services;
    }

    /// <summary>The business features (Features/*). Each interface has one implementation; tests can swap them.</summary>
    public static IServiceCollection AddFeatures(this IServiceCollection services, IConfiguration configuration)
    {
        // Catalogue and inventory
        services.AddScoped<IProductCatalogService, ProductCatalogService>();
        services.AddScoped<IProductAdminService, ProductAdminService>();
        services.AddScoped<ICategoryService, CategoryService>();
        services.AddScoped<IInventoryService, InventoryService>();

        // Product images (temporary uploads -> product images)
        services.Configure<ImageUploadOptions>(configuration.GetSection("ImageUpload"));
        services.AddScoped<IProductImageService, ProductImageService>();
        services.AddScoped<ITemporaryUploadService, TemporaryUploadService>();

        // Cart (guests by cookie, customers by token)
        services.Configure<CartOptions>(configuration.GetSection("Cart"));
        services.AddScoped<ICartService, CartService>();
        services.AddSingleton<GuestCartCookie>();
        services.AddSingleton<CartOwnerResolver>();

        // Checkout, delivery and orders
        services.AddScoped<IOrderPricingService, OrderPricingService>();
        services.AddScoped<IDeliveryFeeCalculator, CountryDeliveryFeeCalculator>();
        services.AddScoped<ICheckoutService, CheckoutService>();
        services.AddScoped<IOrderService, OrderService>();

        // Admin
        services.AddScoped<IUserManagementService, UserManagementService>();
        services.AddScoped<IAdminDashboardService, AdminDashboardService>();

        // Notifications (decides which emails to queue)
        services.AddScoped<INotificationEmails, NotificationEmails>();
        return services;
    }

    /// <summary>
    /// Integrations with the outside world, each behind an interface: swap the class registered here to change
    /// provider (cloud storage, a real payment gateway, another email service) without touching the features.
    /// </summary>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<FileStorageOptions>(configuration.GetSection("FileStorage"));
        services.AddSingleton<IFileStorage, LocalFileStorage>();

        services.Configure<PaymentOptions>(configuration.GetSection("Payments"));
        services.AddSingleton<IPaymentGateway, MockPaymentGateway>();

        // Emails: templates -> outbox table (same transaction as the business change) -> background worker -> SMTP.
        services.Configure<EmailOptions>(configuration.GetSection("Email"));
        services.AddSingleton<EmailTemplateRenderer>();
        services.AddSingleton<IEmailSender, SmtpEmailSender>();
        // job that runs every interval and sends all queued emails in the outbox table. The outbox is a table in the same database as the business data, so sending an email is part of the same transaction as the business change (e.g. order placed, password reset).
        services.AddScoped<EmailOutboxProcessor>();
        services.AddHostedService<EmailOutboxWorker>();

        // Periodic housekeeping. Each task is a small class; the worker runs them all every interval.
        services.Configure<MaintenanceOptions>(configuration.GetSection("Maintenance"));
        services.AddHostedService<MaintenanceWorker>();
        // job that runs every interval and cleans up expired guest carts (the cookie is gone, but the cart is still in the database).
        services.AddScoped<IMaintenanceTask, GuestCartCleanupTask>();
        // job that runs every interval and cleans up expired temporary uploads (the file is gone, but the database record is still there).
        services.AddScoped<IMaintenanceTask, TemporaryUploadCleanupTask>();
        return services;
    }

    public static IServiceCollection AddFrontendCors(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddCors(options => options.AddPolicy(CorsPolicyName, policy =>
            policy.WithOrigins(configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? ["http://localhost:5173"])
                .AllowAnyHeader()
                .AllowAnyMethod()
                // Lets the browser send the guest cart cookie with cross-origin API calls. This is only allowed
                // together with an explicit list of origins (never "*"), which is what WithOrigins sets.
                .AllowCredentials()));
        return services;
    }

    public const string CorsPolicyName = "Frontend";
}
