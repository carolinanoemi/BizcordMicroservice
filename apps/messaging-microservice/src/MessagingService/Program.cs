using MessagingService.Infrastructure;
using MessagingService.Messaging;
using MessagingService.Repositories;
using MessagingService.Services;

var builder = WebApplication.CreateBuilder(args);

// --- Register services for dependency injection ---
// When a class asks for IMessageRepository, give it the in-memory version
builder.Services.AddSingleton<IMessageRepository, InMemoryMessageRepository>();

// When a class asks for IMessageService, give it our MessageService
builder.Services.AddScoped<IMessageService, MessageService>();

// --- Vault integration ---
// Try to load the RabbitMQ connection string from HashiCorp Vault.
// If Vault is not available (not running, token not set, sealed),
// fall back to the RABBITMQ_HOST environment variable.
// This way the microservice works both with and without Vault.
var vaultService = new VaultService(
    LoggerFactory.Create(b => b.AddConsole()).CreateLogger<VaultService>());

var rabbitConnection = await vaultService.GetSecretAsync("messaging", "RabbitMqConnection");

if (rabbitConnection == null)
{
    // Vault not available - fall back to environment variable
    var rabbitHost = Environment.GetEnvironmentVariable("RABBITMQ_HOST") ?? "localhost";
    rabbitConnection = $"host={rabbitHost}";
}

// Register our RabbitMQ message client with the connection string
// (either from Vault or from the environment variable fallback)
builder.Services.AddMessageClient(rabbitConnection);

// Register controllers (tells .NET to look for classes with [ApiController])
builder.Services.AddControllers();

// Register Swagger for API documentation and testing UI
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

var app = builder.Build();

// In development, enable Swagger UI at /swagger so we can test our endpoints visually
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseHttpsRedirection();

// Map controller routes (connects the [Route] attributes to actual URLs)
app.MapControllers();

app.Run();

// This line makes the Program class visible to the test project,
// so TestWebApplicationFactory can reference it with WebApplicationFactory<Program>
public partial class Program { }
