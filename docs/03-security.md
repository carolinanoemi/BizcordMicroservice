# Task 3: Security

## Design Decisions

### East/West Security

Kommunikation mellem microservices (east/west traffic) skal beskyttes, så en bruger ikke bare kan kalde interne endpoints direkte. Dette er løst med **rolle-baseret adgangskontrol**:

- **User-facing ruter** (`/messages/*`) kræver rollen `member` — det er almindelige brugere
- **Interne ruter** (`/internal/messages/*`) kræver rollen `internal-service` — det er kun andre microservices

Andre services i systemet (f.eks. User Service) har et JWT token med rollen `internal-service`. Normale brugere har kun `member`-rollen og kan derfor ikke kalde de interne endpoints, selvom de kender URL'en.

Begge typer ruter bruger det samme JWT authentication-system, bare med forskellige rollekrav.

### HashiCorp Vault

I stedet for at gemme connection strings etc. i environment variables eller config-filer, har jeg brugt **HashiCorp Vault** som en central secret manager.

**Hvorfor Vault i stedet for environment variables?**
- Environment variables kan læses af alle processer på maskinen
- Vault har adgangskontrol, audit logging, og kan rotere secrets automatisk
- En central sted for alle connection string etc. på tværs af services

**Fallback-strategi:** Hvis Vault ikke er tilgængelig, falder servicen automatisk tilbage til environment variables. Det gør at appen virker både med og uden Vault.

`VaultService` kalder Vault's HTTP API (`v1/secret/data/{path}`) med et token fra `VAULT_TOKEN` environment variablen.

## Filer

| Fil | Beskrivelse |
|-|-|
| `apps/api-gateway/src/Configuration/ocelot.messaging.json` | Ruter med `member` og `internal-service` rollekrav |
| `apps/vault/config.hcl` | Vault server-konfiguration |
| `apps/vault/compose.yaml` | Docker Compose til at køre Vault |
| `MessagingService/Infrastructure/VaultService.cs` | HTTP-klient til Vault API med fallback |
| `MessagingService/Program.cs` | Startup der prøver Vault først, falder tilbage til env vars |

## Kør og verificer

### Start Vault

```bash
cd apps/vault
docker compose up -d
```

### Gem en secret i Vault

```powershell
# Initialiser og unseal Vault (kun første gang)
Invoke-RestMethod -Method Post -Uri "http://localhost:8200/v1/sys/init" `
  -ContentType "application/json" `
  -Body '{"secret_shares": 1, "secret_threshold": 1}'

# Gem RabbitMQ connection string
Invoke-RestMethod -Method Post -Uri "http://localhost:8200/v1/secret/data/messaging" `
  -Headers @{"X-Vault-Token" = "<root-token>"} `
  -ContentType "application/json" `
  -Body '{"data": {"RabbitMqConnection": "host=rabbitmq"}}'
```

### Verificer

Start messaging-servicen med `VAULT_ADDR` og `VAULT_TOKEN` sat. I loggen ses enten "Loaded secret from Vault" eller "Vault unavailable, falling back to environment variable".
