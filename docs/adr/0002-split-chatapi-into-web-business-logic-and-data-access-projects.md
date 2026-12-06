---
status: accepted
date: 2026-12-06
decision-makers: Sviatoslav.A
consulted:
informed:
---

# Split ChatApi into Web, BusinessLogic and DataAccess projects

## Context and Problem Statement

The playground is a single ASP.NET Core project, `src/ChatApi/ChatApi.csproj`, with the solution file `ChatApi.slnx` at the repository root. Controllers, request and response DTOs, the EF Core `GymDbContext`, entities, migrations, the seeder and the Development-only database initializer all live in that one assembly. `ChatController` currently echoes its input, and nothing sits between the HTTP layer and the gym data yet.

The next step is to let the chatbot perform gym actions, such as registering a member or booking a class. Those actions need a place for business rules that is neither a controller nor the DbContext, and they should be testable without starting the web host. Folders inside one project do not stop a controller from using `GymDbContext` directly, and they do not keep data code free of ASP.NET Core types, as the `WebApplication` extension in `GymDatabaseInitializer` shows.

How should the solution be structured so that the upcoming LLM-driven actions have a business-logic layer, the layers are separated at assembly level, and each layer can be tested on its own, without changing today's behaviour?

## Decision Drivers

* Prepare for LLM actions: the chatbot will call gym operations, and those need a service layer between the HTTP or agent entry point and EF Core.
* Enforce separation: assembly boundaries make dependencies explicit; data access must not depend on ASP.NET Core.
* Testability: business logic and data access should be testable in isolation once a test project exists.
* No behaviour change: the HTTP API, the database location, the schema and migration history, the seed data and the Development-only migrate-and-seed must all stay as they are.
* Fit the existing conventions: `net10.0`, nullable warnings as errors, sealed types, file-scoped namespaces, DI wired from `ConfigureServices` in `Program.cs`, and ADR 0001 (SQLite with EF Core).

## Considered Options

* Three projects in an N-tier layout: `ChatApi.Web` → `ChatApi.BusinessLogic` → `ChatApi.DataAccess`, with the solution in `src/ChatApi/`
* Keep the single `ChatApi` project and separate layers by folders and namespaces
* Clean Architecture: a separate Domain project, with the inner layers owning interfaces that DataAccess implements

## Decision Outcome

Chosen option: "Three projects in an N-tier layout: `ChatApi.Web` → `ChatApi.BusinessLogic` → `ChatApi.DataAccess`, with the solution in `src/ChatApi/`", because it gives the upcoming chatbot actions a real business-logic layer and separates the layers at assembly level, which also makes them testable on their own. It does that with the fewest new concepts and without changing behaviour. Keeping one project does not meet the separation driver. Clean Architecture meets it, but adds a Domain project and repository interfaces that the current size of the playground does not justify.

Target layout:

```text
src/ChatApi/
  ChatApi.slnx                       lists the three projects below
  ChatApi.Web/ChatApi.Web.csproj     controllers, Models/ DTOs, Program.cs, appsettings, launchSettings, .http file
  ChatApi.BusinessLogic/ChatApi.BusinessLogic.csproj
  ChatApi.DataAccess/ChatApi.DataAccess.csproj
```

Implementation outline:

* **Solution:** `ChatApi.slnx` moves from the repository root to `src/ChatApi/ChatApi.slnx` and references all three projects.
* **References:** Web references BusinessLogic, and BusinessLogic references DataAccess. Web also references DataAccess directly, but only for composition: DI registration and the Development-only migrate-and-seed call in `Program.cs`. Controllers use BusinessLogic services, never `GymDbContext`. DataAccess references no other project and does not depend on ASP.NET Core.
* **ChatApi.Web** (`Microsoft.NET.Sdk.Web`): the current `ChatApi` project, renamed and moved. It keeps the controllers, `Models/` DTOs, `Program.cs`, `appsettings.json`, `Properties/launchSettings.json`, the `.http` file and `UserSecretsId`. It keeps `Microsoft.AspNetCore.OpenApi` and `Microsoft.EntityFrameworkCore.Design`, so it stays the startup project for `dotnet ef`.
* **ChatApi.DataAccess** (`Microsoft.NET.Sdk`): everything under today's `Data/`, which is `GymDbContext`, `Entities/`, `Configurations/`, `Migrations/`, `Seeding/`, `UtcDateTimeConverter` and `GymDatabaseInitializer`, plus the `Microsoft.EntityFrameworkCore.Sqlite` package. `GymDatabaseInitializer` becomes an extension on `IServiceProvider` (or `IHost`) instead of `WebApplication`, and it is still called only in Development.
* **ChatApi.BusinessLogic** (`Microsoft.NET.Sdk`): new. It holds an `IChatService` / `ChatService` that produces today's echo reply. `ChatController` delegates to it and maps its result to `ChatMessageResponse`. BusinessLogic has its own result types and does not reference Web DTOs. The response is unchanged: `"Echo: {message}"` with a UTC timestamp.
* **Namespaces** follow project names (`RootNamespace` = project name): `ChatApi.Data.*` becomes `ChatApi.DataAccess.*`, and `ChatApi.Controllers` / `ChatApi.Models` become `ChatApi.Web.*`. This includes the namespace in the committed migration, designer and snapshot files. Migration IDs do not change, so existing databases see no pending migration.
* **DI:** each library exposes one registration extension, `AddDataAccess(...)` and `AddBusinessLogic()`. `ConfigureServices` in `Program.cs` calls them, and stays the single composition root.
* **Database file:** stays at `<repo root>/data/gym.db`. Because the content root moves one level deeper, the connection string becomes `Data Source=../../../data/gym.db`. It is still resolved against the Web content root.
* **Every csproj** targets `net10.0` with `<Nullable>enable</Nullable>`, `<WarningsAsErrors>Nullable</WarningsAsErrors>` and `<ImplicitUsings>enable</ImplicitUsings>`.
* **Tooling and docs:** `dotnet-tools.json` stays at the repository root, because it is repository tooling rather than part of the application, and the SDK searches for it upwards from the current directory, so a root manifest serves commands run from the root and from every project folder. EF commands become `dotnet ef migrations add <Name> --project src/ChatApi/ChatApi.DataAccess --startup-project src/ChatApi/ChatApi.Web --output-dir Migrations`. `CLAUDE.md` is updated with the new build, run and EF commands, paths and DI guidance.

