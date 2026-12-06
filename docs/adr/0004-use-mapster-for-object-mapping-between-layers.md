---
status: accepted
date: 2026-12-06
decision-makers: Sviatoslav.A
consulted:
informed:
---

# Use Mapster for object mapping between layers

## Context and Problem Statement

[ADR-0002](0002-split-chatapi-into-web-business-logic-and-data-access-projects.md) split ChatApi into Web, BusinessLogic and DataAccess, and each layer has its own types: EF entities, BusinessLogic result records and Web DTOs. [ADR-0003](0003-expose-member-bookings-and-class-session-search-through-business-logic-services.md) added the first real endpoints, which turned entities into results and results into DTOs, and turned query DTOs into service filters. Most of these types have members with identical names, and a few need small rules (flattened names, `DateTime` to `DateTimeOffset`, an enum that exists in two layers).

The commit that implemented ADR-0003 introduced Mapster for this mapping without an ADR. How should objects be mapped between the layers, and where should the mapping rules live?

## Decision Drivers

* Keep the layers separate: Web never uses DataAccess types, and BusinessLogic never uses Web DTOs, so mapping happens at every boundary.
* Little boilerplate: same-name members should map without code, and only divergent members need a rule.
* Mapping rules in one known place per layer, easy to find and review.
* No hidden global state: configuration is registered in DI and the mapper is injected, like other services.
* A licence that is free to use for a playground.
* Stay compatible with the DataAccess rule: EF queries stay plain LINQ and the DataAccess project has no mapping dependency.

## Considered Options

* Mapster with an injected `IMapper` and one `IRegister` per layer
* AutoMapper
* Hand-written mapping code

## Decision Outcome

Chosen option: "Mapster with an injected `IMapper` and one `IRegister` per layer", because it removes the boilerplate for same-name members, is MIT licensed, and its `TypeAdapterConfig` and `IMapper` fit the DI setup in `Program.cs` without static state.

The rules that make up the decision:

* Packages: `Mapster` in `ChatApi.BusinessLogic` and `Mapster.DependencyInjection` in `ChatApi.Web`. `ChatApi.DataAccess` does not use Mapster.
* Each layer keeps its rules in one `IRegister`: `BusinessLogic/Mapping/BusinessLogicMappingRegister` (entities to results) and `Web/Mapping/WebMappingRegister` (query DTOs to service filters, results to response DTOs).
* `ConfigureServices` in `Program.cs` scans both assemblies into one `TypeAdapterConfig`, calls `config.Compile()` so broken rules fail at startup, registers it as a singleton and registers `IMapper` as scoped `ServiceMapper`. A new layer's register only needs its assembly added to that `Scan` call.
* Code calls `mapper.Map<T>(x)` on an injected `IMapper`. It does not use the static `Adapt` extension or `TypeAdapterConfig.GlobalSettings`.
* Mapster maps materialized objects only. It is not used inside EF queries (no `ProjectToType`), so the SQL shape stays visible in the LINQ query.
* Enums that exist in two layers (for example `BookingStatus`) are mapped by name through an explicit rule.

### Consequences

* Good, because same-name members need no code, so adding a field to a result record and its DTO usually needs no mapping change.
* Good, because all mapping rules sit in two small classes, and divergent members (`Map(dest => ..., src => ...)`) are visible in one place.
* Good, because there is no static configuration, so the mapper can be replaced or configured per test.
* Good, because the licence has no cost or restriction for this project.
* Good, because `config.Compile()` runs in `ConfigureServices` at startup, so an invalid rule or an unmappable declared pair fails the app on start instead of on the first request.
* Bad, because name-based mapping is still checked at run time: a renamed member silently stops mapping, and neither the compiler nor `Compile()` reports it. Catching that needs `config.Default.RequireDestinationMemberSource(true)` or a mapping test.
* Bad, because `Map(...)` rules are expression-based and still accept only what Mapster can translate, so complex rules are harder to debug than plain C#.
* Bad, because the entity-to-result rules rely on navigation properties being loaded (`ClassSession.GymClass`, `Trainer`, `Bookings`); a missing `Include` gives a null or wrong value instead of a compile error.
* Neutral, because projecting in SQL is given up on purpose: the services load more columns than the results need, which is acceptable at playground size.

### Confirmation

* Build: `dotnet build src/ChatApi/ChatApi.slnx` succeeds.
* Code review checks the following:
  * `ChatApi.DataAccess` has no reference to Mapster.
  * No use of static `Adapt` or `TypeAdapterConfig.GlobalSettings`, and no `ProjectToType` in queries.
  * New mapping rules are added to the layer's `IRegister`, not as ad hoc code in controllers or services.
  * `ConfigureServices` calls `config.Compile()` after scanning the registers and before registering the config.
* Starting the app is a check in itself: a broken mapping rule makes startup fail.
* Once a test project exists, add a test that maps one sample of each pair and checks the result, so a renamed member fails the test.

## Pros and Cons of the Options

### Mapster with an injected `IMapper` and one `IRegister` per layer

* Good, because convention-based mapping handles same-name members, and explicit rules cover the rest.
* Good, because configuration and mapper are plain DI registrations, with no static state.
* Good, because it is MIT licensed.
* Neutral, because it is a smaller ecosystem than AutoMapper.
* Bad, because mapping errors for renamed members appear at run time unless they are covered by a test.

### AutoMapper

* Good, because it is widely known and has a large ecosystem.
* Good, because it has `AssertConfigurationIsValid` to check the configuration.
* Bad, because recent versions need a commercial licence, which is not wanted for this project.
* Bad, because the same run-time mapping weaknesses apply as for Mapster, with more ceremony (profiles, a separate DI package).

### Hand-written mapping code

* Good, because the compiler checks every member, and the code is easy to debug.
* Good, because there is no extra dependency.
* Bad, because every pair of types needs a method, and most of them copy same-name members, which is repetitive and easy to forget when a field is added.
* Bad, because the mapping code spreads across controllers and services unless a convention is enforced.

## More Information

* Builds on [ADR-0002](0002-split-chatapi-into-web-business-logic-and-data-access-projects.md) (layer boundaries that require mapping) and [ADR-0003](0003-expose-member-bookings-and-class-session-search-through-business-logic-services.md) (the endpoints that introduced the mappings). Neither is superseded.
* This ADR was written after the implementation, as a record of a decision already in the code (commit `2fa0c63`).
* Revisit if the mapping rules grow complex enough that hand-written code would be clearer, or if run-time mapping errors start to appear in practice.
