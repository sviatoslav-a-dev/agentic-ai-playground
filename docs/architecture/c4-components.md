---
level: components
status: current
date: 2026-12-08
---

# Components: ChatApi API

## Scope

The controllers, services and data-access components inside the ChatApi API process, grouped by project, and which component talks to the database and the chat model host. It leaves out DTOs, result records, entities and mapping rules, which the code shows, and the Gemini API, which replaces Ollama by configuration (see [c4-context.md](c4-context.md)).

## Diagram

```mermaid
flowchart TB
    developer["<b>Developer</b><br/>[Person]<br/>HTTP client"]

    subgraph api["ChatApi API [Container]"]
        subgraph web["ChatApi.Web"]
            authHandler["<b>MemberIdAuthenticationHandler</b><br/>[ASP.NET Core auth handler]<br/>X-Member-Id to member claim,<br/>chat only"]
            chatController["<b>ChatController</b><br/>[MVC controller]<br/>POST /chat/message"]
            sessionsController["<b>ClassSessionsController</b><br/>[MVC controller]<br/>GET /class-sessions"]
            bookingsController["<b>MemberBookingsController</b><br/>[MVC controller]<br/>GET, POST<br/>/members/{memberId}/bookings"]
        end
        subgraph bl["ChatApi.BusinessLogic"]
            chatService["<b>ChatService</b><br/>[IChatService]<br/>Builds the prompt,<br/>calls the model"]
            sessionService["<b>ClassSessionService</b><br/>[IClassSessionService]<br/>Searches bookable sessions"]
            bookingService["<b>BookingService</b><br/>[IBookingService]<br/>Lists bookings,<br/>applies booking rules"]
            memberService["<b>MemberService</b><br/>[IMemberService]<br/>Member exists"]
            chatClient["<b>Chat client pipeline</b><br/>[IChatClient]<br/>OpenAI-compatible client<br/>with logging"]
        end
        subgraph da["ChatApi.DataAccess"]
            initializer["<b>GymDatabaseInitializer</b><br/>[Startup extension]<br/>Migrates and seeds<br/>in Development"]
            sessionRepo["<b>ClassSessionRepository</b><br/>[IClassSessionRepository]<br/>Session with details,<br/>bookable sessions"]
            bookingRepo["<b>BookingRepository</b><br/>[IBookingRepository]<br/>Member bookings, live counts,<br/>guarded insert"]
            memberRepo["<b>MemberRepository</b><br/>[IMemberRepository]<br/>Member exists"]
            membershipRepo["<b>MembershipRepository</b><br/>[IMembershipRepository]<br/>Active membership on a date"]
            dbContext["<b>GymDbContext</b><br/>[EF Core DbContext]<br/>Entities, conventions,<br/>migrations"]
        end
    end

    gymDb[("<b>Gym database</b><br/>[SQLite]<br/>data/gym.db")]
    ollama["<b>Ollama</b><br/>[External System]<br/>Chat model host"]

    developer -- "X-Member-Id header<br/>[HTTP]" --> authHandler
    developer -- "[HTTP/JSON]" --> chatController
    developer -- "[HTTP/JSON]" --> sessionsController
    developer -- "[HTTP/JSON]" --> bookingsController
    authHandler -- "ExistsAsync" --> memberService
    chatController -- "SendMessageAsync" --> chatService
    sessionsController -- "SearchAsync" --> sessionService
    bookingsController -- "GetMemberBookingsAsync,<br/>BookClassAsync" --> bookingService
    chatService -- "GetResponseAsync" --> chatClient
    sessionService -- "SearchBookableAsync" --> sessionRepo
    bookingService -- "GetByIdWithDetailsAsync" --> sessionRepo
    bookingService -- "GetForMemberAsync, HasLiveBookingAsync,<br/>CountLiveAsync, TryAddAsync" --> bookingRepo
    bookingService -- "ExistsAsync" --> memberRepo
    bookingService -- "HasActiveAsync" --> membershipRepo
    memberService -- "ExistsAsync" --> memberRepo
    sessionRepo -- "LINQ queries" --> dbContext
    bookingRepo -- "LINQ queries, inserts" --> dbContext
    memberRepo -- "LINQ queries" --> dbContext
    membershipRepo -- "LINQ queries" --> dbContext
    initializer -- "Migrate and seed" --> dbContext
    dbContext -- "SQL<br/>[SQLite]" --> gymDb
    chatClient -- "Chat completion<br/>[HTTP, OpenAI-compatible]" --> ollama

    classDef person fill:#08427b,stroke:#052e56,color:#fff
    classDef system fill:#1168bd,stroke:#0b4884,color:#fff
    classDef container fill:#438dd5,stroke:#2e6295,color:#fff
    classDef component fill:#85bbf0,stroke:#5d82a8,color:#000
    classDef external fill:#999999,stroke:#6b6b6b,color:#fff
    class developer person
    class authHandler,chatController,sessionsController,bookingsController,chatService,sessionService,bookingService,memberService,chatClient,sessionRepo,bookingRepo,memberRepo,membershipRepo,dbContext,initializer component
    class gymDb container
    class ollama external
    style api fill:none,stroke:#0b4884,stroke-width:2px,stroke-dasharray:6 4
    style web fill:none,stroke:#5d82a8,stroke-dasharray:3 3
    style bl fill:none,stroke:#5d82a8,stroke-dasharray:3 3
    style da fill:none,stroke:#5d82a8,stroke-dasharray:3 3
```

