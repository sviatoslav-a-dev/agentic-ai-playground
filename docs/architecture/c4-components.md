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
            chatService["<b>ChatService</b><br/>[IChatService]<br/>Builds the prompt, calls the model,<br/>builds the reply from tool outputs"]
            chatToolSet["<b>ChatToolSet</b><br/>[IChatToolSet]<br/>Builds the request's run<br/>from every chat tool"]
            listMyBookingsTool["<b>ListMyBookingsTool</b><br/>[IChatTool]<br/>list_my_bookings,<br/>bound to the caller"]
            findClassesTool["<b>FindClassesTool</b><br/>[IChatTool]<br/>find_classes,<br/>bound to the caller"]
            proposeBookingTool["<b>ProposeBookingTool</b><br/>[IChatTool]<br/>propose_booking,<br/>bound to the caller"]
            confirmBookingTool["<b>ConfirmPendingBookingTool</b><br/>[IChatTool]<br/>confirm_pending_booking,<br/>reads the last assistant turn"]
            sessionService["<b>ClassSessionService</b><br/>[IClassSessionService]<br/>Searches bookable sessions,<br/>finds a class by name,<br/>sessions for a member"]
            bookingService["<b>BookingService</b><br/>[IBookingService]<br/>Lists bookings, checks<br/>and applies booking rules"]
            memberService["<b>MemberService</b><br/>[IMemberService]<br/>Member exists"]
            chatClient["<b>Chat client pipeline</b><br/>[IChatClient]<br/>OpenAI-compatible client with<br/>function invocation, reasoning off,<br/>logging"]
        end
        subgraph da["ChatApi.DataAccess"]
            initializer["<b>GymDatabaseInitializer</b><br/>[Startup extension]<br/>Migrates and seeds<br/>in Development"]
            sessionRepo["<b>ClassSessionRepository</b><br/>[IClassSessionRepository]<br/>Session with details,<br/>bookable sessions"]
            bookingRepo["<b>BookingRepository</b><br/>[IBookingRepository]<br/>Member bookings, live counts,<br/>guarded insert"]
            gymClassRepo["<b>GymClassRepository</b><br/>[IGymClassRepository]<br/>All classes"]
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
    chatService -- "CreateRun" --> chatToolSet
    chatToolSet -- "CreateFunction" --> listMyBookingsTool
    chatClient -- "Invokes the tools<br/>of one batch" --> listMyBookingsTool
    listMyBookingsTool -- "GetMemberBookingsAsync" --> bookingService
    chatToolSet -- "CreateFunction" --> findClassesTool
    chatClient -- "Invokes the tools<br/>of one batch" --> findClassesTool
    findClassesTool -- "FindClassByNameAsync,<br/>FindForMemberAsync" --> sessionService
    chatToolSet -- "CreateFunction" --> proposeBookingTool
    chatClient -- "Invokes the tools<br/>of one batch" --> proposeBookingTool
    proposeBookingTool -- "FindClassByNameAsync,<br/>FindForMemberAsync" --> sessionService
    proposeBookingTool -- "CheckBookingAsync" --> bookingService
    chatToolSet -- "CreateFunction" --> confirmBookingTool
    chatClient -- "Invokes the tools<br/>of one batch" --> confirmBookingTool
    confirmBookingTool -- "FindClassByNameAsync,<br/>FindForMemberAsync" --> sessionService
    confirmBookingTool -- "BookClassAsync" --> bookingService
    sessionService -- "SearchBookableAsync" --> sessionRepo
    sessionService -- "GetAllAsync" --> gymClassRepo
    bookingService -- "GetByIdWithDetailsAsync" --> sessionRepo
    bookingService -- "GetForMemberAsync, HasLiveBookingAsync,<br/>CountLiveAsync, TryAddAsync" --> bookingRepo
    bookingService -- "ExistsAsync" --> memberRepo
    bookingService -- "HasActiveAsync" --> membershipRepo
    memberService -- "ExistsAsync" --> memberRepo
    sessionRepo -- "LINQ queries" --> dbContext
    bookingRepo -- "LINQ queries, inserts" --> dbContext
    gymClassRepo -- "LINQ queries" --> dbContext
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
    class authHandler,chatController,sessionsController,bookingsController,chatService,chatToolSet,listMyBookingsTool,findClassesTool,proposeBookingTool,confirmBookingTool,sessionService,bookingService,memberService,chatClient,sessionRepo,bookingRepo,gymClassRepo,memberRepo,membershipRepo,dbContext,initializer component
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
| ChatController | component | Takes the caller from the authenticated user's claim (never the raw header) into a `ChatRequestContext`, validates the request, maps the history to `ChatTurn`s, maps the reply with its `blocks` and `proposedAction`, and maps the `ModelUnavailable` and `ToolFailed` outcomes to 503. | [ChatController.cs](../../src/ChatApi/ChatApi.Web/Controllers/ChatController.cs) |
| ClassSessionsController | component | Maps the query to search criteria and the results to response DTOs. | [ClassSessionsController.cs](../../src/ChatApi/ChatApi.Web/Controllers/ClassSessionsController.cs) |
| MemberBookingsController | component | Lists a member's bookings and creates a booking; maps `BookingOutcome` to 201, 404, 409 or 422. | [MemberBookingsController.cs](../../src/ChatApi/ChatApi.Web/Controllers/MemberBookingsController.cs) |
| ChatService | component | Creates the request's tool run with the client's history, then sends a fixed system prompt, the client's history and the new message to the model once, with the run's tools. When tools ran, the reply holds their non-null blocks and their sentences in call order and drops the model's text; otherwise it holds the model's text and no blocks. The proposed action comes from a `propose_booking` output; when two or more proposals stand in one response, they are replaced by one "one class at a time" question and the action is `null`. A tool failure or an unknown tool returns `ToolFailed`, any other failure of the call `ModelUnavailable`. Never puts the `ChatRequestContext` into the messages. Depends on `IChatClient` and `IChatToolSet`. | [Chat/ChatService.cs](../../src/ChatApi/ChatApi.BusinessLogic/Chat/ChatService.cs), [ADR-0005](../adr/0005-call-a-local-ollama-model-through-microsoft-extensions-ai.md), [ADR-0008](../adr/0008-return-chat-data-blocks-and-proposed-actions-beside-a-short-text-reply.md), [ADR-0009](../adr/0009-run-chat-tools-through-function-invocation-middleware-that-stops-after-one-batch.md) |
| ChatToolSet | component | Scoped. Builds the chat tools for one request as a `ChatToolRun` by asking every registered `IChatTool` for its function, bound to the caller's `ChatRequestContext`. The run also carries the request's client-sent history, kept apart from the context, for `confirm_pending_booking`. Holds no tool logic. | [Chat/ChatToolSet.cs](../../src/ChatApi/ChatApi.BusinessLogic/Chat/ChatToolSet.cs), [ADR-0009](../adr/0009-run-chat-tools-through-function-invocation-middleware-that-stops-after-one-batch.md) |
| ListMyBookingsTool | component | Scoped `IChatTool`, one class per tool under `Chat/ChatTools/`. Owns `list_my_bookings` (optional `scope`: upcoming, past or all): its schema, the scope rules, reading the caller's non-cancelled bookings through `IBookingService`, and the `MemberBookings` block and sentence it adds to the run. No schema or argument has the member id; a failure becomes a `ChatToolException`. | [Chat/ChatTools/ListMyBookingsTool.cs](../../src/ChatApi/ChatApi.BusinessLogic/Chat/ChatTools/ListMyBookingsTool.cs), [ADR-0009](../adr/0009-run-chat-tools-through-function-invocation-middleware-that-stops-after-one-batch.md) |
| FindClassesTool | component | Scoped `IChatTool`. Owns `find_classes` (optional `class_name`, `from_day`, `to_day`): its schema, the lenient day parsing and range rules, the unknown-class and reversed-range short cuts, reading the sessions through `IClassSessionService`, and the `ClassSessions` block and sentence it adds to the run. No schema or argument has the member id; a failure becomes a `ChatToolException`. | [Chat/ChatTools/FindClassesTool.cs](../../src/ChatApi/ChatApi.BusinessLogic/Chat/ChatTools/FindClassesTool.cs), [ADR-0009](../adr/0009-run-chat-tools-through-function-invocation-middleware-that-stops-after-one-batch.md) |
| ProposeBookingTool | component | Scoped `IChatTool`. Owns `propose_booking` (required `class_name` and `day`, optional `time`): its schema, the day words and time reading, finding the one candidate session through `IClassSessionService`, checking the booking rules through `IBookingService.CheckBookingAsync`, and the proposal sentence and `BookClass` proposed action it adds to the run. Books nothing. No schema or argument has the member id; a failure becomes a `ChatToolException`. | [Chat/ChatTools/ProposeBookingTool.cs](../../src/ChatApi/ChatApi.BusinessLogic/Chat/ChatTools/ProposeBookingTool.cs), [Chat/Models/BookingProposal.cs](../../src/ChatApi/ChatApi.BusinessLogic/Chat/Models/BookingProposal.cs), [ADR-0011](../adr/0011-confirm-a-chat-booking-by-reading-the-proposal-back-from-the-last-assistant-turn.md) |
| ConfirmPendingBookingTool | component | Scoped `IChatTool`. Owns `confirm_pending_booking` (no arguments): reads the proposal back from the last `Assistant` history item through `BookingProposal`, finds its session again through `IClassSessionService`, books it for the caller through `IBookingService.BookClassAsync`, and adds the sentence and a `MemberBookings` block with the new booking to the run. A failure becomes a `ChatToolException`. | [Chat/ChatTools/ConfirmPendingBookingTool.cs](../../src/ChatApi/ChatApi.BusinessLogic/Chat/ChatTools/ConfirmPendingBookingTool.cs), [ADR-0011](../adr/0011-confirm-a-chat-booking-by-reading-the-proposal-back-from-the-last-assistant-turn.md) |
| ClassSessionService | component | Finds sessions that are not cancelled, in a time window and optionally for one class, with their free places. Also finds a class by its exact name, ignoring case, and lists sessions for a member with whether that member holds a live booking for each. | [ClassSessions/ClassSessionService.cs](../../src/ChatApi/ChatApi.BusinessLogic/ClassSessions/ClassSessionService.cs), [ADR-0003](../adr/0003-expose-member-bookings-and-class-session-search-through-business-logic-services.md) |
| BookingService | component | Lists a member's bookings with filters, checks the booking rules in order without booking (`CheckBookingAsync`, for the chat proposal), and books a session after checking them. Both use one private check, so the rules live in one place; a failed rule is reported as a `BookingFailure` beside the `BookingOutcome`. | [Bookings/BookingService.cs](../../src/ChatApi/ChatApi.BusinessLogic/Bookings/BookingService.cs), [ADR-0003](../adr/0003-expose-member-bookings-and-class-session-search-through-business-logic-services.md) |
| MemberService | component | Answers whether a member exists, for the authentication handler. | [Members/MemberService.cs](../../src/ChatApi/ChatApi.BusinessLogic/Members/MemberService.cs) |
| Chat client pipeline | component | Singleton `IChatClient`: an `OpenAIClient` for the configured endpoint and model, wrapped, outermost first, with function invocation, a reasoning-off default and `UseLogging()`. Its invoker runs the calls of one model response one after another and stops after the last one, so each message makes one model call. It rethrows the first tool failure as a `ChatToolException`, never sending it to the model, and stops on an unknown tool. The only place for provider types and middleware. | [BusinessLogicServiceCollectionExtensions.cs](../../src/ChatApi/ChatApi.BusinessLogic/BusinessLogicServiceCollectionExtensions.cs) |
| ClassSessionRepository | component | Loads one session with its class and trainer (tracked), and searches bookable sessions with only their live bookings loaded (no-tracking). | [Repositories/ClassSessionRepository.cs](../../src/ChatApi/ChatApi.DataAccess/Repositories/ClassSessionRepository.cs), [ADR-0006](../adr/0006-reach-data-through-dataaccess-repositories-and-name-layer-registration-configure.md) |
| BookingRepository | component | Lists a member's bookings with filters, checks and counts live bookings, and inserts a booking. It turns a double-booking failure of the unique index into `AddBookingOutcome.DuplicateLiveBooking`. | [Repositories/BookingRepository.cs](../../src/ChatApi/ChatApi.DataAccess/Repositories/BookingRepository.cs), [ADR-0006](../adr/0006-reach-data-through-dataaccess-repositories-and-name-layer-registration-configure.md) |
| GymClassRepository | component | Returns every class (no-tracking, no navigations); adds nothing to `IRepository<T>`. | [Repositories/GymClassRepository.cs](../../src/ChatApi/ChatApi.DataAccess/Repositories/GymClassRepository.cs), [ADR-0006](../adr/0006-reach-data-through-dataaccess-repositories-and-name-layer-registration-configure.md) |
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
| ChatService | Chat client pipeline | `ChatMessage` list and `ChatOptions` with the run's tools; `ChatResponse` | in-process call (Microsoft.Extensions.AI) |
| ChatService | ChatToolSet | `ChatRequestContext` and the `ChatTurn` history; a `ChatToolRun` with the tools and, after the call, their outputs | in-process call |
| Chat client pipeline | ListMyBookingsTool | The model's tool calls with their arguments (`scope`); the sentence, which is not sent to the model | in-process call (`AIFunction`) |
| ChatToolSet | ListMyBookingsTool | `ChatRequestContext` and the run; the tool's `AIFunction` | in-process call |
| ListMyBookingsTool | BookingService | Member id from the context and a `MemberBookingsFilter`; `MemberBookingsResult` | in-process call |
| Chat client pipeline | FindClassesTool | The model's tool calls with their arguments (`class_name`, `from_day`, `to_day`); the sentence, which is not sent to the model | in-process call (`AIFunction`) |
| ChatToolSet | FindClassesTool | `ChatRequestContext` and the run; the tool's `AIFunction` | in-process call |
| FindClassesTool | ClassSessionService | A class name; `GymClassSummary` or null. Member id from the context and `ClassSessionSearchCriteria`; `MemberClassSession` list | in-process call |
| Chat client pipeline | ProposeBookingTool, ConfirmPendingBookingTool | The model's tool calls with their arguments (`class_name`, `day`, `time`; none for the confirmation); the sentence, which is not sent to the model | in-process call (`AIFunction`) |
| ChatToolSet | ProposeBookingTool, ConfirmPendingBookingTool | `ChatRequestContext` and the run; the tool's `AIFunction` | in-process call |
| ProposeBookingTool, ConfirmPendingBookingTool | ClassSessionService | A class name; `GymClassSummary` or null. Member id from the context and `ClassSessionSearchCriteria`; `MemberClassSession` list | in-process call |
| ProposeBookingTool | BookingService | Member id from the context and a session id; `BookingCheckResult` | in-process call |
| ConfirmPendingBookingTool | BookingService | Member id from the context and a session id; `BookClassResult` | in-process call |
| ClassSessionService | ClassSessionRepository | Search bounds and class id; `ClassSession` entities | in-process call |
| ClassSessionService | GymClassRepository | `GymClass` entities | in-process call |
| MemberService | MemberRepository | Member id; boolean | in-process call |
| BookingService | Repositories | Member and session ids, filters, new `Booking` entities; entities, booleans, counts and `AddBookingResult` | in-process call |
| Repositories | GymDbContext | LINQ queries and inserts | EF Core |
| GymDatabaseInitializer | GymDbContext | Migrations and seed data | EF Core |
| GymDbContext | Gym database | SQL | SQLite |
| Chat client pipeline | Ollama | Chat-completion request and reply | HTTP/JSON (OpenAI-compatible) |

