# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Project

A playground for building a .NET Web API that connects to an AI chatbot and performs actions. It is at an early stage: the chat endpoint sends the conversation to a chat model (local Ollama by default) and returns its reply, but the model cannot call tools or perform gym actions yet.

## Commands

Run from the repo root (solution file is `src/ChatApi/ChatApi.slnx`, the new XML solution format; it needs a recent .NET SDK, and all projects target `net10.0`). `dotnet-tools.json` stays at the repo root.

```bash
dotnet build src/ChatApi/ChatApi.slnx
dotnet run --project src/ChatApi/ChatApi.Web   # http://localhost:5080 (launchSettings "http" profile, Development env)

dotnet tool restore                            # installs dotnet-ef from dotnet-tools.json
dotnet ef migrations add <Name> --project src/ChatApi/ChatApi.DataAccess --startup-project src/ChatApi/ChatApi.Web --output-dir Migrations
dotnet ef migrations has-pending-model-changes --project src/ChatApi/ChatApi.DataAccess --startup-project src/ChatApi/ChatApi.Web
```

- Chat model (ADR 0005): install [Ollama](https://ollama.com) once per machine and run `ollama pull qwen3:8b` (about 5 GB). Ollama serves an OpenAI-compatible API at `http://localhost:11434/v1`, which `ChatModel` in `appsettings.json` points to. The first request after Ollama starts is slow while the model loads. If the host is not running, `POST /chat/message` returns 503 after the OpenAI client's retries (about 15 s).
- To switch to another OpenAI-compatible host such as the Gemini API free tier, override the settings with user secrets (never put the key in `appsettings.json`):
  ```bash
  dotnet user-secrets set ChatModel:Endpoint https://generativelanguage.googleapis.com/v1beta/openai/ --project src/ChatApi/ChatApi.Web
  dotnet user-secrets set ChatModel:Model <current free-tier model> --project src/ChatApi/ChatApi.Web
  dotnet user-secrets set ChatModel:ApiKey <key> --project src/ChatApi/ChatApi.Web
  ```
- Gym database: SQLite file at `<repo root>/data/gym.db` (gitignored). In Development, startup applies migrations and seeds an empty database. To reset the sample data, stop the app, delete `data/gym.db*` and start it again.
- Manual requests: [ChatApi_post_chat_message.http](src/ChatApi/ChatApi.Web/ChatApi_post_chat_message.http) (`POST /chat/message` with `{ "message": "...", "history": [...] }`: a single message, several turns, and the 400 cases) and [ChatApi_member_bookings.http](src/ChatApi/ChatApi.Web/ChatApi_member_bookings.http) (ADR 0003 bookings and session search, one request per booking rule; set the session id variables from a search first, since ids depend on the seeding day).
- OpenAPI document is served only in Development, at `/openapi/v1.json`.
- There is no test project yet.

## Architecture

- N-tier layout per [ADR 0002](docs/adr/0002-split-chatapi-into-web-business-logic-and-data-access-projects.md), three projects under [src/ChatApi](src/ChatApi); namespaces follow project names:
  - [ChatApi.Web](src/ChatApi/ChatApi.Web) (`Microsoft.NET.Sdk.Web`): MVC controllers (`AddControllers` + `MapControllers`, not minimal APIs), `Models/` DTOs, `Program.cs`, `appsettings.json`, launch settings, `UserSecretsId`. It is the EF Core startup project.
  - [ChatApi.BusinessLogic](src/ChatApi/ChatApi.BusinessLogic): services the controllers (and later the agent's tool calls) call, e.g. `Chat/IChatService`. Has its own result types and never references Web DTOs.
  - [ChatApi.DataAccess](src/ChatApi/ChatApi.DataAccess): EF Core and SQLite. References no other project and must not depend on ASP.NET Core.
  - References: Web → BusinessLogic → DataAccess. Web references DataAccess only for composition in `Program.cs`. Controllers use BusinessLogic services, never `GymDbContext`; the compiler does not enforce this, so check it in review.
- DI composition root: the local `ConfigureServices` function at the bottom of [Program.cs](src/ChatApi/ChatApi.Web/Program.cs) calls `AddDataAccess(connectionString, contentRootPath)` and `AddBusinessLogic()`. Register new library services inside those extensions (`DataAccessServiceCollectionExtensions`, `BusinessLogicServiceCollectionExtensions`); Web-only services go in `ConfigureServices`.
- Gym endpoints per [ADR 0003](docs/adr/0003-expose-member-bookings-and-class-session-search-through-business-logic-services.md): `GET`/`POST /members/{memberId}/bookings` (`Bookings/IBookingService`) and `GET /class-sessions` (`ClassSessions/IClassSessionService`). Services take `memberId` as a parameter and return their own result records; a booking attempt returns a `BookingOutcome` that the controller maps to 404/409/422 `ProblemDetails`. BusinessLogic has its own `BookingStatus` enum so Web never uses the DataAccess one. Enums are serialized as strings (`JsonStringEnumConverter` in `Program.cs`). API times are UTC `DateTimeOffset`.
- Chat per [ADR 0005](docs/adr/0005-call-a-local-ollama-model-through-microsoft-extensions-ai.md) uses Microsoft.Extensions.AI. `ChatModelOptions` (`Endpoint`, `Model`, `TimeoutSeconds`, `ApiKey`) is bound from the `ChatModel` section and validated in `ConfigureServices` with `ValidateOnStart`, so bad settings stop the host. `AddBusinessLogic` registers one singleton `IChatClient` (`AddChatClient` over an `OpenAIClient` for any OpenAI-compatible endpoint, then `UseLogging()`). That method is the only place for provider types and the place to add middleware such as `UseFunctionInvocation()`. `Chat/ChatService` depends only on `IChatClient`. It sends a fixed system prompt, the client's history and the new message, and returns a `ChatResult` whose `ModelUnavailable` outcome the controller maps to a 503 `ProblemDetails`. The server keeps no conversation state: the client sends `history` (`User`/`Assistant` turns as strings, at most 20) with every message.
- Mapping per [ADR 0004](docs/adr/0004-use-mapster-for-object-mapping-between-layers.md) uses Mapster through an injected `IMapper` (`mapper.Map<T>(x)`); no static `Adapt` or `TypeAdapterConfig.GlobalSettings`. Each layer keeps its rules in one `IRegister` (`BusinessLogic/Mapping/BusinessLogicMappingRegister`, `Web/Mapping/WebMappingRegister`), scanned into one singleton `TypeAdapterConfig` in `ConfigureServices` (followed by `config.Compile()`, so a broken rule fails at startup), with `IMapper` registered as scoped `ServiceMapper` (Mapster.DependencyInjection). A new layer's register only needs its assembly added to that `Scan` call. Map materialized objects only: no Mapster in DataAccess or inside EF queries (no `ProjectToType`).
- Request and response DTOs are `sealed record`s in `ChatApi.Web/Models/`. Validation is done with DataAnnotations on record parameters; `[ApiController]` returns a 400 `ValidationProblemDetails` automatically. Controllers map BusinessLogic results to these DTOs.
- Persistence follows [ADR 0001](docs/adr/0001-use-sqlite-with-ef-core-for-gym-erp-sample-db.md): EF Core with SQLite, gym ERP domain (members, membership plans, memberships, trainers, class types, class sessions, bookings). Everything lives in `ChatApi.DataAccess`:
  - `GymDbContext` (scoped, registered by `AddDataAccess`; never inject it into singletons), `Entities/`, and one `IEntityTypeConfiguration` per entity in `Configurations/`.
  - `Migrations/` are committed and are the source of truth for the schema. Change the model, then add a migration; never edit the database by hand.
  - `Seeding/GymSeedData.cs` holds the hand-written sample data, with dates relative to the seeding time; `GymDataSeeder` inserts it only into an empty database.
  - `GymDatabaseInitializer.InitializeGymDatabaseAsync` (an `IServiceProvider` extension: migrate + seed) is called from `Program.cs` only in Development. Don't carry it into production setups.
  - The connection string `ConnectionStrings:GymDb` (`Data Source=../../../data/gym.db`) is relative to the Web content root (`src/ChatApi/ChatApi.Web`); `AddDataAccess` resolves it against the path it is given.
  - Model-wide conventions in `GymDbContext.ConfigureConventions`: `decimal` is stored as SQLite REAL (double) so it can be sorted and compared in SQL; `DateTime` values are UTC (`UtcDateTimeConverter`) without a `Utc` suffix in names; enums are stored as strings.
  - All foreign keys use `DeleteBehavior.Restrict`. A filtered unique index on `Bookings(MemberId, ClassSessionId)` (ignoring cancelled bookings) prevents double booking.
- `UserSecretsId` is set in `ChatApi.Web.csproj`. Put secrets such as API keys in `dotnet user-secrets`, not in `appsettings.json`.

## Conventions

- Every csproj sets `<Nullable>enable</Nullable>` with `<WarningsAsErrors>Nullable</WarningsAsErrors>` (nullable warnings fail the build) and `<ImplicitUsings>enable</ImplicitUsings>`. Class libraries need explicit `using Microsoft.Extensions.*` lines.
- Use file-scoped namespaces and `sealed` classes and records, as the existing code does.

## Documentation

- [docs/README.md](docs/README.md) is the map of the documentation: which document answers which question, the folder layout, the templates and the feature workflow. Read it before creating or changing a document.
- Create these documents with their skills, never by hand: `adr` for Architecture Decision Records in `docs/adr/` (it handles numbering, clarifying questions, alignment checks and superseding), `spec` for feature specs and `tech-design` for technical designs in `docs/features/<feature>/`. Implement a feature from its approved technical design with `implement`.
- Keep the documents true in the same change as the code. Code review checks these rules:
  - A change to the project structure must update `docs/architecture/` (the overview and the affected C4 file). Structure means projects and project references, containers and data stores, external systems, and the services and components of a layer. While `docs/architecture/` does not exist yet, name the missing update in the change summary instead.
  - A change to a feature's behavior must update the feature's `spec.md`, or the change summary must say that the feature has no spec yet.
  - A change to a command, a convention or an architecture rule must update this file.
  - ADRs are not edited. A changed decision gets a new ADR that supersedes the old one, and only the old ADR's `status` changes.
- Never change the `status` of a document without the user's explicit approval of that specific change.
