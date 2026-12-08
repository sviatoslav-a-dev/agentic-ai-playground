---
status: current
date: 2026-12-08
---

# Architecture Overview

## Purpose and Scope

ChatApi is a learning playground: a .NET Web API that connects to an AI chat model which will later perform actions in a sample gym ERP domain (members, memberships, classes, bookings). Today it exposes a chat endpoint that forwards the conversation to a chat model and returns its reply, plus endpoints to search class sessions and to list and create a member's bookings. Through tools, the model can list the calling member's own bookings (`list_my_bookings`) and find class sessions with their free places (`find_classes`). It can also propose one class session to book (`propose_booking`) and book it after the member confirms with "yes" (`confirm_pending_booking`); it cannot cancel a booking. The API is used by a developer through HTTP requests (the `.http` files); there is no user interface, no real authentication (chat requests name the caller in an `X-Member-Id` header that proves nothing) and no production deployment. It is not a product and holds only fictional data.

## Constraints and Principles

* Three projects in an N-tier layout: Web → BusinessLogic → DataAccess. Web references DataAccess only for composition in `Program.cs`. DataAccess references no other project and does not depend on ASP.NET Core. ([ADR-0002](../adr/0002-split-chatapi-into-web-business-logic-and-data-access-projects.md))
* Controllers call BusinessLogic services, never `GymDbContext`. The compiler does not enforce this; code review does. ([ADR-0002](../adr/0002-split-chatapi-into-web-business-logic-and-data-access-projects.md))
* BusinessLogic services reach data through repositories that DataAccess owns, with methods named after intent that return materialized entities or simple values. Services never use `GymDbContext` or EF Core; code review checks this until an architecture test exists. ([ADR-0006](../adr/0006-reach-data-through-dataaccess-repositories-and-name-layer-registration-configure.md))
* Each layer has its own types. BusinessLogic returns its own result records and never uses Web DTOs; Web never uses DataAccess types. ([ADR-0002](../adr/0002-split-chatapi-into-web-business-logic-and-data-access-projects.md), [ADR-0003](../adr/0003-expose-member-bookings-and-class-session-search-through-business-logic-services.md))
* `Program.cs` is the single composition root. Each library sets up its whole layer through one extension, `ConfigureDataAccess` or `ConfigureBusinessLogic`. ([ADR-0002](../adr/0002-split-chatapi-into-web-business-logic-and-data-access-projects.md), [ADR-0006](../adr/0006-reach-data-through-dataaccess-repositories-and-name-layer-registration-configure.md))
* Services take the member id as a parameter and know nothing about HTTP or tokens, so identity can move to an auth token without changing them. ([ADR-0003](../adr/0003-expose-member-bookings-and-class-session-search-through-business-logic-services.md))
* Expected failures are results, not exceptions: services return an outcome that the controller maps to a status code and `ProblemDetails`. ([ADR-0003](../adr/0003-expose-member-bookings-and-class-session-search-through-business-logic-services.md), [ADR-0005](../adr/0005-call-a-local-ollama-model-through-microsoft-extensions-ai.md))
* Objects are mapped between layers with Mapster through an injected `IMapper`, with one `IRegister` per layer. No static mapping, and no mapping inside EF queries. ([ADR-0004](../adr/0004-use-mapster-for-object-mapping-between-layers.md))
* The schema lives in committed EF Core migrations. The database is never changed by hand. ([ADR-0001](../adr/0001-use-sqlite-with-ef-core-for-gym-erp-sample-db.md))
* Migrating and seeding at startup happens only in Development. ([ADR-0001](../adr/0001-use-sqlite-with-ef-core-for-gym-erp-sample-db.md))
* The chat model is reached only through `IChatClient`. Provider types appear only in its registration in `ConfigureBusinessLogic`, and the host is chosen by configuration. ([ADR-0005](../adr/0005-call-a-local-ollama-model-through-microsoft-extensions-ai.md))
* Chat tools run through function-invocation middleware on the `IChatClient` that stops after the last call of the model's batch, so each message makes exactly one model call. The calls run one after another. Tools are built per request from the scoped `IChatToolSet`, bound to the caller, and they call BusinessLogic services; no tool schema or argument contains the member id. Tool results go to the client as blocks and sentences, never back to the model. ([ADR-0009](../adr/0009-run-chat-tools-through-function-invocation-middleware-that-stops-after-one-batch.md))
* The server keeps no conversation state. The client sends the history with every message. ([ADR-0005](../adr/0005-call-a-local-ollama-model-through-microsoft-extensions-ai.md))
* Every 200 chat response has `response`, `receivedAt`, `blocks` and `proposedAction`. Blocks and proposed actions are built from BusinessLogic results, never from model text, and no chat response carries a member, class session or booking id. ([ADR-0008](../adr/0008-return-chat-data-blocks-and-proposed-actions-beside-a-short-text-reply.md))
* A chat booking is confirmed by reading the proposal sentence back from the last `Assistant` turn of the client-sent history, with no id, token or server state. `BookingProposal` is the only place that writes and reads that sentence. The confirmation finds the session again in current data and books it through `IBookingService`, so every booking rule runs again for the caller. ([ADR-0011](../adr/0011-confirm-a-chat-booking-by-reading-the-proposal-back-from-the-last-assistant-turn.md), [ADR-0010](../adr/0010-keep-the-client-sent-chat-history-when-chat-tools-change-data.md))
* Everything must be free of charge and run from a fresh clone with a few commands. ([ADR-0001](../adr/0001-use-sqlite-with-ef-core-for-gym-erp-sample-db.md), [ADR-0005](../adr/0005-call-a-local-ollama-model-through-microsoft-extensions-ai.md))

