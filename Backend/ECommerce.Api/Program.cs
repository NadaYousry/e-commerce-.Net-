using ECommerce.Api.Extensions;

// The composition root: what the app is made of (services) and how a request flows through it (middleware).
// The details of each group are in Extensions/.
var builder = WebApplication.CreateBuilder(args);

builder.Services
    .AddApiDefaults()
    .AddPersistence(builder.Configuration)
    .AddIdentityAndJwt(builder.Configuration)
    .AddFeatures(builder.Configuration)
    .AddInfrastructure(builder.Configuration)
    .AddFrontendCors(builder.Configuration);

var app = builder.Build();

// Middleware runs in this order for every request.
app.UseExceptionHandler();   // turns exceptions into ProblemDetails responses
app.UseStatusCodePages();    // ProblemDetails bodies for bare status codes (401, 404...)

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.UseSwaggerUI(options => options.SwaggerEndpoint("/openapi/v1.json", "ECommerce API v1"));
}

app.UseProductImages(); // serves product images from the file system (wwwroot/images/products)
app.UseCors(ServiceCollectionExtensions.CorsPolicyName);
app.UseAuthentication();     // who is calling (JWT)
app.UseAuthorization();      // may they call this endpoint ([Authorize])
app.MapControllers();

await app.SeedDatabaseAsync();
app.Run();

// Lets the integration tests (WebApplicationFactory<Program>) start this app.
public partial class Program { }
