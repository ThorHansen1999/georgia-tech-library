using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace BuildingBlocks.Messaging;

public static class MessagingExtensions
{
    /// <summary>Registers the shared RabbitMQ connection and publisher. Reads the "RabbitMq" config section.</summary>
    public static IServiceCollection AddRabbitMq(this IServiceCollection services, IConfiguration configuration)
    {
        services.Configure<RabbitMqOptions>(configuration.GetSection("RabbitMq"));
        services.AddSingleton<RabbitMqConnection>();
        services.AddSingleton<RabbitMqPublisher>();
        return services;
    }

    public static IHealthChecksBuilder AddRabbitMqCheck(this IHealthChecksBuilder builder) =>
        builder.AddCheck<RabbitMqHealthCheck>("rabbitmq");
}
