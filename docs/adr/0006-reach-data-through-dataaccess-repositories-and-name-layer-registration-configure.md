---
status: accepted
date: 2026-12-07
decision-makers: Sviatoslav.A
consulted:
informed:
---

# Reach data through DataAccess repositories and name layer registration Configure*

## Context and Problem Statement

[ADR-0002](0002-split-chatapi-into-web-business-logic-and-data-access-projects.md) split the API into Web, BusinessLogic and DataAccess. It rejected repository interfaces as more ceremony than the playground needed, and it accepted that BusinessLogic works directly with `GymDbContext` and EF Core entities. [ADR-0003](0003-expose-member-bookings-and-class-session-search-through-business-logic-services.md) then built the booking and class-session services on that basis.

Those services now mix business rules with EF Core details: eager-loading and tracking choices, query composition, and handling of an EF update exception and the change tracker for the double-booking guard. Queries such as "does this member exist" and "does the member hold an active membership on this date" sit inside one service, although other services will need them. The chatbot's upcoming tool calls will add more of these services. The business rules cannot be tested without a database, and the services are tied to EF Core.

Should BusinessLogic reach data through repository interfaces owned by DataAccess and, if so, what should those repositories expose? With DataAccess's setup growing beyond the DbContext, the question also covers what the per-layer DI registration extensions should be called.

## Decision Drivers

* Keep EF Core out of the business services: query shape, loading, tracking and persistence exceptions belong in DataAccess, and BusinessLogic should hold only business rules.
* Unit-test the services with substituted data access, without a database, once a test project exists.
* Reuse data queries across services, including the services that the chatbot's tool calls will use, instead of repeating them.
* Leave room to change the persistence technology inside DataAccess without rewriting BusinessLogic.
* Keep the layering and rules of ADR-0002, ADR-0003 and ADR-0004: Web → BusinessLogic → DataAccess, services that take `memberId` and return result records, Mapster only on materialized objects and never in DataAccess, and no behaviour, schema or seed-data change.
* Registration names should say what the methods do: set up a whole layer, not add one service.

## Considered Options

Data access:

* Repositories owned by DataAccess with intent-named methods that return materialized entities
* Repositories that expose `IQueryable` for BusinessLogic to compose
* Keep `GymDbContext` in the BusinessLogic services (current approach)

Registration naming:

* `Configure*` extensions per layer (`ConfigureDataAccess`, `ConfigureBusinessLogic`)
* Keep `Add*` extensions per layer (`AddDataAccess`, `AddBusinessLogic`)

## Decision Outcome

Chosen option: "Repositories owned by DataAccess with intent-named methods that return materialized entities", together with "`Configure*` extensions per layer". It is the only data-access option that takes EF Core out of the services and also gives services a seam they can be tested and reused through. An `IQueryable` repository keeps EF semantics in BusinessLogic, and the current approach changes nothing. The naming change says that each extension sets up a whole layer, and it matches the `ConfigureServices` composition root.

The rules that make up the decision:

* DataAccess owns both the repository interfaces and their implementations. BusinessLogic depends on the interfaces. The dependency direction from ADR-0002 is unchanged, and no Domain project or inward-owned ports are introduced.
* Repository methods are named after the question or action they serve (for example "member bookings in a date range" or "has an active membership on a date"), not after generic query building. Filters, ordering, eager loading and tracking are decided inside DataAccess.
* Repositories return materialized entities, or simple values such as booleans and counts. Each method's contract states which navigations it loads, because BusinessLogic's Mapster rules depend on them (ADR-0004).
* Nothing EF-specific crosses the boundary: no `IQueryable`, `DbContext`, `DbSet`, EF exceptions or change-tracker handling in BusinessLogic. BusinessLogic does not use `Microsoft.EntityFrameworkCore`.
* Expected persistence failures, such as the unique index that guards double booking, are caught in the repository and returned as a result that BusinessLogic can act on.
* All repositories in a request share the scoped `GymDbContext`, so saving through one repository saves every pending change in that scope.
* Each library has one registration extension, named `Configure<Layer>`, which holds all of that layer's DI setup, including its repositories. `ConfigureServices` in `Program.cs` stays the only composition root and calls them.

### Consequences

