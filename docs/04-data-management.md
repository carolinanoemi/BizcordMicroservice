# Task 4: Data Management (Saga Pattern)

## Design Decisions

### Scenario: Bruger bliver banned midt i en samtale

Når en bruger bliver banned, skal flere ting ske på tværs af services:

1. **Messaging Service**: Skjul brugerens beskeder og post system-beskeder i de berørte kanaler
2. **User Service**: Invalider brugerens aktive sessions (log dem ud)
3. **VOIP Service**: Afbryd igangværende opkald

Hvis et af disse trin fejler, skal de foregående trin rulles tilbage (compensating transactions).

### Orchestration vs. Choreography

Valget faldt på **orchestration** (en central koordinator) i stedet for choreography (services lytter på hinandens events):

| | Orchestration | Choreography |
|-|-|-|
| **Kontrol** | En central orchestrator styrer flowet | Hver service reagerer selv |
| **Overblik** | Nemt at se hele flowet ét sted | Flowet er spredt over mange services |
| **Fejlhåndtering** | Orchestratoren håndterer kompensation | Hver service skal selv vide hvad den skal kompensere |
| **Kobling** | Orchestratoren kender alle services | Services kender kun events |

For dette ban-flow er orchestration bedre fordi:
- Trinene SKAL ske i rækkefølge (kan ikke afbryde opkald før vi ved hvilke kanaler der er berørt)
- Kompensation skal ske i omvendt rækkefølge
- Vi har brug for at tracke state (hvilke trin er gennemført)

### Saga State

`BanSagaState` holder styr på:
- Hvilket trin man er nået til
- Hvilke besked-ID'er der er blevet skjult (til rollback)
- Hvilke system-beskeder der er blevet postet (til rollback)
- Hvilke kanaler der er berørt

Alle saga-beskeder har et `SagaId` (correlation ID), så man kan matche svar med den rigtige saga-instans.

### Compensating Transactions

Hvis et trin fejler, kompenseres der i omvendt rækkefølge:

| Trin | Handling | Kompensation |
|-|-|-|
| 3 | Afbryd VOIP-opkald | Genopret VOIP-sessions |
| 2 | Invalider user sessions | Genopret brugerens adgang |
| 1 | Skjul beskeder + post system-beskeder | Vis beskeder igen + slet system-beskeder |

Hvert kompensationstrin har sin egen try/catch, så en fejl i kompensation af trin 3 ikke forhindrer kompensation af trin 2 og 1.

## Filer

| Fil | Beskrivelse |
|-|-|
| `packages/Shared.Contracts/Events/BanSagaMessages.cs` | Alle saga commands og events med SagaId |
| `MessagingService/Sagas/BanSagaOrchestrator.cs` | Central koordinator der styrer hele ban-flowet |
| `MessagingService/Sagas/BanSagaState.cs` | State-tracking for igangværende sagas |
| `MessagingService/Sagas/ISagaStateRepository.cs` | Interface til saga state storage |
| `MessagingService/Sagas/InMemorySagaStateRepository.cs` | In-memory implementering af state storage |
| `MessagingService/Sagas/UserBannedSaga.cs` | Design-dokumentation for saga-flowet |

## Kør og verificer

Saga-flowet starter når en `InitiateBanUser` command modtages via RabbitMQ:

1. Start RabbitMQ og messaging-servicen via Docker Compose
2. Publicer en `InitiateBanUser` command til RabbitMQ med et bruger-ID
3. Orchestratoren kører trin 1 (skjul beskeder) lokalt
4. Orchestratoren sender commands til User Service og VOIP Service via RabbitMQ
5. Ved succes: alle trin gennemført, saga state er "completed"
6. Ved fejl: kompensation kører i omvendt rækkefølge