## Notes

* **Composition.** `ConfigureServices` in [Program.cs](../../src/ChatApi/ChatApi.Web/Program.cs) is the only composition root. It calls `ConfigureDataAccess` (registers `GymDbContext`, the five repositories and `GymDataSeeder`), binds and validates `ChatModelOptions`, calls `ConfigureBusinessLogic` (registers the five scoped services, the scoped chat tools and the chat client), builds the Mapster `TypeAdapterConfig`, and registers the `X-Member-Id` authentication scheme and authorization ([ADR-0006](../adr/0006-reach-data-through-dataaccess-repositories-and-name-layer-registration-configure.md), [ADR-0007](../adr/0007-identify-the-chat-caller-through-an-x-member-id-authentication-scheme.md)).
* **Mapping.** All three controllers, `BookingService`, `ClassSessionService`, `ListMyBookingsTool`, `FindClassesTool`, `ProposeBookingTool` and `ConfirmPendingBookingTool` use an injected `IMapper` (scoped `ServiceMapper` over one singleton `TypeAdapterConfig`). The rules are in [BusinessLogicMappingRegister](../../src/ChatApi/ChatApi.BusinessLogic/Mapping/BusinessLogicMappingRegister.cs) and [WebMappingRegister](../../src/ChatApi/ChatApi.Web/Mapping/WebMappingRegister.cs). It is left out of the diagram to keep it readable ([ADR-0004](../adr/0004-use-mapster-for-object-mapping-between-layers.md)).
* **Lifetimes.** `GymDbContext`, the repositories and the services that use them are scoped; the chat client is a singleton. A singleton must never depend on `GymDbContext` or a repository. The repositories of a request share one `GymDbContext`, so a save through one saves every pending change in the scope.
* **Reference rule.** Web also references DataAccess, but only so that `Program.cs` can call `ConfigureDataAccess` and `InitializeGymDatabaseAsync`. No controller depends on `GymDbContext` ([ADR-0002](../adr/0002-split-chatapi-into-web-business-logic-and-data-access-projects.md)), and BusinessLogic reaches data only through the repository interfaces, never `GymDbContext` or EF Core ([ADR-0006](../adr/0006-reach-data-through-dataaccess-repositories-and-name-layer-registration-configure.md)).