---
status: implemented
date: 2026-12-07
spec: none (refactoring, no behavior change)
adrs: [ADR-0006, ADR-0002, ADR-0003, ADR-0004, ADR-0001]
---

# Technical design: Move DB access into DataAccess

## Approach

This is a refactoring with no spec, because no behavior changes. The goal (G1) is that `BookingService` and `ClassSessionService` no longer use `GymDbContext`, `Microsoft.EntityFrameworkCore` or EF exceptions; a second goal (G2) is to rename the per-layer registration extensions to `Configure*`. Both follow [ADR-0006](../../adr/0006-reach-data-through-dataaccess-repositories-and-name-layer-registration-configure.md).

`ChatApi.DataAccess` gets a `Repositories/` folder with a generic `IRepository<T>` and an abstract `BaseRepository<T>`, plus four repositories: `BookingRepository` and `ClassSessionRepository` as the main ones, and `MemberRepository` and `MembershipRepository` for the two existence checks that `BookingService` makes. Repository methods are named after the question they answer and return materialized entities or simple values. The services keep their signatures, result records, rule order (ADR-0003) and Mapster mapping (ADR-0004), so Web and the HTTP API do not change, and there is no schema change. `AddDataAccess` becomes `ConfigureDataAccess` and also registers the repositories; `AddBusinessLogic` becomes `ConfigureBusinessLogic`.

## Changes by Layer

### Web

* `src/ChatApi/ChatApi.Web/Program.cs`: change, call `ConfigureDataAccess` and `ConfigureBusinessLogic` instead of the `Add*` methods (G2). Nothing else changes; controllers, DTOs and mapping are unchanged.

### BusinessLogic

* `Bookings/BookingService.cs`: change, inject `IBookingRepository`, `IMemberRepository`, `IMembershipRepository`, `IClassSessionRepository` and `IMapper` instead of `GymDbContext`. Remove `using Microsoft.EntityFrameworkCore` and `using ChatApi.DataAccess` for the context. The rules keep the order in ADR-0003. The service still builds the `Booking` entity and calls `TryAddAsync`; a `DuplicateLiveBooking` outcome maps to `BookClassResult.Conflict` (G1).
* `ClassSessions/ClassSessionService.cs`: change, inject `IClassSessionRepository` and `IMapper`; call `SearchBookableAsync` and map the result (G1).
* `BusinessLogicServiceCollectionExtensions.cs`: change, rename `AddBusinessLogic` to `ConfigureBusinessLogic`; update the doc comment, which mentions the scoped `GymDbContext` (G2).
* `Mapping/BusinessLogicMappingRegister.cs`: change, only the comment that names `ClassSessionService` as the loader of live bookings; it now names `IClassSessionRepository.SearchBookableAsync`. No mapping rule changes.

### DataAccess

* `Repositories/IRepository.cs`, `Repositories/BaseRepository.cs`: add, the generic interface and abstract base (G1).
* `Repositories/IBookingRepository.cs`, `BookingRepository.cs`: add (G1).
* `Repositories/IClassSessionRepository.cs`, `ClassSessionRepository.cs`: add (G1).
* `Repositories/IMemberRepository.cs`, `MemberRepository.cs`: add (G1).
* `Repositories/IMembershipRepository.cs`, `MembershipRepository.cs`: add (G1).
* `Repositories/Models/AddBookingResult.cs`, `Repositories/Models/AddBookingOutcome.cs`: add, result of `TryAddAsync`.
* `DataAccessServiceCollectionExtensions.cs`: change, rename `AddDataAccess` to `ConfigureDataAccess` (same parameters), and register the four repositories as scoped inside it. All of the layer's DI setup stays in this one method (G2). The file may be renamed to match the method; the class name is a choice for the implementer.
* `GymDbContext`, entities, configurations, migrations and seeding: unchanged. `GymDataSeeder` and `GymDatabaseInitializer` keep using `GymDbContext` directly.

## Key Types and Signatures

