using System.Text.Json.Serialization;
using BuildingBlocks.Auth;
using BuildingBlocks.Hosting;
using BuildingBlocks.Messaging;
using BuildingBlocks.Outbox;
using ListingService.Auth;
using ListingService.Data;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);
var connectionString = builder.Configuration.GetConnectionString("ListingDb")
    ?? throw new InvalidOperationException("Connection string 'ListingDb' is missing.");

// Hide .NET internals (type names) in JSON parse errors, and rely on explicit [Required] only.
builder.Services.AddControllers(o => o.SuppressImplicitRequiredAttributeForNonNullableReferenceTypes = true)
    .AddJsonOptions(o =>
    {
        o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
        o.AllowInputFormatterExceptionMessages = false;
    });
builder.Services.AddProblemDetails();
builder.Services.AddSingleton(TimeProvider.System);

// Own database (Postgres) + outbox → RabbitMQ
builder.Services.AddDbContext<ListingDbContext>(o => o.UseNpgsql(connectionString));
builder.Services.AddRabbitMq(builder.Configuration);
builder.Services.AddOutboxPublisher<ListingDbContext>();

// Authentication: this service issues tokens (demo users) and validates them
builder.Services.AddMarketplaceJwtAuth(builder.Configuration);
builder.Services.Configure<AuthUsersOptions>(builder.Configuration.GetSection("Auth"));
builder.Services.AddSingleton<TokenService>();

builder.Services.AddHealthChecks()
    .AddNpgSql(connectionString, name: "postgres")
    .AddRabbitMqCheck();

var app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
app.MapMarketplaceHealthChecks();

await app.MigrateDatabaseAsync<ListingDbContext>();
app.Run();
