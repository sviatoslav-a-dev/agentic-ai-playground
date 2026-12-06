---
status: accepted
date: 2026-12-06
decision-makers: Sviatoslav.A
consulted:
informed:
---

# Expose member bookings and class-session search through BusinessLogic services

## Context and Problem Statement

The playground's goal is an AI chatbot that performs gym actions through tool calls. After [ADR-0002](0002-split-chatapi-into-web-business-logic-and-data-access-projects.md) the solution has a BusinessLogic layer, but the only service in it, `ChatService`, echoes its input. No endpoint reads or changes gym data, so there is nothing for the chatbot to call.

To test tool calling we need a first pair of real actions on the seeded gym database: list a member's bookings, and book a member onto a class. A member will eventually phrase these as "get my bookings" or "book me for tomorrow at noon". The member id will then come from the auth token, not from the request, and turning "tomorrow at noon" into a concrete class requires finding the matching session.

How should the booking actions be exposed, and how should their business logic be structured, so that they work against the database today, can be used as chatbot tools, and can move to token-based member identity later without being rewritten?

## Decision Drivers

* Test tool calling with real data: the actions must read and write the SQLite gym database through BusinessLogic and DataAccess, not return stubs.
* Follow ADR-0002: controllers call BusinessLogic services and never `GymDbContext`; BusinessLogic has its own result types and does not use Web DTOs.
* Prepare for the auth token: the services must not depend on how the member id was obtained, so a later auth ADR can add "my bookings" routes without changing them.
* Support natural-language requests: the agent must be able to turn "tomorrow at noon" into a bookable session id.
* Enforce real booking rules: unknown member or session, cancelled or past sessions, full sessions, no active membership, and double booking.
* Stay small: no schema change, no new infrastructure, and only as much surface as the playground needs.

## Considered Options

* Member-scoped endpoints now, backed by BusinessLogic services that take `memberId` as a parameter, plus a class-session search endpoint
* `/me` endpoints now, with a temporary current-member accessor that reads an `X-Member-Id` header
* Time-based booking: the server finds the session from a start time in the request body
* No HTTP endpoints: implement the actions only as agent tools inside `ChatService`

## Decision Outcome

Chosen option: "Member-scoped endpoints now, backed by BusinessLogic services that take `memberId` as a parameter, plus a class-session search endpoint". It gives the chatbot real, directly testable actions today and keeps member identity out of the services, so the auth ADR only adds routes. It also keeps the booking API exact (a session id), while the search endpoint lets the agent resolve "tomorrow at noon" itself.

### Endpoints

All times are UTC, given and returned as ISO 8601 with an offset. All error responses are ProblemDetails.

* `GET /members/{memberId}/bookings?statuses=&startDate=&endDate=`
  * `statuses` is optional and can be repeated (`Booked`, `Cancelled`, `Attended`, `NoShow`). If it is not given, bookings of every status are returned.
  * `startDate` and `endDate` are optional and filter on the session start (`ClassSession.StartsAt`). `startDate` is inclusive and `endDate` exclusive. If a bound is missing, that side is not limited.
  * Results are ordered by session start, ascending. Each item has the booking id, status and booked-at time, plus the session id, class name, start and end, room and trainer name.
  * Responses: 200; 400 for an invalid status or `startDate` >= `endDate`; 404 for an unknown member.
* `POST /members/{memberId}/bookings` with body `{ "classSessionId": 123 }`
  * Responses: 201 with the created booking (same shape as a GET item); 400 for an invalid body; 404 for an unknown member or session; 409 if the member already holds a live booking for the session or the session is full; 422 if the session is cancelled or has already started, or the member has no active membership on the session date.
* `GET /class-sessions?from=&to=&gymClassId=`
  * Returns sessions that are not cancelled and start at or after `from` (default: now) and before `to` (optional). It can be limited to one class with `gymClassId`.
  * Ordered by start, ascending. Each item has the session id, class name, trainer name, room, start, end, capacity and the number of free places.
  * Responses: 200; 400 for `from` >= `to`.

### Implementation outline

* **BusinessLogic:** add `Bookings/IBookingService` and `BookingService`, with `GetMemberBookingsAsync(memberId, filter, ct)` and `BookClassAsync(memberId, classSessionId, ct)`, and add `ClassSessions/IClassSessionService` and `ClassSessionService`, with `SearchAsync(criteria, ct)`. The services return their own sealed result records. A booking attempt returns a result with an outcome (success, not found, conflict or rule violation) and a reason that the controller maps to a status code. The services are registered as scoped in `AddBusinessLogic()`. They use `GymDbContext` directly, as ADR-0002 allows.
* **Booking rules** in `BookClassAsync`, checked in this order:
  1. The member exists, and the session exists (404).
  2. The session is not cancelled and has not started yet (422).
  3. The member has a membership with status `Active` whose `StartDate`..`EndDate` covers the session's UTC date (422).
  4. The member holds no non-cancelled booking for the session (409).
  5. The count of non-cancelled bookings is below `Capacity` (409).

  If all checks pass, the service inserts a `Booking` with status `Booked` and `BookedAt` set to now. The filtered unique index on `Bookings(MemberId, ClassSessionId)` remains the final guard against double booking, and a `DbUpdateException` from that index is also mapped to 409.