### Consequences

* Good, because new chatbot actions have an obvious home: BusinessLogic services that the controller, and later the agent's tool calls, depend on.
* Good, because DataAccess no longer depends on ASP.NET Core, and the dependency direction is visible in the project files.
* Good, because BusinessLogic and DataAccess can each be referenced from a future test project without the web host.
* Good, because per-project `Add…` extensions keep `Program.cs` short while it stays the single composition root.
* Bad, because project references are transitive in SDK-style projects, and Web references DataAccess for wiring anyway. The compiler does not stop a controller from injecting `GymDbContext`; only code review enforces that, until an architecture test exists.
* Bad, because BusinessLogic works directly with EF Core entities from DataAccess, so the business layer is coupled to the persistence model. This is the accepted trade-off against Clean Architecture.
* Bad, because EF Core commands get longer (`--project` plus `--startup-project`), and the relative database path gains another `../`.
* Bad, because re-namespacing produces a large one-time diff, including the generated migration files.
* Neutral, because `ChatService` is a thin wrapper around the echo for now. It exists to establish the layer, not to add behaviour.

### Confirmation

* Build: `dotnet build src/ChatApi/ChatApi.slnx` succeeds with nullable warnings as errors, and no `ChatApi.slnx` or `ChatApi.csproj` remains at the old paths.
* Code review checks the following:
  * Only Web uses `Microsoft.NET.Sdk.Web`.
  * DataAccess has no project references and no ASP.NET Core dependency.
  * BusinessLogic references only DataAccess.
  * Controllers depend on BusinessLogic services, not on `GymDbContext`.
  * Registrations go through `AddDataAccess` / `AddBusinessLogic` from `ConfigureServices`.
* Schema unchanged: `dotnet ef migrations has-pending-model-changes --project src/ChatApi/ChatApi.DataAccess --startup-project src/ChatApi/ChatApi.Web` reports no changes, and the migration ID `20261206181419_InitialGymSchema` is unchanged.
* Seed verification: stop the app, delete `data/gym.db*`, then run `dotnet run --project src/ChatApi/ChatApi.Web`. The database is created at `<repo root>/data/gym.db`, migrated and seeded with the same row counts per table as before the refactoring. A second start logs that seeding is skipped, and `git status` stays clean.
* Behaviour: `POST /chat/message` with `{ "message": "hi" }` returns 200 with `Echo: hi`, an empty message still returns a 400 `ValidationProblemDetails`, and `/openapi/v1.json` is served in Development.
* Once a test project exists, it should add an architecture test for the reference rules and an integration test for the seeded counts.

## Pros and Cons of the Options

### Three projects in an N-tier layout: `ChatApi.Web` → `ChatApi.BusinessLogic` → `ChatApi.DataAccess`, with the solution in `src/ChatApi/`

* Good, because it adds the business-logic layer that the chatbot actions need.
* Good, because assembly boundaries make dependencies explicit and keep ASP.NET Core out of data access.
* Good, because each library can be tested on its own.
* Good, because it is a widely known .NET layout with little indirection.
* Neutral, because Web still references DataAccess for composition, so the "controllers don't touch the DbContext" rule relies on review.
* Bad, because business logic depends on EF Core entities and the DataAccess assembly.

### Keep the single `ChatApi` project and separate layers by folders and namespaces

* Good, because it needs no change: there is nothing to move and the EF commands stay short.
* Good, because it has the lowest overhead for a small playground.
* Bad, because nothing prevents controllers from using `GymDbContext` or data code from using ASP.NET Core types, so it fails the separation driver.
* Bad, because tests would have to reference the whole web project to reach business logic.

### Clean Architecture: a separate Domain project, with the inner layers owning interfaces that DataAccess implements

* Good, because business logic does not depend on EF Core, which gives the strongest isolation and testability.
* Good, because the dependency rule is enforced by the compiler in the inward direction.
* Bad, because it adds a fourth project, repository or port interfaces, and mapping between domain and persistence models, which is more ceremony than a small sample domain needs.
* Bad, because it either fights EF Core's entity-centric model or duplicates it.

## More Information

* Relates to [ADR-0001](0001-use-sqlite-with-ef-core-for-gym-erp-sample-db.md): the storage decision (SQLite with EF Core, migrations committed, seeding and migrating only in Development) is unchanged. This ADR changes only which project holds that code and the paths in its run and reset instructions. ADR 0001 is not superseded.
* This is a pure refactoring: no new endpoints, schema changes or seed-data changes are part of it.
* Revisit this decision if business logic needs to be independent of EF Core, for example to swap persistence or unit-test without a database. That would point towards the Clean Architecture option.
