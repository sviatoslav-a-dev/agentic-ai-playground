# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Project

A playground for building a .NET Web API that connects to an AI chatbot and performs actions. It is at an early stage: the chat endpoint currently echoes input and does not call any LLM yet.

## Commands

Run from the repo root (solution file is `ChatApi.slnx`, the new XML solution format; it needs a recent .NET SDK, and the project targets `net10.0`).

```bash
dotnet build ChatApi.slnx
dotnet run --project src/ChatApi          # http://localhost:5080 (launchSettings "http" profile, Development env)

dotnet tool restore                       # installs dotnet-ef from dotnet-tools.json
dotnet ef migrations add <Name> --project src/ChatApi --output-dir Data/Migrations
dotnet ef migrations has-pending-model-changes --project src/ChatApi
```

- Gym database: SQLite file at `<repo root>/data/gym.db` (gitignored). In Development, startup applies migrations and seeds an empty database. To reset the sample data, stop the app, delete `data/gym.db*` and start it again.
- Manual request: [src/ChatApi/ChatApi_post_chat_message.http](src/ChatApi/ChatApi_post_chat_message.http) (`POST /chat/message` with `{ "message": "..." }`).
- OpenAPI document is served only in Development, at `/openapi/v1.json`.
- There is no test project yet.

## Architecture

- Single ASP.NET Core project, [src/ChatApi](src/ChatApi), using MVC controllers (`AddControllers` + `MapControllers`), not minimal APIs.
- DI registrations live in the local `ConfigureServices` function at the bottom of [Program.cs](src/ChatApi/Program.cs). Add new services there.
- Request and response DTOs are `sealed record`s in `Models/`. Validation is done with DataAnnotations on record parameters; `[ApiController]` returns a 400 `ValidationProblemDetails` automatically.
- Persistence follows [ADR 0001](docs/adr/0001-use-sqlite-with-ef-core-for-gym-erp-sample-db.md): EF Core with SQLite, gym ERP domain (members, membership plans, memberships, trainers, class types, class sessions, bookings). Everything lives in `Data/`:
  - `GymDbContext` (scoped, registered in `ConfigureServices`; never inject it into singletons), `Entities/`, and one `IEntityTypeConfiguration` per entity in `Configurations/`.
  - `Migrations/` are committed and are the source of truth for the schema. Change the model, then add a migration; never edit the database by hand.
  - `Seeding/GymSeedData.cs` holds the hand-written sample data, with dates relative to the seeding time; `GymDataSeeder` inserts it only into an empty database.
  - `GymDatabaseInitializer.InitializeGymDatabaseAsync` (migrate + seed) runs only in Development. Don't carry it into production setups.
  - The connection string `ConnectionStrings:GymDb` is relative to the content root (`src/ChatApi`) and resolved in `ConfigureServices`.
  - Model-wide conventions in `GymDbContext.ConfigureConventions`: `decimal` is stored as SQLite REAL (double) so it can be sorted and compared in SQL; `DateTime` values are UTC (`UtcDateTimeConverter`) without a `Utc` suffix in names; enums are stored as strings.
  - All foreign keys use `DeleteBehavior.Restrict`. A filtered unique index on `Bookings(MemberId, ClassSessionId)` (ignoring cancelled bookings) prevents double booking.
- `UserSecretsId` is set in the csproj. Put secrets such as API keys in `dotnet user-secrets`, not in `appsettings.json`.

## Conventions

- `<Nullable>enable</Nullable>` with `<WarningsAsErrors>Nullable</WarningsAsErrors>`: nullable warnings fail the build.
- Use file-scoped namespaces and `sealed` classes and records, as the existing code does.
- Architecture Decision Records go in `docs/adr/` and follow the MADR template in [template/adr-template.md](template/adr-template.md). Always create them with the `adr` skill ([.claude/skills/adr/SKILL.md](.claude/skills/adr/SKILL.md)), which handles numbering, clarifying questions, alignment checks and superseding.