```csharp
namespace ChatApi.DataAccess.Repositories;

public interface IRepository<T> where T : class
{
    Task<T?> GetByIdAsync(int id, CancellationToken ct = default);      // FindAsync; no navigations loaded
    Task<IReadOnlyList<T>> GetAllAsync(CancellationToken ct = default); // no-tracking
    void Add(T entity);
    Task<int> SaveChangesAsync(CancellationToken ct = default);         // saves every pending change of the scoped DbContext
}

public abstract class BaseRepository<T>(GymDbContext dbContext) : IRepository<T> where T : class;

public interface IBookingRepository : IRepository<Booking>
{
    // No-tracking. Loads ClassSession.GymClass and ClassSession.Trainer. Empty statuses = every status.
    // startsFrom inclusive, startsBefore exclusive, on ClassSession.StartsAt (UTC). Ordered by session start, then Id.
    Task<IReadOnlyList<Booking>> GetForMemberAsync(int memberId, IReadOnlyCollection<BookingStatus> statuses,
        DateTime? startsFrom, DateTime? startsBefore, CancellationToken ct = default);

    Task<bool> HasLiveBookingAsync(int memberId, int classSessionId, CancellationToken ct = default); // live = not Cancelled
    Task<int> CountLiveAsync(int classSessionId, CancellationToken ct = default);

    // Saves the booking. On DbUpdateException: clears the change tracker, returns DuplicateLiveBooking if the
    // member holds a live booking for the session, otherwise rethrows.
    Task<AddBookingResult> TryAddAsync(Booking booking, CancellationToken ct = default);
}

public interface IClassSessionRepository : IRepository<ClassSession>
{
    // Tracked. Loads GymClass and Trainer.
    Task<ClassSession?> GetByIdWithDetailsAsync(int id, CancellationToken ct = default);

    // No-tracking. Not cancelled, StartsAt >= from and < to (if given), optional class filter.
    // Loads GymClass, Trainer and only live Bookings. Ordered by start, then Id.
    Task<IReadOnlyList<ClassSession>> SearchBookableAsync(DateTime from, DateTime? to, int? gymClassId,
        CancellationToken ct = default);
}

public interface IMemberRepository : IRepository<Member>
{
    Task<bool> ExistsAsync(int memberId, CancellationToken ct = default);
}

public interface IMembershipRepository : IRepository<Membership>
{
    // A membership with status Active whose StartDate..EndDate covers the date.
    Task<bool> HasActiveAsync(int memberId, DateOnly date, CancellationToken ct = default);
}

namespace ChatApi.DataAccess.Repositories.Models;

public enum AddBookingOutcome { Added, DuplicateLiveBooking }
public sealed record AddBookingResult(AddBookingOutcome Outcome);

// Registration, in DataAccessServiceCollectionExtensions (name of the file/class is the implementer's choice):
public static IServiceCollection ConfigureDataAccess(this IServiceCollection services, string connectionString, string basePath);
// BusinessLogicServiceCollectionExtensions:
public static IServiceCollection ConfigureBusinessLogic(this IServiceCollection services);
```

The service-side signatures (`IBookingService`, `IClassSessionService`) and all BusinessLogic result records are unchanged. The services pass UTC `DateTime` values (`DateTimeOffset.UtcDateTime`) and map their own `BookingStatus` to the entity enum with `IMapper`, as today. `BookClassAsync` still takes `now` from `DateTime.UtcNow` in the service.

## Data and Migrations

No schema change and no migration. `dotnet ef migrations has-pending-model-changes` must still report none.

## Error Handling

| Situation | Result | Status |
|-----------|--------|--------|
| Unknown member or session | `BookClassResult.NotFound` / `MemberBookingsResult.MemberNotFound` (unchanged) | 404 |
| Session cancelled, started, or no active membership | `BookClassResult.RuleViolation` (unchanged) | 422 |
| Live booking exists, session full, or concurrent duplicate | `BookClassResult.Conflict`; the duplicate case comes from `AddBookingOutcome.DuplicateLiveBooking` | 409 |
| Any other `DbUpdateException` on save | Rethrown by `TryAddAsync`, no handler of its own (known gap in the overview) | 500 |

## Test Plan

There is no test project and none is added here. Because behavior must not change, each check compares with the behavior before the change.

* G1, no EF in BusinessLogic: search of `src/ChatApi/ChatApi.BusinessLogic` finds no `Microsoft.EntityFrameworkCore`, `GymDbContext`, `DbSet`, `IQueryable` or `DbUpdateException` (code review check from ADR-0006).
* G1, behavior unchanged: manual `.http` runs from `sample-requests` against a freshly seeded database, as listed in the ADR-0003 Confirmation: search sessions, book one (201), book it again (409), cancelled or past session (422), member without an active membership (422), full session (409), unknown member and session (404), list bookings with and without `statuses` and date filters (filtering and ordering unchanged), `from` >= `to` (400).
* G1, double-booking guard: the duplicate path of `TryAddAsync` is not reachable from the sequential `.http` runs (the pre-check answers first). Verify by code review; an integration test waits for a test project.
* G2: the solution builds, the app starts in Development and migrates and seeds as before.
* No schema change: `dotnet ef migrations has-pending-model-changes` reports no changes.

