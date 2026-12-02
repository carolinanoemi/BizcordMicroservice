using EasyNetQ;

namespace MessagingService.Messaging;

public static class MessageClientExtensions
{
    public static IServiceCollection AddMessageClient(this IServiceCollection services, string connectionString)
    {
        // Register EasyNetQ (the RabbitMQ library)
        services.AddEasyNetQ(connectionString).UseSystemTextJson();

        // Register the real RabbitMQ client so the resilient wrapper can use it
        services.AddSingleton<RabbitMqMessageClient>();

        // Register IMessageClient as the resilient wrapper.
        // When any class asks for IMessageClient, they get the
        // ResilientMessageClient which adds retry, timeout and
        // circuit breaker around every publish call.
        services.AddSingleton<IMessageClient, ResilientMessageClient>();

        return services;
    }
}
