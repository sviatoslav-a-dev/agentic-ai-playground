---
status: accepted
date: 2026-12-07
decision-makers: Sviatoslav.A
consulted:
informed:
---

# Identify the chat caller through an X-Member-Id authentication scheme until real authentication exists

## Context and Problem Statement

The chatbot is about to act for the member who is chatting: list their bookings, find classes for them and book a class for them. Today `POST /chat/message` does not know who is calling. [ADR-0003](0003-expose-member-bookings-and-class-session-search-through-business-logic-services.md) made the BusinessLogic services take the member id as a parameter and deferred authentication to a later ADR, and [ADR-0005](0005-call-a-local-ollama-model-through-microsoft-extensions-ai.md) left "member identity for tools" open. The API has no authentication anywhere, and the REST routes accept any member id in the path.

The member id must not come from the chat message, the history or a tool argument. The model and the client-sent history are not trusted, and a tool that took a member id could act for another member. The id has to reach BusinessLogic beside the conversation, not inside it.

ADR-0003 rejected a trusted `X-Member-Id` header for its REST routes for two reasons: such a header is a fake auth mechanism that is easy to forget and remove too late, and it fixes part of the auth design before the auth ADR is written.

How should a chat request identify the calling member until real authentication exists, so that the chat features can act for the caller now, and token-based identity can replace the stand-in later without changing the chat code below the authentication step?

## Decision Drivers

* Act for the caller safely: the member id never appears in the message, the history, a tool schema or anything sent to the model.
* A path to tokens: when real authentication arrives, only the part that produces the identity is replaced. The controller, BusinessLogic and the tools do not change.
* Follow ADR-0003: services take the member id as a parameter and know nothing about HTTP, headers or tokens.
* Answer ADR-0003's objections to a trusted header: it must be hard to forget, and it must fix as little of the future auth design as possible.
* No new exposure: the stand-in must not make anything reachable that the REST routes do not already allow.
* Do not reveal which member ids exist: every identity failure looks the same.
* Stay small and local: no external identity provider, no schema change, no new project, and testable from the `.http` files.

## Considered Options

* An `X-Member-Id` authentication scheme: an ASP.NET Core authentication handler turns the header into an authenticated user with a member-id claim, and only the chat endpoint requires it
* Web reads and validates the `X-Member-Id` header itself (in a filter or the action) and reports failures as validation errors
* A member-scoped chat route, `/members/{memberId}/chat`
* Real token authentication (JWT) now
* No caller identity on chat requests (keep the current approach)

## Decision Outcome

Chosen option: "An `X-Member-Id` authentication scheme", because it is the only option that puts the stand-in where real authentication will go. Web code downstream reads the caller from the authenticated user, as it will with a token, so replacing the header handler with a token handler is the whole migration. It answers ADR-0003's second objection, because the chat code depends on the platform's user and claims model, not on a home-made accessor interface. It answers the first objection with a narrow scope and an exit rule (see below), and it needs no external identity provider.

The decision has these parts:

* **Scheme.** A named authentication scheme reads `X-Member-Id`. Only a header that holds exactly one well-formed id of an existing member authenticates. The existence check runs in the handler through a BusinessLogic service, so an authenticated member always exists, as it would with a real token. The handler holds no member rules beyond that check.
* **Scope.** Only `POST /chat/message` requires the scheme. The REST routes (`/members/{memberId}/...`, `/class-sessions`) stay anonymous and unchanged. The scheme is not the default scheme and does not run on other requests.
* **Failures.** A missing, malformed, repeated or unknown header returns 401 `ProblemDetails` with one fixed message that never echoes the value. Authentication runs before model binding, so the body is not validated and the model is not called.
* **Into BusinessLogic.** The controller reads the member id from the authenticated user and passes it to `ChatService` in a BusinessLogic request-context record (`ChatRequestContext`). It holds only the member id today, and other caller facts can be added later without changing signatures. `ChatService` and the tools never read HTTP, headers or claims, and they never put the context into what is sent to the model.
* **Exit rule.** The header proves nothing. It identifies the caller and is acceptable only while the API has no authentication. The architecture overview lists it as a known gap, and the ADR that introduces real authentication supersedes this one and removes the header scheme. There is no environment gate: the scope and the exit rule are the safeguards.

### Consequences

