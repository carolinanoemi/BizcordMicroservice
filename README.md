# Messaging Service

Microservice for the Bizcord platform.
Manages sending, storing, editing, and deleting messages in real time. Part of a larger microservices system where each team owns one service.

## Project Structure

```
apps/
  api-gateway/                  - Ocelot API Gateway (routing, auth, rate limiting)
  messaging-microservice/
    src/MessagingService/
      Controllers/              - REST API endpoints
      Domain/
        Entities/               - Message entity with factory method
        Events/                 - Internal domain events
        Exceptions/             - DomainException for business rules
      DTOs/                     - Request validation (CreateMessageRequest, UpdateMessageRequest)
      GraphQL/                  - GraphQL presentation layer (HotChocolate)
      Infrastructure/           - VaultService for HashiCorp Vault integration
      Messaging/                - RabbitMQ message client with Polly resilience
      Repositories/             - In-memory data storage
      Sagas/                    - Saga orchestrator for user ban workflow
      Services/                 - Business logic layer
      Shared/                   - Public-facing models (MessageDto)
    tests/MessagingService.Tests/
      Helpers/                  - FakeMessageClient, TestWebApplicationFactory
      MessageTests.cs           - Unit tests for Message.Create()
      ContractTests.cs          - Provider contract test for MessagePostedEvent
      IntegrationTests.cs       - Full round-trip API test (POST + GET)
    fluentd/                    - Fluentd sidecar configuration for log collection
  vault/                        - HashiCorp Vault configuration and Docker setup

packages/
  Shared.Contracts/
    Events/                     - MessagePostedEvent + BanSaga messages (shared contracts)

docs/                           - Design decisions and verification instructions
```

## Architecture

* **Layered architecture**: Controller -> Service -> Repository
* **Domain model**: Message entity with Message.Create() factory method and validation
* **Messaging**: RabbitMQ via EasyNetQ v8 for publishing events to other services
* **Shared contract**: MessagePostedEvent is the event all other services depend on

## API Gateway (Ocelot)

The API Gateway sits in front of the messaging service and handles:
* **Routing**: Forwards requests from `/messages/*` to the messaging service
* **Authentication**: Validates JWT Bearer tokens on all routes
* **Authorization**: Role-based access (`member` for user routes, `internal-service` for service-to-service)
* **East/West security**: Internal routes (`/internal/messages/*`) are only accessible by other services

## GraphQL (HotChocolate)

A BFF (Backend-For-Frontend) layer that lets frontends query exactly the data they need.

Available at `/graphql` with a built-in playground for testing.

**Queries:**
* `messageById(id)` - Get a single message
* `messagesByChannel(channelId)` - Get all messages in a channel

**Mutations:**
* `sendMessage(input)` - Create a new message
* `editMessage(id, input)` - Edit a message
* `deleteMessage(id)` - Soft-delete a message

## Reliability (Polly)

RabbitMQ communication is wrapped with resilience policies:
* **Timeout**: 5 seconds per attempt
* **Retry**: 3 attempts with exponential backoff (1s, 2s, 4s)
* **Circuit Breaker**: After 5 failures in 30s, pause for 30s
* **Fallback**: Catch all exceptions, log error, don't crash the request

## Secret Management (HashiCorp Vault)

Connection strings and secrets are loaded from HashiCorp Vault at startup.
Falls back to environment variables if Vault is unavailable.

## Saga Pattern

Handles the "user gets banned mid-conversation" workflow using orchestration:
1. Hide the banned user's messages + post system messages
2. Command User Service to invalidate sessions
3. Command VOIP Service to terminate calls
4. If any step fails, compensate in reverse order

## Sidecar (Fluentd)

A Fluentd container runs alongside the messaging service in Docker Compose and collects logs.
The messaging service just writes to stdout as normal - Fluentd handles shipping logs to a central system.

## REST API Endpoints

| Method | Endpoint | Description |
|-|-|-|
| GET | /api/messages/{id} | Get a single message by ID |
| GET | /api/messages/channel/{channelId} | Get all messages in a channel |
| POST | /api/messages | Send a new message |
| PUT | /api/messages/{id} | Edit a message |
| DELETE | /api/messages/{id} | Soft-delete a message |

## How to Run

### With dotnet CLI

```bash
dotnet run --project apps/messaging-microservice/src/MessagingService
```

### With Docker Compose

```bash
cd apps/messaging-microservice
docker compose up --build
```

This starts RabbitMQ, the Messaging Service, and the Fluentd sidecar.
Swagger UI is available at http://localhost:5280/swagger when running in Docker.

## How to Test

```bash
dotnet test apps/messaging-microservice/tests/MessagingService.Tests
```

Runs all 5 tests:
* 3 unit tests (Message.Create validation)
* 1 provider contract test (MessagePostedEvent fields)
* 1 integration test (POST + GET round trip)

## Tech Stack

* .NET 9 / ASP.NET Core Web API
* Ocelot API Gateway (routing, authentication, authorization)
* HotChocolate v15 (GraphQL presentation layer)
* RabbitMQ with EasyNetQ v8
* Polly v8 (retry, timeout, circuit breaker)
* HashiCorp Vault (secret management)
* Fluentd (sidecar log collection)
* Swashbuckle (Swagger) for API documentation
* xUnit + FluentAssertions for testing
* Docker + Docker Compose
