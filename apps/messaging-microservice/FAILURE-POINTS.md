# Failure Points - Messaging Microservice

## 1. RabbitMQ kan gå ned under publish

I `MessageService.CreateAsync()`, `UpdateAsync()` og `DeleteAsync()` gemmes beskeden først i databasen og publisher derefter et event til RabbitMQ. Hvis RabbitMQ er nede, fejler `PublishAsync()`, men selve beskeden er allerede gemt. Det betyder at andre services (fx Notification Service) aldrig får besked om at beskeden blev oprettet, redigeret eller slettet.

## 2. Ingen timeout på RabbitMQ-forbindelsen

I `Program.cs` bliver RabbitMQ-forbindelsen oprettet med `AddMessageClient($"host={rabbitHost}")` uden nogen timeout. Hvis RabbitMQ-serveren er langsom eller uresponsiv, kan forbindelsen hænge og blokere indkommende HTTP requests.

## 3. Ingen retry-logik på publish

Hvis `PublishAsync()` fejler (fx pga. netværksproblemer), prøver vi ikke igen. Eventet er tabt for altid, og andre services bliver aldrig informeret.

## 4. In-memory database mister alt data ved genstart

`InMemoryMessageRepository` er registreret som `Singleton` i `Program.cs`. Alle beskeder ligger kun i hukommelsen og forsvinder når servicen genstartes eller crasher. I et rigtigt system ville man bruge en database som PostgreSQL.

## 5. Ingen validering af at RabbitMQ er klar ved opstart

Servicen starter og begynder at acceptere HTTP requests, selvom RabbitMQ ikke er tilgængelig endnu. De første requests der prøver at publishe events vil fejle med en exception.