* Good, because the services contain only business rules and read as the rule list in ADR-0003, without EF query details.
* Good, because BusinessLogic can be unit-tested by substituting repository interfaces, without SQLite or EF Core.
* Good, because shared queries such as member existence and active membership have one named home that future chatbot-facing services can reuse.
* Good, because EF Core knowledge, including the double-booking exception handling, sits in the one project that already owns the schema and migrations.
* Good, because `Configure*` names state that a call sets up a whole layer, and they match `ConfigureServices`.
* Bad, because this adds a repository layer that ADR-0002 called unjustified ceremony: more types to write, and every new query needs a repository method instead of a LINQ expression in the service.
* Bad, because repositories return entities, so BusinessLogic remains coupled to the persistence model. Persistence can change only inside DataAccess, not by replacing the entity model.
* Bad, because the Mapster rules depend on which navigations a repository method loads, and a repository change that drops a navigation shows up only at run time.
* Bad, because EF Core still reaches BusinessLogic transitively through the project reference, so the "no EF in BusinessLogic" rule depends on code review until an architecture test exists.
* Bad, because `Configure*` departs from the common .NET convention of `Add*` for `IServiceCollection` extensions, which readers familiar with ASP.NET Core expect.
* Bad, because the shared DbContext makes saving an implicit unit of work across repositories, which nothing in the repository interfaces shows.
* Neutral, because the HTTP API, the schema, the migrations and the seed data do not change.

### Confirmation

* Code review checks the following:
  * BusinessLogic has no `using Microsoft.EntityFrameworkCore`, and no `GymDbContext`, `DbSet`, `IQueryable` or EF exception types.
  * Repository interfaces and implementations live in DataAccess, and their methods are named after intent rather than exposing query composition.
  * Each layer's DI setup is in its single `Configure*` extension, called from `ConfigureServices`.
* The build and the EF pending-model-changes check confirm that the schema is unchanged, and the sample requests against a freshly seeded database confirm that behaviour is unchanged.
* Once a test project exists, an architecture test should check that BusinessLogic does not depend on EF Core, and unit tests should cover the booking rules against substituted repositories.

## Pros and Cons of the Options

### Repositories owned by DataAccess with intent-named methods that return materialized entities

* Good, because EF Core semantics (loading, tracking, translation, exceptions) stay entirely in DataAccess.
* Good, because the interfaces give BusinessLogic a seam to test and reuse queries through.
* Good, because it keeps ADR-0002's dependency direction and needs no Domain project.
* Good, because it keeps ADR-0004 unchanged: Mapster maps materialized entities in BusinessLogic.
* Neutral, because returning entities is a compromise between full persistence independence and extra read models.
* Bad, because the number of repository methods grows with each new query need.

### Repositories that expose `IQueryable` for BusinessLogic to compose

* Good, because it is flexible: services compose any filter without a new repository method.
* Good, because the repositories stay small and generic.
* Bad, because EF Core's semantics still leak: `Include`, client-versus-server evaluation, and provider-specific translation all depend on what BusinessLogic composes.
* Bad, because substituting an `IQueryable` in unit tests does not reproduce EF behaviour, so the testability driver is barely met.
* Bad, because query shape stays scattered across services, so the reuse driver is not met.

### Keep `GymDbContext` in the BusinessLogic services (current approach)

* Good, because nothing changes, and there is no extra layer.
* Good, because each service shows its full query next to its rules.
* Bad, because business rules and EF details stay mixed, which is the problem this ADR addresses.
* Bad, because services cannot be tested without a database.
* Bad, because shared queries are repeated or hidden inside one service.

### `Configure*` extensions per layer (`ConfigureDataAccess`, `ConfigureBusinessLogic`)

* Good, because the name says that the method sets up a layer: the DbContext, the repositories, the seeder, the chat client and its options consumers.
* Good, because it matches the `ConfigureServices` composition root that calls it.
* Bad, because it departs from the `Add*` convention that `IServiceCollection` extensions usually follow.
* Bad, because it renames calls referenced across the docs, which is a one-time churn.

### Keep `Add*` extensions per layer (`AddDataAccess`, `AddBusinessLogic`)

* Good, because it follows the .NET norm, and readers know it at a glance.
* Good, because it needs no rename.
* Bad, because `Add<Layer>` reads like registering one service, although the methods configure a whole layer.

## More Information

* This ADR changes two specific points of [ADR-0002](0002-split-chatapi-into-web-business-logic-and-data-access-projects.md): BusinessLogic no longer uses `GymDbContext` directly, and the per-layer extensions are named `Configure*` instead of `Add*`. ADR-0002's project layout, reference rules and dependency direction still hold. ADR-0002 is not superseded.
* This ADR changes how the services of [ADR-0003](0003-expose-member-bookings-and-class-session-search-through-business-logic-services.md) reach data, not what they do. ADR-0003's endpoints, booking rules and their order still hold. ADR-0003 is not superseded.
* Compatible with [ADR-0004](0004-use-mapster-for-object-mapping-between-layers.md): Mapster stays out of DataAccess and maps materialized entities in BusinessLogic. Also compatible with [ADR-0001](0001-use-sqlite-with-ef-core-for-gym-erp-sample-db.md) and [ADR-0005](0005-call-a-local-ollama-model-through-microsoft-extensions-ai.md), where the `IChatClient` registration stays in BusinessLogic's registration extension under its new name.
* Revisit this decision if BusinessLogic needs to be independent of the entity model as well, which would point to returning DataAccess read models or to the Clean Architecture option that ADR-0002 rejected.
