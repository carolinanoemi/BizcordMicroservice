# Task 5: Maintainability og Decoupling

## Design Decisions

### Sidecar Pattern (Fluentd)

Jeg valgte at bruge **Fluentd** som en sidecar-container til at samle logs fra messaging servicen.

**Hvad er en sidecar?** En ekstra container der kører ved siden af hovedcontaineren og løser en tværgående opgave (her: log-indsamling). Messaging-servicen skriver bare til standard output som normalt, og Fluentd-containeren samler logs op og kan sende dem videre til et centralt system.

**Hvorfor sidecar i stedet for at logge direkte fra appen?**
- App-koden behøver ikke kende til log-infrastrukturen
- Man kan skifte log-destination ved at ændre `fluent.conf` uden at røre app-koden
- Adskillelse af ansvar: forretningslogik og log-infrastruktur er uafhængige

**Setup i Docker Compose:**
- `messaging-service` bruger `json-file` logging driver (Docker skriver logs til filer)
- `fluentd` container mounter Docker's log-directory og tailer logfilerne
- Fluentd outputter til standard output i dette setup, men kan nemt konfigureres til Elasticsearch, Splunk, osv.

### GraphQL Presentation Layer (HotChocolate)

**GraphQL-lag** er tilføjet ved siden af det eksisterende REST API. Det er **BFF-mønsteret** (Backend-For-Frontend).

**Hvorfor GraphQL ved siden af REST?**
- REST returnerer altid alle felter — GraphQL lader frontend'en vælge præcis hvad den har brug for
- Frontend kan kombinere flere forespørgsler i en enkelt request
- REST API'en bruges stadig af andre microservices, GraphQL er til frontend-klienter

**Implementation:**
- Bruger **HotChocolate v15** (et .NET GraphQL-bibliotek)
- `[QueryType]` og `[MutationType]` attributter registrerer automatisk queries og mutations
- GraphQL-laget kalder de samme `IMessageService`-metoder som REST-controlleren — ingen duplikeret logik

| Endpoint | Bruges af | Returnerer |
|-|-|-|
| `/api/messages/*` (REST) | Andre microservices | Altid alle felter |
| `/graphql` (GraphQL) | Frontend-klienter | Kun de felter klienten beder om |

## Filer

| Fil | Beskrivelse |
|-|-|
| `apps/messaging-microservice/fluentd/fluent.conf` | Fluentd konfiguration (tail Docker logs, output til stdout) |
| `apps/messaging-microservice/docker-compose.yml` | Docker Compose med messaging-service, RabbitMQ og Fluentd sidecar |
| `MessagingService/GraphQL/MessageQuery.cs` | GraphQL queries (hent besked, hent beskeder i kanal) |
| `MessagingService/GraphQL/MessageMutation.cs` | GraphQL mutations (send, rediger, slet besked) |
| `MessagingService/Program.cs` | Registrerer GraphQL server med HotChocolate |

## Kør og verificer

### Sidecar

```bash
cd apps/messaging-microservice
docker compose up --build
```

I terminalen ses der logs fra alle tre containere (rabbitmq, messaging-service, fluentd). Fluentd-containeren viser de logs den samler op fra messaging-servicen.

### GraphQL

1. Start messaging-servicen:
   ```bash
   dotnet run --project apps/messaging-microservice/src/MessagingService
   ```

2. Åbn GraphQL playground i browseren: http://localhost:5280/graphql

3. Test en query:
   ```graphql
   query {
     messagesByChannel(channelId: "00000000-0000-0000-0000-000000000001") {
       id
       content
       authorId
     }
   }
   ```

4. Test en mutation:
   ```graphql
   mutation {
     sendMessage(input: {
       content: "Hello from GraphQL!"
       channelId: "00000000-0000-0000-0000-000000000001"
       authorId: "00000000-0000-0000-0000-000000000002"
     }) {
       id
       content
       postedAt
     }
   }
   ```