* Good, because the chat features can act for the caller now, and neither the model nor a forged history can choose another member: the id travels outside the conversation.
* Good, because moving to tokens replaces one authentication handler. The controller, `ChatRequestContext`, `ChatService` and the tools stay as they are.
* Good, because ADR-0003's service rule holds: BusinessLogic still receives the member id as a parameter.
* Good, because the scheme uses standard ASP.NET Core authentication and authorization, so the playground teaches the mechanism a real token will use.
* Good, because it adds no exposure: anyone who can send the header can already read and book for that member through the REST routes.
* Good, because every identity failure returns the same 401 message, so the response does not reveal which member ids exist.
* Bad, because the header proves nothing, and an authentication scheme can be mistaken for real security. The known-gap entry and the exit rule exist to prevent that.
* Bad, because it is a breaking change: every chat client must now send the header.
* Bad, because a request with a bad header and a bad body gets only the 401. The body errors appear after the header is fixed.
* Bad, because the authenticated user's member-id claim partly fixes what the later auth ADR's token has to provide. If that ADR picks a different claim, the controller's claim lookup changes as well as the handler.
* Bad, because every chat request makes one database query for the member check.
* Neutral, because the project gains authentication and authorization middleware for a single endpoint.

### Confirmation

* Code review checks the following:
  * Only the chat endpoint requires the `X-Member-Id` scheme. It is not the default scheme, and the REST routes stay anonymous.
  * The controller takes the caller only from the authenticated user, never from the raw header, and passes it to BusinessLogic only as the request context.
  * BusinessLogic does not use `HttpContext`, headers, claims or other ASP.NET Core types. No tool schema or model message contains the member id.
  * The handler checks member existence through a BusinessLogic service, not through DataAccess or `GymDbContext` (ADR-0002, [ADR-0006](0006-reach-data-through-dataaccess-repositories-and-name-layer-registration-configure.md)).
  * The architecture overview lists the header as a known gap while this ADR is in force.
* Manual requests in the chat `.http` file show that a valid member gets a reply; that a missing, malformed, repeated or unknown header gets the same 401 without calling the model; and that the 401 never echoes the header value.
* Once a test project exists, add integration tests for the 401 cases and an architecture test that BusinessLogic has no ASP.NET Core dependency.

## Pros and Cons of the Options

### An `X-Member-Id` authentication scheme

* Good, because it sits where real authentication will go, so the move to tokens replaces only the handler.
* Good, because downstream code uses the platform's user and claims, not a custom accessor that the auth ADR would have to keep or remove.
* Good, because an authenticated user always names an existing member.
* Neutral, because it adds authentication and authorization middleware that only one endpoint uses.
* Bad, because a failure is a 401 that cannot be combined with body validation errors in one response.
* Bad, because it picks a member-id claim before the auth ADR is written.

### Web reads and validates the `X-Member-Id` header itself

* Good, because header and body errors come back together in one 400 `ValidationProblemDetails`.
* Good, because it adds no authentication middleware.
* Bad, because it is exactly the trusted identity header that ADR-0003 rejected: a home-made mechanism outside the platform's auth pipeline, which the auth ADR has to find and remove.
* Bad, because moving to tokens changes the filter, the action and the error behaviour, not only the identity source.
* Bad, because it depends on a filter running before `[ApiController]`'s automatic 400, an ordering that breaks without notice if it changes.

### A member-scoped chat route, `/members/{memberId}/chat`

* Good, because it matches the REST routes from ADR-0003 and needs no header.
* Bad, because the identity is part of the public route, so moving to tokens changes the URL every client calls.
* Bad, because it puts the caller's id in URLs and logs, and makes chatting "as" another member look like a normal use of the API.

### Real token authentication (JWT) now

* Good, because it is the final design, and the identity is proven, not just stated.
* Bad, because it needs a token issuer, signing keys and a login flow, a decision that belongs to its own auth ADR and is much larger than this feature.
* Bad, because a playground without users or passwords would need fake token minting, which only moves the stand-in elsewhere.

### No caller identity on chat requests

* Good, because nothing changes and no client breaks.
* Bad, because the chat features cannot act for a member without it. The only places left for the id are the message or a tool argument, which the decision drivers forbid.

## More Information

* Builds on [ADR-0002](0002-split-chatapi-into-web-business-logic-and-data-access-projects.md), [ADR-0003](0003-expose-member-bookings-and-class-session-search-through-business-logic-services.md), [ADR-0005](0005-call-a-local-ollama-model-through-microsoft-extensions-ai.md) and [ADR-0006](0006-reach-data-through-dataaccess-repositories-and-name-layer-registration-configure.md). None is superseded. ADR-0003 stays in force for the REST routes: this ADR covers chat requests only.
* Follow-up decisions this ADR leaves open:
  * Real authentication: the token issuer, the claim that carries the member id, and `/me` REST routes. That ADR supersedes this one and removes the header scheme.
  * The chat response shape for data blocks and proposed actions, which is a separate ADR.
* Revisit this decision if the API is ever reachable by anyone other than the developer, or if a second endpoint needs the caller's identity.
