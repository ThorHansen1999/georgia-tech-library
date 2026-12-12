namespace BuildingBlocks.Messaging;

public sealed class RabbitMqOptions
{
    /// <summary>AMQP connection string, e.g. amqp://guest:guest@localhost:5672/</summary>
    public string Uri { get; set; } = "amqp://guest:guest@localhost:5672/";

    /// <summary>Shown in the RabbitMQ management UI so you can see which service a connection belongs to.</summary>
    public string ClientName { get; set; } = "marketplace-service";
}