## System at a Glance

ChatApi is one ASP.NET Core process. It stores the gym data in a local SQLite file and sends chat conversations to a chat model host over an OpenAI-compatible HTTP API: a local Ollama server by default, or a hosted service such as the Gemini API when configured. Inside the process, controllers in `ChatApi.Web` call services in `ChatApi.BusinessLogic`, which use repositories in `ChatApi.DataAccess` (built on `GymDbContext`) or the chat client.

* Context: [c4-context.md](c4-context.md)
* Containers: [c4-containers.md](c4-containers.md)
* Components: [c4-components.md](c4-components.md)

## Technology Stack

| Concern | Choice | Decided in |
|---------|--------|------------|
| Runtime | .NET 10 (`net10.0`), C# with nullable warnings as errors | n/a |
| Web framework | ASP.NET Core MVC controllers (`AddControllers`), not minimal APIs | n/a |
| API description | `Microsoft.AspNetCore.OpenApi`, served at `/openapi/v1.json` in Development only | n/a |
| Project layout | Three projects, solution `src/ChatApi/ChatApi.slnx` | [ADR-0002](../adr/0002-split-chatapi-into-web-business-logic-and-data-access-projects.md) |
| Storage | SQLite file `data/gym.db` | [ADR-0001](../adr/0001-use-sqlite-with-ef-core-for-gym-erp-sample-db.md) |
| Data access | EF Core 10 with the SQLite provider; `dotnet-ef` as a local tool | [ADR-0001](../adr/0001-use-sqlite-with-ef-core-for-gym-erp-sample-db.md) |
| Object mapping | Mapster with `Mapster.DependencyInjection` | [ADR-0004](../adr/0004-use-mapster-for-object-mapping-between-layers.md) |
| Chat model library | Microsoft.Extensions.AI (`IChatClient`, with function invocation for tools) with `Microsoft.Extensions.AI.OpenAI` | [ADR-0005](../adr/0005-call-a-local-ollama-model-through-microsoft-extensions-ai.md), [ADR-0009](../adr/0009-run-chat-tools-through-function-invocation-middleware-that-stops-after-one-batch.md) |
| Chat model host | Ollama with `qwen3:8b` by default; any OpenAI-compatible host (for example the Gemini API free tier) by configuration | [ADR-0005](../adr/0005-call-a-local-ollama-model-through-microsoft-extensions-ai.md) |
| Authentication | An ASP.NET Core authentication scheme that reads the `X-Member-Id` header, on `POST /chat/message` only; a stand-in, not real authentication | [ADR-0007](../adr/0007-identify-the-chat-caller-through-an-x-member-id-authentication-scheme.md) |
| Tests | none yet | n/a |

