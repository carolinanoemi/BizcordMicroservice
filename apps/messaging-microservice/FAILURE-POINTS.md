# Failure Points - Messaging Microservice

## 1. RabbitMQ kan gaa ned under publish

I `MessageService.CreateAsync()`, `UpdateAsync()` og `DeleteAsync()` gemmer jeg foerst beskeden i databasen og publisher derefter et event til RabbitMQ. Hvis RabbitMQ er nede, fejler `PublishAsync()` - men beskeden er allerede gemt. Det betyder at andre services (fx Notification Service) aldrig faar besked om at beskeden blev oprettet, redigeret eller slettet.

## 2. Ingen timeout paa RabbitMQ-forbindelsen

I `Program.cs` opretter jeg RabbitMQ-forbindelsen med `AddMessageClient($"host={rabbitHost}")` uden nogen timeout. Hvis RabbitMQ-serveren er langsom eller uresponsiv, kan forbindelsen haenge og blokere indkommende HTTP requests.

## 3. Ingen retry-logik paa publish

Hvis `PublishAsync()` fejler (fx pga. netvaerksproblemer), proever jeg ikke igen. Eventet er tabt for altid, og andre services bliver aldrig informeret.

## 4. In-memory database mister alt data ved genstart

`InMemoryMessageRepository` er registreret som `Singleton` i `Program.cs`. Alle beskeder ligger kun i hukommelsen og forsvinder naar servicen genstartes eller crasher. I et rigtigt system ville jeg bruge en database som PostgreSQL.

## 5. Ingen validering af at RabbitMQ er klar ved opstart

Servicen starter og begynder at acceptere HTTP requests, selvom RabbitMQ ikke er tilgaengelig endnu. De foerste requests der proever at publishe events vil fejle med en exception.
