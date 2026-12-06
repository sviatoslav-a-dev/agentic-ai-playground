---
status: accepted
date: 2026-12-06
decision-makers: Sviatoslav.A
consulted:
informed:
---

# Use SQLite with EF Core for the gym ERP sample database

## Context and Problem Statement

The playground's goal is a .NET Web API that connects to an AI chatbot and performs actions. To perform actions, the chatbot needs a realistic domain with data it can read and change. We chose a gym ERP system as that domain. The first version covers members and memberships, plus classes and bookings.

The API has no persistence today: `POST /chat/message` only echoes its input. Which database should hold the gym ERP sample data? It must be simple, file-based, and live in the repository with the code, so that a fresh clone runs without installing or configuring a database server.

## Decision Drivers

* Simplicity: no database server, container or separate install; `dotnet run` is enough.
* File-based storage that lives in the repository with the code.
* Relational data: members, membership plans, subscriptions, trainers, class schedules and bookings reference one another. The agent's actions, such as booking a class or registering a member, need constraints and transactions.
* Read-write with an easy reset: the chatbot modifies data, and returning to a known sample state must be trivial.
* Reviewable changes: schema and sample data changes should show up as readable diffs, not binary blobs.
* Fits the existing stack: ASP.NET Core on `net10.0`, DI registered in `ConfigureServices` in `Program.cs`, nullable warnings treated as errors. Works on Windows, Linux and macOS.

## Considered Options

* SQLite, accessed with EF Core, with the schema in EF migrations and sample data from a seeder; the `.db` file is generated and gitignored
* SQLite with the pre-built `.db` file committed to the repository
* LiteDB (embedded NoSQL document database)
* Plain JSON or CSV files loaded into memory
* SQL Server LocalDB with an attached `.mdf` file

## Decision Outcome

Chosen option: "SQLite, accessed with EF Core, with the schema in EF migrations and sample data from a seeder; the `.db` file is generated and gitignored", because it is the only option that meets all the drivers. It is a relational, transactional, cross-platform single-file engine that needs no install. Its schema and sample data live in the repository as reviewable code. The writes the chatbot makes never dirty the working tree, and deleting the file resets the data.

Implementation outline:

* Packages: `Microsoft.EntityFrameworkCore.Sqlite` and `Microsoft.EntityFrameworkCore.Design`, in the 10.x line that matches `net10.0`, plus `dotnet-ef` as a local tool.
* A `GymDbContext`, registered with `AddDbContext` in `ConfigureServices` in `Program.cs`. It has the default scoped lifetime.
* The connection string `ConnectionStrings:GymDb` goes in `appsettings.json`, for example `Data Source=data/gym.db`. A local file path is not a secret, so it does not need user-secrets.
* EF Core migrations are committed and are the source of truth for the schema. A seeder inserts the sample members, membership plans, trainers, classes and bookings.
* In the Development environment, the app applies pending migrations at startup. If the database is empty, it also seeds the sample data. To reset, delete the `.db` file and restart.
* `.gitignore` excludes `*.db`, `*.db-shm` and `*.db-wal`.
* Scope of the first schema: members and memberships, plus classes and bookings. Payments and facilities are out of scope.

### Consequences

* Good, because a fresh clone runs with `dotnet run` alone; the database is created and seeded on first start.
* Good, because the schema history (migrations) and the sample data (seeder) are code, so pull requests show readable diffs.
* Good, because the chatbot's writes stay out of Git, and deleting one file resets the data.
* Good, because relational constraints and transactions keep the agent's actions, such as double-booking a class, consistent and enforceable.
* Good, because EF Core's SQL Server or PostgreSQL providers allow a move to a server database later, with limited changes.
* Bad, because SQLite supports only a limited `ALTER TABLE`. EF Core rebuilds tables for some migrations, and some schema changes are not supported at all.
* Bad, because the EF Core SQLite provider cannot translate ordering or comparisons on `DateTimeOffset` or `decimal` into SQL. Class times must be stored as UTC `DateTime`, and later money columns will need care.
* Bad, because SQLite allows one writer at a time, so concurrency behaviour is not representative of a production database.
* Bad, because migrating at startup is a development convenience that must not be carried into a production setup.
* Neutral, because the DbContext is scoped. It must not be injected into singletons, which is the captive-dependency case the existing `Services/` DI experiment shows.

### Confirmation

* Code review checks the following:
  * The persistence packages are the SQLite provider and EF Core Design, and nothing else.
  * `GymDbContext` is registered in `ConfigureServices`.
  * Migrations are committed under the project.
  * Migrating and seeding at startup happen only in Development.
  * `.gitignore` excludes the SQLite files.
* Fresh-clone check: on a clean checkout, `dotnet run --project src/ChatApi` creates and seeds the database, and `git status` stays clean afterwards.
* Reset check: delete the `.db` file and restart; the sample data comes back.
* Once a test project exists, an integration test should apply the migrations and the seeder to a temporary SQLite file and check the seeded counts.

## Pros and Cons of the Options

### SQLite, accessed with EF Core, with the schema in EF migrations and sample data from a seeder; the `.db` file is generated and gitignored

* Good, because it needs no server or install and works on all platforms.
* Good, because SQL, foreign keys and transactions suit relational ERP data.
* Good, because migrations and the seeder are reviewable text in the repository.
* Good, because runtime writes do not change tracked files, and resetting is trivial.
* Neutral, because it needs a migrate-and-seed step, which runs automatically at startup in Development.
* Bad, because of SQLite's `ALTER TABLE` limits and the provider's translation gaps for `DateTimeOffset` and `decimal`.

### SQLite with the pre-built `.db` file committed to the repository

* Good, because it has zero setup: the data exists right after cloning.
* Good, because it uses the same engine strengths as the chosen option.
* Bad, because a binary file gives unreadable diffs and hides schema and data changes in review.
* Bad, because every write by the chatbot changes a tracked file and dirties the working tree.
* Bad, because there is no clear source of truth for rebuilding or evolving the schema.

### LiteDB (embedded NoSQL document database)

* Good, because it is a single file and a single .NET package, with no install.
* Neutral, because it stores documents, which fit nested aggregates but not cross-entity relations.
* Bad, because it has no SQL and no relational constraints, which suits ERP data such as members, memberships and bookings poorly.
* Bad, because it has no EF Core provider and a smaller ecosystem.

### Plain JSON or CSV files loaded into memory

* Good, because the files are the easiest to read and diff, and need no dependencies.
* Bad, because it has no querying, constraints or transactions; all of that logic would have to be written by hand.
* Bad, because concurrent writes from the API risk corrupting or losing data.

### SQL Server LocalDB with an attached `.mdf` file

* Good, because it is the real SQL Server engine, close to a production setup.
* Bad, because it runs only on Windows and needs a separate install, which breaks the "clone and run" driver.
* Bad, because the `.mdf` and `.ldf` files are large binaries that are unsuitable for Git.

## More Information

* Out of scope for this ADR: payments and invoices, and facilities and equipment. Adding them later is a schema change through new migrations; it is not a new storage decision.
* Revisit this decision if the playground needs concurrent multi-user writes, production-like database behaviour, or features that SQLite or its EF Core provider do not support.
* SQLite provider limitations: <https://learn.microsoft.com/ef/core/providers/sqlite/limitations>