## Cross-Cutting Concerns

* **Configuration and secrets:** settings live in `appsettings.json` (`ConnectionStrings:GymDb`, `ChatModel`). Secrets such as `ChatModel:ApiKey` go in `dotnet user-secrets`, never in a committed file. `ChatModelOptions` is validated with `ValidateOnStart`, so invalid chat settings stop the host. The relative SQLite path is resolved against the Web content root. ([ADR-0001](../adr/0001-use-sqlite-with-ef-core-for-gym-erp-sample-db.md), [ADR-0005](../adr/0005-call-a-local-ollama-model-through-microsoft-extensions-ai.md))
* **Error handling:** request validation uses DataAnnotations on DTO records, and `[ApiController]` returns a 400 `ValidationProblemDetails`. Services return outcomes (`BookingOutcome`, `ChatOutcome`) that controllers map to 404, 409, 422 or 503 `ProblemDetails`. Every failure of the model call becomes 503. An unexpected chat tool failure, a call of an unknown tool or a tool argument that cannot be bound becomes `ChatOutcome.ToolFailed`, also a 503, with a fixed detail and no id or exception text; it is never sent to the model ([ADR-0009](../adr/0009-run-chat-tools-through-function-invocation-middleware-that-stops-after-one-batch.md)). A missing, malformed, repeated or unknown `X-Member-Id` on `POST /chat/message` gets one fixed 401 `ProblemDetails` from the scheme's challenge, built with MVC's `ProblemDetailsFactory` so its shape matches the controllers' errors. Authorization runs before model binding, so the body is then not validated. Unexpected exceptions have no handler of their own: there is no `UseExceptionHandler` or `AddProblemDetails`, so outside Development they produce an empty 500. Not decided yet.
* **Logging and observability:** default ASP.NET Core console logging, with EF Core SQL command logging lowered to `Warning`. The chat client pipeline is, outermost first: function invocation, the reasoning-off default, then `UseLogging()`, so each real model request is logged, with its messages and tool calls at `Trace` level (the tool schema is not logged). `ChatService` logs failed model calls as warnings and chat tool failures as errors. No tracing, metrics or health checks.
* **Authentication and authorization:** no real authentication. `POST /chat/message` requires the `X-Member-Id` scheme through `[Authorize]`: `MemberIdAuthenticationHandler` accepts one well-formed id of an existing member (checked through `IMemberService`) and issues a user with a `NameIdentifier` claim, from which the controller builds `ChatRequestContext`. The scheme is not the default: `Program.cs` sets the `SuppressAutoDefaultScheme` switch, so it never runs on other routes. The header identifies the caller but proves nothing. The REST routes stay anonymous: any caller can read and create bookings for any member id. `/me` routes with the member id from a token are planned in a later auth ADR. ([ADR-0003](../adr/0003-expose-member-bookings-and-class-session-search-through-business-logic-services.md), [ADR-0007](../adr/0007-identify-the-chat-caller-through-an-x-member-id-authentication-scheme.md))
* **Time and time zones:** everything is UTC. Entities store UTC `DateTime` (`UtcDateTimeConverter`, because SQLite cannot compare `DateTimeOffset`), and the API takes and returns UTC `DateTimeOffset` in ISO 8601. There is no gym time zone yet, so turning "tomorrow at noon" into UTC is left to the client or the model. ([ADR-0001](../adr/0001-use-sqlite-with-ef-core-for-gym-erp-sample-db.md), [ADR-0003](../adr/0003-expose-member-bookings-and-class-session-search-through-business-logic-services.md))
* **Data integrity:** all foreign keys use `DeleteBehavior.Restrict`, so deleting one row never removes related data. A filtered unique index on `Bookings(MemberId, ClassSessionId)` that ignores cancelled bookings is the final guard against double booking. Enums are stored as strings, and `decimal` as SQLite REAL so it can be sorted and compared in SQL. ([ADR-0001](../adr/0001-use-sqlite-with-ef-core-for-gym-erp-sample-db.md), [ADR-0003](../adr/0003-expose-member-bookings-and-class-session-search-through-business-logic-services.md))
* **Serialization:** enums are serialized and bound as strings (`JsonStringEnumConverter`).

## Quality Attributes

