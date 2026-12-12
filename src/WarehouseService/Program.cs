using System.Text.Json.Serialization;
using BuildingBlocks.Auth;
using BuildingBlocks.Hosting;
using BuildingBlocks.Messaging;
using BuildingBlocks.Outbox;
using Microsoft.EntityFrameworkCore;
using WarehouseService.Data;
using WarehouseService.Domain;
using WarehouseService.Messaging;

var builder = WebApplication.CreateBuilder(args);
var connectionString = builder.Configuration.GetConnectionString("WarehouseDb")
    ?? throw new InvalidOperationException("Connection string 'WarehouseDb' is missing.");

// Hide .NET internals (type names) in JSON parse errors, and rely on explicit [Required] only.
builder.Services.AddControllers(o => o.SuppressImplicitRequiredAttributeForNonNullableReferenceTypes = true)
    .AddJsonOptions(o =>
    {
        o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter());
        o.AllowInputFormatterExceptionMessages = false;
    });
builder.Services.AddProblemDetails();
builder.Services.AddSingleton(TimeProvider.System);

// Own database (Postgres) + domain logic
builder.Services.AddDbContext<WarehouseDbContext>(o => o.UseNpgsql(connectionString));
builder.Services.AddScoped<StockService>();

// Messaging: consume listing events, publish StockChanged via the outbox
builder.Services.AddRabbitMq(builder.Configuration);
builder.Services.AddHostedService<ListingEventsConsumer>();
builder.Services.AddOutboxPublisher<WarehouseDbContext>();

builder.Services.AddMarketplaceJwtAuth(builder.Configuration);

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

await app.MigrateDatabaseAsync<WarehouseDbContext>();
app.Run();
