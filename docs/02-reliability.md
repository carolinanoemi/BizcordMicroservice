# Task 2: Reliability

## Design Decisions

### Failure Points

Der var minimum 5 steder hvor microservicen kunne fejle:

1. **RabbitMQ nede under publish** — Hvis RabbitMQ ikke kører når vi prøver at sende en event, crasher hele requesten
2. **Ingen timeout** — Hvis RabbitMQ hænger, venter app'en uendeligt
3. **Ingen retry** — Midlertidige netværksfejl dræber requesten med det samme
4. **In-memory data** — Alt data forsvinder ved genstart
5. **Ingen startup-validering** — Appen starter uden at tjekke om RabbitMQ faktisk er tilgængelig

Den fulde analyse ligger i `apps/messaging-microservice/FAILURE-POINTS.md`.

### Reliability Measures med Polly

Jeg har brugt **Polly** (et .NET resilience-bibliotek) til at wrapper al RabbitMQ-kommunikation med tre beskyttelseslag:

| Policy | Hvad den gør | Konfiguration |
|-|-|-|
| **Timeout** | Afbryder forsøget hvis det tager for lang tid | 5 sekunder per forsøg |
| **Retry** | Prøver igen ved midlertidige fejl | 3 forsøg med exponential backoff (1s, 2s, 4s) |
| **Circuit Breaker** | Stopper med at prøve hvis alt fejler | Åbner efter 5 fejl i 30s, holder pause i 30s |
| **Fallback** | Fanger alle exceptions | Logger fejlen, crasher ikke requesten |

Policy-rækkefølgen er: Retry -> Circuit Breaker -> Timeout. Det betyder at retry wrapper circuit breaker, som wrapper timeout. Så hvert retry-forsøg har sin egen timeout, og circuit breaker tæller fejl på tværs af alle forsøg.

**Decorator-mønsteret**: `ResilientMessageClient` wrapper den originale `RabbitMqMessageClient`. Resten af koden bruger bare `IMessageClient` og ved ikke, at der er resilience bag ved.

## Filer

| Fil | Beskrivelse |
|-|-|
| `apps/messaging-microservice/FAILURE-POINTS.md` | Analyse af 5 failure points |
| `MessagingService/Messaging/ResilientMessageClient.cs` | Polly wrapper med retry, timeout, circuit breaker |
| `MessagingService/Messaging/MessageClientExtensions.cs` | DI-registrering der sætter ResilientMessageClient som IMessageClient |

## Kør og verificer

Resilience-lagene kører automatisk. For at apprøve dem:

1. Start messaging-servicen **uden** RabbitMQ kørende
2. Send en besked via API'en
3. I loggen ser vil der vises retry-forsøg (1s, 2s, 4s delay) og til sidst circuit breaker der åbner
4. Requesten returnerer stadig et svar (fallback) i stedet for at crashe
