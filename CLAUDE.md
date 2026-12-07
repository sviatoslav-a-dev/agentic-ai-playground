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

The [architecture overview](docs/architecture/overview.md) describes the system: its principles, stack, cross-cutting concerns and known gaps, with C4 diagrams and a [glossary](docs/architecture/glossary.md). The rules below are the ones to follow when you change code.

- Layers per [ADR 0002](docs/adr/0002-split-chatapi-into-web-business-logic-and-data-access-projects.md): Web → BusinessLogic → DataAccess, and namespaces follow project names. Web references DataAccess only for composition in `Program.cs`. DataAccess references no other project and does not depend on ASP.NET Core. Controllers use BusinessLogic services, never `GymDbContext`. The compiler does not enforce this, so check it in review.
- Composition root: the `ConfigureServices` function at the bottom of [Program.cs](src/ChatApi/ChatApi.Web/Program.cs). Register library services inside `AddDataAccess` or `AddBusinessLogic`, and Web-only services in `ConfigureServices`.
- Web: MVC controllers, not minimal APIs. Request and response DTOs are `sealed record`s in `ChatApi.Web/Models/`, validated with DataAnnotations on the record parameters (`[ApiController]` returns the 400). Controllers map BusinessLogic results to DTOs, and map failure outcomes to `ProblemDetails`.
- BusinessLogic ([ADR 0003](docs/adr/0003-expose-member-bookings-and-class-session-search-through-business-logic-services.md)): services take `memberId` as a parameter, never read it from HTTP, and return their own result records with an outcome instead of throwing for expected failures. They never use Web DTOs, and Web never uses DataAccess types (BusinessLogic has its own copies of enums such as `BookingStatus`). API times are UTC `DateTimeOffset`; enums are serialized as strings.
- Chat ([ADR 0005](docs/adr/0005-call-a-local-ollama-model-through-microsoft-extensions-ai.md)): `ChatService` depends only on `IChatClient`. The `IChatClient` registration in `AddBusinessLogic` is the only place for provider types and the place to add middleware such as `UseFunctionInvocation()`. `ChatModelOptions` is validated on start. The server keeps no conversation state.
- Mapping ([ADR 0004](docs/adr/0004-use-mapster-for-object-mapping-between-layers.md)): inject `IMapper` and call `mapper.Map<T>(x)`. No static `Adapt` or `TypeAdapterConfig.GlobalSettings`. Put rules in the layer's `IRegister` (`BusinessLogicMappingRegister`, `WebMappingRegister`); a new layer's register needs its assembly added to the `Scan` call in `ConfigureServices`. Map materialized objects only: no Mapster in DataAccess or inside EF queries (no `ProjectToType`).
- Persistence ([ADR 0001](docs/adr/0001-use-sqlite-with-ef-core-for-gym-erp-sample-db.md)), all in `ChatApi.DataAccess`:
  - `GymDbContext` is scoped; never inject it into singletons. One `IEntityTypeConfiguration` per entity in `Configurations/`.
  - Committed `Migrations/` are the source of truth for the schema. Change the model, then add a migration; never edit the database by hand.
  - Sample data is in `Seeding/GymSeedData.cs`, with dates relative to the seeding time. Migrating and seeding (`InitializeGymDatabaseAsync`) run only in Development; don't carry them into production setups.
  - `DateTime` values are UTC (`UtcDateTimeConverter`) and have no `Utc` suffix in their names. `decimal` is stored as REAL and enums as strings (`GymDbContext.ConfigureConventions`). All foreign keys use `DeleteBehavior.Restrict`.
- Secrets such as API keys go in `dotnet user-secrets` (`UserSecretsId` is in `ChatApi.Web.csproj`), never in `appsettings.json`.

## Conventions

- Every csproj sets `<Nullable>enable</Nullable>` with `<WarningsAsErrors>Nullable</WarningsAsErrors>` (nullable warnings fail the build) and `<ImplicitUsings>enable</ImplicitUsings>`. Class libraries need explicit `using Microsoft.Extensions.*` lines.
- Use file-scoped namespaces and `sealed` classes and records, as the existing code does.

## Documentation

- [docs/README.md](docs/README.md) is the map of the documentation: which document answers which question, the folder layout, the templates and the feature workflow. Read it before creating or changing a document.
- Create these documents with their skills, never by hand: `adr` for Architecture Decision Records in `docs/adr/` (it handles numbering, clarifying questions, alignment checks and superseding), `spec` for feature specs and `tech-design` for technical designs in `docs/features/<feature>/`. Implement a feature from its approved technical design with `implement`.
- Keep the documents true in the same change as the code. Code review checks these rules:
  - A change to the project structure must update `docs/architecture/` (the [overview](docs/architecture/overview.md) and the affected C4 file). Structure means projects and project references, containers and data stores, external systems, and the services and components of a layer.
  - A change to a feature's behavior must update the feature's `spec.md`, or the change summary must say that the feature has no spec yet.
  - A change to a command, a convention or an architecture rule must update this file.
  - ADRs are not edited. A changed decision gets a new ADR that supersedes the old one, and only the old ADR's `status` changes.
- Never change the `status` of a document without the user's explicit approval of that specific change.
