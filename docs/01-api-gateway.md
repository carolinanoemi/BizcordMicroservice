# Task 1: API Gateway

## Design Decisions

**Ocelot** bliver brugt som API Gateway foran messaging microservice. Gateway'en sidder som et one entry endpoint for alle klienter, i stedet for at de skal kende adressen på hver enkelt microservice.

### Routing

Alle requests til messaging-servicen går gennem gateway'en via `/messages/*` ruter. Gateway'en videresender dem til den rigtige microservice baseret på konfigurationen i `ocelot.messaging.json`.

Jeg valgte Ocelot fordi det er bygget specifikt til .NET og integrerer direkte med ASP.NET Core middleware-pipelinen.

### Authentication og Authorization

- Alle ruter kræver et gyldigt **JWT Bearer token**
- User-facing ruter (`/messages/*`) kræver rollen `member`
- Interne ruter (`/internal/messages/*`) kræver rollen `internal-service` (east/west security, se Task 3)
- Gateway'en forwarding brugerens `UserId` fra JWT token'et som en `X-UserId` header til downstream services

`RouteClaimsRequirement` bruges i Ocelot til at tjekke roller, og `AddHeadersToRequest` til at sende claims videre som headers. Det betyder at downstream services ikke selv skal parse JWT tokens.

## Filer

| Fil | Beskrivelse |
|-|-|
| `apps/api-gateway/src/Configuration/ocelot.messaging.json` | Routing-konfiguration med 5 user-ruter og 3 interne ruter |
| `apps/api-gateway/src/Program.cs` | Gateway startup med Ocelot og JWT middleware |
| `apps/api-gateway/src/Extensions/ServiceExtensions.cs` | JWT authentication setup |

## Kør og verificer

### Start gateway'en

```bash
cd apps/api-gateway
dotnet run --project src/api-gateway.csproj
```

Gateway'en kører på port 5000 (eller hvad der er sat i `launchSettings.json`).

### Test routing

Send en request til gateway'en med et gyldigt JWT token:

```bash
# Hent beskeder i en kanal via gateway'en
curl -H "Authorization: Bearer <token>" http://localhost:5000/messages/channel/<channelId>

# Send en besked via gateway'en
curl -X POST -H "Authorization: Bearer <token>" -H "Content-Type: application/json" \
  -d '{"content": "Hello!", "channelId": "<id>", "authorId": "<id>"}' \
  http://localhost:5000/messages
```

Requests uden token eller med forkert rolle returnerer `401 Unauthorized` eller `403 Forbidden`.