* **Clone and run:** a fresh clone runs with `dotnet run --project src/ChatApi/ChatApi.Web` plus the one-time Ollama setup. The database is created and seeded on first start, and `git status` stays clean afterwards. Checked by hand (ADR-0001 Confirmation).
* **Zero cost:** the default setup needs no account, no key and no paid service, and works offline. Checked in review: no paid dependency, no key in committed files.
* **Easy reset:** deleting `data/gym.db*` and restarting restores the sample data. Checked by hand.
* **Fail fast at startup:** missing or invalid `ChatModel` settings and broken Mapster rules stop the host instead of failing on the first request. Checked by starting the app.
* **Swappable model host:** switching to another OpenAI-compatible host is a configuration change with no code change. Checked by hand against the Gemini settings (ADR-0005 Confirmation).
* **Layer separation:** the reference rules under Constraints hold. Checked in code review until an architecture test exists.

## Known Gaps

* The chat can list the caller's bookings, find classes and book a class after the member confirms a proposal. Cancelling a booking through the chat is not built yet; the system prompt tells the model to say so.
* `find_classes` counts its day range in UTC days from today, and `propose_booking` resolves its day words (today, tomorrow or a weekday within today + 6) to UTC dates. Both wait for a gym time zone, which is a later feature.
* Two sessions with the same class, start and room cannot be booked through the chat: both booking tools reply that they found more than one. No unique index prevents such sessions.
* The proposal wording is a parsed format ([ADR-0011](../adr/0011-confirm-a-chat-booking-by-reading-the-proposal-back-from-the-last-assistant-turn.md)): rewording it must keep the old form readable, and a client that trims, reformats or re-cases the reply cannot confirm. No test guards the round trip until a test project exists.
* `qwen3:8b` does not reliably follow the prompt for a weekday: for "Is there yoga on Thursday?" it sent its own day range and no class name instead of leaving the days out.
* No class-session cache: every `find_classes` run reads the sessions from SQLite.
* No real authentication. The REST routes take the member id from the route ([ADR-0003](../adr/0003-expose-member-bookings-and-class-session-search-through-business-logic-services.md) follow-ups). Chat takes it from the `X-Member-Id` header, a stand-in that proves nothing and is acceptable only while the API has no authentication. The ADR that introduces real authentication supersedes [ADR-0007](../adr/0007-identify-the-chat-caller-through-an-x-member-id-authentication-scheme.md) and removes the header scheme.
* The client controls the chat history and can invent assistant turns ([ADR-0005](../adr/0005-call-a-local-ollama-model-through-microsoft-extensions-ai.md)). Accepted for the proof of concept, also for chat tools that change data, as long as a forged history allows no more than the caller can do through the REST endpoints ([ADR-0010](../adr/0010-keep-the-client-sent-chat-history-when-chat-tools-change-data.md)).
* No gym time-zone setting. The membership check compares the `DateOnly` membership range with the session's UTC date, which can be off by a day near local midnight ([ADR-0003](../adr/0003-expose-member-bookings-and-class-session-search-through-business-logic-services.md)).
* The capacity check and the booking insert are not atomic, so two concurrent requests could both take the last place ([ADR-0003](../adr/0003-expose-member-bookings-and-class-session-search-through-business-logic-services.md)).
* `MembershipPlan.MaxBookingsPerWeek` is stored and seeded but not enforced by the booking rules.
* No endpoint returns a single booking, so `POST /members/{memberId}/bookings` returns 201 without a `Location` header.
* No test project: no integration tests for the booking rules, no mapping tests and no architecture test for the reference rules.
* No global exception handler (see Error handling).
* No streaming of chat replies.
* No setup outside Development: nothing creates or migrates the database in other environments.

## Where to Find What

* Decisions: [docs/adr/](../adr/)
* Feature specs and technical designs: `docs/features/<feature>/`
* Domain terms: [glossary.md](glossary.md)
* Commands, conventions and the rules Claude Code follows: [CLAUDE.md](../../CLAUDE.md)
* Endpoints: `/openapi/v1.json` in Development, and the `.http` files in [src/ChatApi/ChatApi.Web/sample-requests](../../src/ChatApi/ChatApi.Web/sample-requests)