## Elements

| Element | Type | Responsibility | Code or doc |
|---------|------|----------------|-------------|
| MemberIdAuthenticationHandler | component | The `X-Member-Id` authentication scheme, required only by `POST /chat/message` and never the default. Accepts one well-formed id of an existing member and issues a user with a `NameIdentifier` claim; every failure gets the same 401 `ProblemDetails` before model binding. A stand-in that proves nothing. | [Authentication/](../../src/ChatApi/ChatApi.Web/Authentication), [ADR-0007](../adr/0007-identify-the-chat-caller-through-an-x-member-id-authentication-scheme.md) |
| ChatController | component | Takes the caller from the authenticated user's claim (never the raw header) into a `ChatRequestContext`, validates the request, maps the history to `ChatTurn`s, maps the reply with its `blocks` and `proposedAction`, and maps the `ModelUnavailable` outcome to 503. | [ChatController.cs](../../src/ChatApi/ChatApi.Web/Controllers/ChatController.cs) |
| ClassSessionsController | component | Maps the query to search criteria and the results to response DTOs. | [ClassSessionsController.cs](../../src/ChatApi/ChatApi.Web/Controllers/ClassSessionsController.cs) |
| MemberBookingsController | component | Lists a member's bookings and creates a booking; maps `BookingOutcome` to 201, 404, 409 or 422. | [MemberBookingsController.cs](../../src/ChatApi/ChatApi.Web/Controllers/MemberBookingsController.cs) |
| ChatService | component | Sends a fixed system prompt, the client's history and the new message to the model; returns a `ChatResult` whose reply carries `blocks` and a proposed action (always empty and `null` for now). Never puts the `ChatRequestContext` into the messages. Depends only on `IChatClient`. | [Chat/ChatService.cs](../../src/ChatApi/ChatApi.BusinessLogic/Chat/ChatService.cs), [ADR-0005](../adr/0005-call-a-local-ollama-model-through-microsoft-extensions-ai.md), [ADR-0008](../adr/0008-return-chat-data-blocks-and-proposed-actions-beside-a-short-text-reply.md) |
| ClassSessionService | component | Finds sessions that are not cancelled, in a time window and optionally for one class, with their free places. | [ClassSessions/ClassSessionService.cs](../../src/ChatApi/ChatApi.BusinessLogic/ClassSessions/ClassSessionService.cs), [ADR-0003](../adr/0003-expose-member-bookings-and-class-session-search-through-business-logic-services.md) |
| BookingService | component | Lists a member's bookings with filters, and books a session after checking the booking rules in order. | [Bookings/BookingService.cs](../../src/ChatApi/ChatApi.BusinessLogic/Bookings/BookingService.cs), [ADR-0003](../adr/0003-expose-member-bookings-and-class-session-search-through-business-logic-services.md) |
| MemberService | component | Answers whether a member exists, for the authentication handler. | [Members/MemberService.cs](../../src/ChatApi/ChatApi.BusinessLogic/Members/MemberService.cs) |
| Chat client pipeline | component | Singleton `IChatClient`: an `OpenAIClient` for the configured endpoint and model, wrapped with `UseLogging()`. The only place for provider types and for middleware such as `UseFunctionInvocation()`. | [BusinessLogicServiceCollectionExtensions.cs](../../src/ChatApi/ChatApi.BusinessLogic/BusinessLogicServiceCollectionExtensions.cs) |
| ClassSessionRepository | component | Loads one session with its class and trainer (tracked), and searches bookable sessions with only their live bookings loaded (no-tracking). | [Repositories/ClassSessionRepository.cs](../../src/ChatApi/ChatApi.DataAccess/Repositories/ClassSessionRepository.cs), [ADR-0006](../adr/0006-reach-data-through-dataaccess-repositories-and-name-layer-registration-configure.md) |
| BookingRepository | component | Lists a member's bookings with filters, checks and counts live bookings, and inserts a booking. It turns a double-booking failure of the unique index into `AddBookingOutcome.DuplicateLiveBooking`. | [Repositories/BookingRepository.cs](../../src/ChatApi/ChatApi.DataAccess/Repositories/BookingRepository.cs), [ADR-0006](../adr/0006-reach-data-through-dataaccess-repositories-and-name-layer-registration-configure.md) |
| MemberRepository | component | Answers whether a member exists. | [Repositories/MemberRepository.cs](../../src/ChatApi/ChatApi.DataAccess/Repositories/MemberRepository.cs) |
| MembershipRepository | component | Answers whether a member has an active membership on a date. | [Repositories/MembershipRepository.cs](../../src/ChatApi/ChatApi.DataAccess/Repositories/MembershipRepository.cs) |
| GymDbContext | component | Scoped EF Core context with the gym entities, one configuration per entity, the model-wide conventions and the committed migrations. | [GymDbContext.cs](../../src/ChatApi/ChatApi.DataAccess/GymDbContext.cs), [ADR-0001](../adr/0001-use-sqlite-with-ef-core-for-gym-erp-sample-db.md) |
| GymDatabaseInitializer | component | Called from `Program.cs` in Development only: creates the `data/` folder, applies migrations, and lets `GymDataSeeder` insert `GymSeedData` into an empty database. | [Seeding/](../../src/ChatApi/ChatApi.DataAccess/Seeding) |
| Gym database | container (data store) | See [c4-containers.md](c4-containers.md). | |
| Ollama | external system | See [c4-context.md](c4-context.md). | |

