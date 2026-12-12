using BuildingBlocks.Hosting;
using BuildingBlocks.Messaging;
using SearchService.Messaging;
using SearchService.Search;
using StackExchange.Redis;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddControllers();
builder.Services.AddProblemDetails();

// Own read-optimised database: Redis with a search index
builder.Services.AddSingleton<IConnectionMultiplexer>(_ =>
{
    var options = ConfigurationOptions.Parse(builder.Configuration.GetConnectionString("Redis")
        ?? throw new InvalidOperationException("Connection string 'Redis' is missing."));
    options.AbortOnConnectFail = false; // keep retrying in the background instead of crashing at startup
    return ConnectionMultiplexer.Connect(options);
});
builder.Services.AddSingleton<BookSearchRepository>();

// Messaging: keep the read model updated from StockChanged events
builder.Services.AddRabbitMq(builder.Configuration);
builder.Services.AddHostedService<StockChangedConsumer>();

builder.Services.AddHealthChecks()
    .AddCheck<RedisHealthCheck>("redis")
    .AddRabbitMqCheck();

var app = builder.Build();

// Shows which instance answered - handy to see the load balancer spread requests.
app.Use(async (context, next) =>
{
    context.Response.Headers["X-Instance"] = Environment.MachineName;
    await next();
});

app.UseExceptionHandler();
app.UseStatusCodePages();
app.MapControllers();
app.MapMarketplaceHealthChecks();

await app.Services.GetRequiredService<BookSearchRepository>().EnsureIndexAsync(app.Lifetime.ApplicationStopping);
app.Run();