* **Web:** add a members-bookings controller and a class-sessions controller, with `sealed record` request and response DTOs in `Models/`. Query and body validation uses DataAnnotations or `[ApiController]` model binding. Controllers map BusinessLogic results to DTOs and status codes. Booking statuses are serialized and bound as strings.
* **DataAccess:** unchanged: no new entities, no migration.
* **Chat:** `ChatService` keeps echoing. Registering these services as LLM tools belongs to the ADR that introduces the LLM call.

### Path to token-based identity

A later auth ADR adds `GET /me/bookings` and `POST /me/bookings`, which read the member id from a token claim and call the same `IBookingService` methods. The `/members/{memberId}/...` routes will then be either restricted to staff roles or removed. That decision belongs to the auth ADR.

### Consequences

* Good, because the chatbot gets three real, database-backed actions that cover the "book me for tomorrow at noon" flow end to end: search sessions, book one, list bookings.
* Good, because services take `memberId` as a parameter and know nothing about HTTP or tokens, so the auth ADR only adds routes and claim reading.
* Good, because result types make every failure explicit, and a future agent-tool adapter can reuse them without parsing HTTP responses.
* Good, because no schema change is needed: the existing filtered unique index already guards double booking.
* Bad, because until auth exists any caller can read or book for any `memberId`. This is acceptable only for a local playground.
* Bad, because the capacity check and the insert are not atomic, so two concurrent requests could both take the last place. SQLite serializes writes, so the window is small. This is accepted for now.
* Bad, because the API speaks only UTC. Converting "tomorrow at noon" in the gym's local time is left to the agent until a gym time-zone setting is decided.
* Bad, because the membership check compares the `DateOnly` membership range with the session's UTC date, which can be off by a day for sessions near local midnight.
* Neutral, because the `/members/{memberId}` routes may be restricted or removed once `/me` routes exist.

### Confirmation

* Build: `dotnet build src/ChatApi/ChatApi.slnx` succeeds with nullable warnings as errors.
* Schema unchanged: `dotnet ef migrations has-pending-model-changes --project src/ChatApi/ChatApi.DataAccess --startup-project src/ChatApi/ChatApi.Web` reports no changes, and no new migration is added.
* Code review checks the following:
  * Controllers depend only on `IBookingService` and `IClassSessionService`, never on `GymDbContext`.
  * Services take `memberId` as a parameter and do not use `HttpContext` or ASP.NET Core types.
  * BusinessLogic does not reference Web DTOs.
  * The new services are registered in `AddBusinessLogic()`.
* Manual checks against the seeded database, through an `.http` file next to the existing one:
  * Search sessions for tomorrow, book one (201), and book it again (409).
  * Book a cancelled or past session (422), and a session for a member without an active membership (422).
  * Book a full session (409), and use unknown member and session ids (404).
  * List bookings with and without `statuses` and date filters, and check the filtering and ordering.
* Once a test project exists, add integration tests for each booking rule and an architecture test for the reference rules from ADR-0002.

## Pros and Cons of the Options

### Member-scoped endpoints now, backed by BusinessLogic services that take `memberId` as a parameter, plus a class-session search endpoint

* Good, because it can be tested now with any seeded member, without an auth stand-in.
* Good, because the services are independent of the identity source, so the change for the auth token stays in Web.
* Good, because a session id in the body is exact, and the separate search endpoint lets the agent resolve vague times and ask the user when several sessions match.
* Neutral, because it adds a third endpoint beyond the two first requested.
* Bad, because it exposes other members' data until auth exists, and the routes will change for members once `/me` arrives.

### `/me` endpoints now, with a temporary current-member accessor that reads an `X-Member-Id` header

* Good, because the public route shape is already the final one for members.
* Good, because swapping the accessor for a claims-based one changes only one class.
* Bad, because a trusted identity header is a fake auth mechanism that is easy to forget and remove too late.
* Bad, because it fixes part of the auth design (claim name, accessor interface) before the auth ADR is written.

### Time-based booking: the server finds the session from a start time in the request body

* Good, because it maps directly onto "book me for tomorrow at noon".
* Bad, because the API must handle matching rules, tolerance windows and ambiguity (no match, or several classes at the same time), which the agent handles better in conversation.
* Bad, because it still needs a time-zone decision to work for local-time phrases.

### No HTTP endpoints: implement the actions only as agent tools inside `ChatService`

* Good, because nothing exposes member data over HTTP without auth.
* Bad, because there is no LLM integration yet, so the actions could not be tested at all.
* Bad, because it mixes chat orchestration with booking rules in one service, against the layering from ADR-0002.

## More Information

* Builds on [ADR-0001](0001-use-sqlite-with-ef-core-for-gym-erp-sample-db.md) (SQLite with EF Core, gym schema and seed data) and [ADR-0002](0002-split-chatapi-into-web-business-logic-and-data-access-projects.md) (Web → BusinessLogic → DataAccess). Neither is superseded.
* Follow-up decisions this ADR leaves open:
  * Authentication and `/me` routes, including the claim that carries the member id and the future of the `/members/{memberId}` routes.
  * Calling an LLM and registering these services as tools.
  * A gym time-zone setting for local-time requests.
  * Making the capacity check atomic, if concurrency starts to matter.