## Relationships

| From | To | What flows | Protocol |
|------|----|-----------|----------|
| Developer | Controllers | Request DTOs; response DTOs or `ProblemDetails` | HTTP/JSON |
| Developer | MemberIdAuthenticationHandler | `X-Member-Id` header on `POST /chat/message`; 401 `ProblemDetails` on failure | HTTP |
| MemberIdAuthenticationHandler | MemberService | Member id; whether the member exists | in-process call |
| ChatController | ChatService | `ChatRequestContext`, message and `ChatTurn` history; `ChatResult` | in-process call |
| ClassSessionsController | ClassSessionService | `ClassSessionSearchCriteria`; `ClassSessionSummary` list | in-process call |
| MemberBookingsController | BookingService | Member id, filter or session id; `MemberBookingsResult` or `BookClassResult` | in-process call |
| ChatService | Chat client pipeline | `ChatMessage` list; `ChatResponse` | in-process call (Microsoft.Extensions.AI) |
| ClassSessionService | ClassSessionRepository | Search bounds and class id; `ClassSession` entities | in-process call |
| MemberService | MemberRepository | Member id; boolean | in-process call |
| BookingService | Repositories | Member and session ids, filters, new `Booking` entities; entities, booleans, counts and `AddBookingResult` | in-process call |
| Repositories | GymDbContext | LINQ queries and inserts | EF Core |
| GymDatabaseInitializer | GymDbContext | Migrations and seed data | EF Core |
| GymDbContext | Gym database | SQL | SQLite |
| Chat client pipeline | Ollama | Chat-completion request and reply | HTTP/JSON (OpenAI-compatible) |

## Notes

* **Composition.** `ConfigureServices` in [Program.cs](../../src/ChatApi/ChatApi.Web/Program.cs) is the only composition root. It calls `ConfigureDataAccess` (registers `GymDbContext`, the four repositories and `GymDataSeeder`), binds and validates `ChatModelOptions`, calls `ConfigureBusinessLogic` (registers the four scoped services and the chat client), builds the Mapster `TypeAdapterConfig`, and registers the `X-Member-Id` authentication scheme and authorization ([ADR-0006](../adr/0006-reach-data-through-dataaccess-repositories-and-name-layer-registration-configure.md), [ADR-0007](../adr/0007-identify-the-chat-caller-through-an-x-member-id-authentication-scheme.md)).
* **Mapping.** All three controllers, `BookingService` and `ClassSessionService` use an injected `IMapper` (scoped `ServiceMapper` over one singleton `TypeAdapterConfig`). The rules are in [BusinessLogicMappingRegister](../../src/ChatApi/ChatApi.BusinessLogic/Mapping/BusinessLogicMappingRegister.cs) and [WebMappingRegister](../../src/ChatApi/ChatApi.Web/Mapping/WebMappingRegister.cs). It is left out of the diagram to keep it readable ([ADR-0004](../adr/0004-use-mapster-for-object-mapping-between-layers.md)).
* **Lifetimes.** `GymDbContext`, the repositories and the services that use them are scoped; the chat client is a singleton. A singleton must never depend on `GymDbContext` or a repository. The repositories of a request share one `GymDbContext`, so a save through one saves every pending change in the scope.
* **Reference rule.** Web also references DataAccess, but only so that `Program.cs` can call `ConfigureDataAccess` and `InitializeGymDatabaseAsync`. No controller depends on `GymDbContext` ([ADR-0002](../adr/0002-split-chatapi-into-web-business-logic-and-data-access-projects.md)), and BusinessLogic reaches data only through the repository interfaces, never `GymDbContext` or EF Core ([ADR-0006](../adr/0006-reach-data-through-dataaccess-repositories-and-name-layer-registration-configure.md)).
* **Planned, not built.** Exposing `ClassSessionService` and `BookingService` to the model as tools through `UseFunctionInvocation()` on the chat client pipeline, so that `ChatService` can act on the gym data. This needs its own ADR.
