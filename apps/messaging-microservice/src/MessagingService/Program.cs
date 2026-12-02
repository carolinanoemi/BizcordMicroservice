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

// --- GraphQL presentation layer (HotChocolate) ---
// This adds a second way to access our messaging data.
// REST API is still at /api/messages (for other microservices).
// GraphQL is at /graphql (for frontend clients / BFF pattern).
//
// HotChocolate automatically finds our [QueryType] and [MutationType]
// classes (MessageQuery and MessageMutation) and registers them.
// The frontend can query exactly the fields it needs - no over-fetching.
builder.Services
    .AddGraphQLServer()
    .AddQueryType()
    .AddMutationType();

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

// Map GraphQL endpoint at /graphql
// HotChocolate also provides a visual playground at /graphql
// (like Swagger, but for GraphQL) where you can test queries
app.MapGraphQL();

app.Run();

// This line makes the Program class visible to the test project,
// so TestWebApplicationFactory can reference it with WebApplicationFactory<Program>
public partial class Program { }