## Tasks

- [x] 1. DataAccess: add `Repositories/IRepository.cs`, `BaseRepository.cs`, `Models/AddBookingOutcome.cs`, `Models/AddBookingResult.cs` and the four repository interfaces. Builds with nothing using them yet. (G1)
- [x] 2. DataAccess: add the four repository implementations. In `DataAccessServiceCollectionExtensions.cs` rename `AddDataAccess` to `ConfigureDataAccess`, register the repositories as scoped there, and update the call in `Program.cs`. The solution builds. (G1, G2)
- [x] 3. BusinessLogic: change `ClassSessionService` to use `IClassSessionRepository`; update the comment in `BusinessLogicMappingRegister.cs`. Build, then run the session search request. (G1)
- [x] 4. BusinessLogic: change `BookingService` to use the repositories, keeping the rule order from ADR-0003. Build, then run the bookings requests. (G1)
- [x] 5. BusinessLogic: rename `AddBusinessLogic` to `ConfigureBusinessLogic`, update its doc comment, and update the call in `Program.cs`. Build. (G2)
- [x] 6. Build the solution (`dotnet build src/ChatApi/ChatApi.slnx`).
- [x] 7. Checks from the ADR-0006 Confirmation: no EF or `GymDbContext` in BusinessLogic; repositories in DataAccess; each layer's DI in its `Configure*` extension called from `ConfigureServices`; `has-pending-model-changes` reports none; delete `data/gym.db*`, start the app, and run the `.http` scenarios listed in the Test Plan.
- [x] 8. Update docs: `CLAUDE.md` (the `Add*` names in the Composition root and Chat bullets, the BusinessLogic rule that services use repositories and never `GymDbContext`, a Persistence bullet on repositories); `docs/architecture/overview.md` (the principle bullets that name `AddDataAccess`/`AddBusinessLogic` and `GymDbContext`, the "System at a Glance" sentence); `docs/architecture/c4-components.md` (diagram, Elements, Relationships and Notes: add the four repositories, change the service-to-`GymDbContext` relationships, rename the extensions). No spec exists, so the change summary says so.

## Risks and Alternatives

* Mapster rules depend on which navigations each repository method loads (ADR-0006). If a method drops one, the failure appears at run time, not at build time. The signatures above state what each method loads; the manual runs check it.
* `TryAddAsync` clears the whole change tracker on a failed save, so the tracked session and any other pending entity in the scope are detached. The service returns right after, so nothing else is pending. A future caller that saves several entities per request must not rely on tracked state after a failure.
* `SaveChangesAsync` on `IRepository<T>` saves every pending change of the scoped `GymDbContext`, not just `T`. The services do not call it now; `TryAddAsync` saves itself (ADR-0006 notes the implicit unit of work).
* The capacity check and the insert stay non-atomic, and the membership date check still compares the UTC date; both are known gaps from ADR-0003 and are not changed here.
* Rejected: the service builds the `Booking` in the repository from ids. The service keeps `new Booking`, which leaves entity construction and the `ClassSession` navigation in BusinessLogic. Chosen by the user.
* Rejected: repositories that expose `IQueryable`, and keeping `GymDbContext` in the services (ADR-0006).
* Rejected: keeping the `Add*` names (ADR-0006).
* Rejected: methods on `BookingRepository` for the member and membership checks. Separate `MemberRepository` and `MembershipRepository` were chosen so each query has one owner that other services can reuse.

## Related

* Spec: none, this is a refactoring.
* [ADR-0006](../../adr/0006-reach-data-through-dataaccess-repositories-and-name-layer-registration-configure.md): the decision this design implements.
* [ADR-0002](../../adr/0002-split-chatapi-into-web-business-logic-and-data-access-projects.md), [ADR-0003](../../adr/0003-expose-member-bookings-and-class-session-search-through-business-logic-services.md), [ADR-0004](../../adr/0004-use-mapster-for-object-mapping-between-layers.md), [ADR-0001](../../adr/0001-use-sqlite-with-ef-core-for-gym-erp-sample-db.md): followed.
