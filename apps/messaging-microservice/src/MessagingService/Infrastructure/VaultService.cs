using System.Net;
using System.Text.Json;

namespace MessagingService.Infrastructure;

/// <summary>
/// Reads secrets from HashiCorp Vault at startup.
/// Instead of hardcoding secrets like API keys or connection strings
/// in appsettings.json or environment variables, this service fetches
/// them from Vault using its HTTP API.
///
/// How it works:
/// 1. The microservice starts and calls VaultService.GetSecretAsync()
/// 2. VaultService sends a GET request to Vault with the application token
/// 3. Vault checks the token's policy - if the token is allowed to read
///    this path, it returns the secret
/// 4. The microservice uses the secret value (e.g. as a RabbitMQ connection string)
///
/// Security:
/// - The Vault token is passed as an environment variable (VAULT_TOKEN),
///   never committed to source code
/// - The application token has a limited policy - it can only read
///   the specific path it needs, nothing else
/// - The token has a TTL (time to live) and expires automatically
/// </summary>
public class VaultService
{
    private readonly HttpClient _client;
    private readonly ILogger<VaultService> _logger;

    public VaultService(ILogger<VaultService> logger)
    {
        _logger = logger;

        // Read Vault address from environment variable, default to localhost
        var address = Environment.GetEnvironmentVariable("VAULT_ADDR")
            ?? "http://localhost:8200";

        // Read the application token - this must be set at runtime
        var token = Environment.GetEnvironmentVariable("VAULT_TOKEN")
            ?? "";

        _client = new HttpClient
        {
            BaseAddress = new Uri(address.TrimEnd('/') + "/"),
            Timeout = TimeSpan.FromSeconds(5)
        };

        if (!string.IsNullOrEmpty(token))
        {
            _client.DefaultRequestHeaders.Add("X-Vault-Token", token);
        }
    }

    /// <summary>
    /// Fetches a specific secret value from Vault.
    /// path: the Vault path, e.g. "messaging" reads from secret/data/messaging
    /// key: the key inside the secret, e.g. "RabbitMqConnection"
    /// Returns the secret value, or null if Vault is unavailable.
    /// </summary>
    public async Task<string?> GetSecretAsync(string path, string key)
    {
        try
        {
            // KV v2 API path is /v1/secret/data/{path}
            var response = await _client.GetAsync($"v1/secret/data/{path}");

            if (response.StatusCode == HttpStatusCode.Forbidden)
            {
                _logger.LogError(
                    "Vault denied access to secret/{Path} - check token and policy", path);
                return null;
            }

            response.EnsureSuccessStatusCode();

            // KV v2 wraps the data in data.data
            using var document = JsonDocument.Parse(
                await response.Content.ReadAsStringAsync());

            var value = document.RootElement
                .GetProperty("data")
                .GetProperty("data")
                .GetProperty(key)
                .GetString();

            if (string.IsNullOrWhiteSpace(value))
            {
                _logger.LogWarning("Vault secret {Key} at secret/{Path} is empty", key, path);
                return null;
            }

            _logger.LogInformation(
                "Successfully loaded secret {Key} from Vault (value not displayed)", key);
            return value;
        }
        catch (Exception ex)
        {
            // Vault might be sealed, unreachable, or the token expired.
            // Log the error but do not crash - fall back to environment variables.
            _logger.LogWarning(ex,
                "Could not read secret/{Path} from Vault - falling back to environment variables",
                path);
            return null;
        }
    }
}
