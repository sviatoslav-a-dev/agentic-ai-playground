---
status: accepted
date: 2026-12-08
decision-makers: Sviatoslav.A
consulted:
informed:
---

# Keep the client-sent chat history when chat tools change data, as long as a forged history allows no more than the REST endpoints

## Context and Problem Statement

[ADR-0005](0005-call-a-local-ollama-model-through-microsoft-extensions-ai.md) made the server stateless: the client sends the earlier turns of the conversation with every chat message. It noted that the client controls that history and can invent assistant turns. That was harmless while the model could not act, and ADR-0005 left open "whether client-sent history is still acceptable once tools can change data". [ADR-0009](0009-run-chat-tools-through-function-invocation-middleware-that-stops-after-one-batch.md) passed the question on to the booking feature.

The [chat-book-class](../features/chat-book-class/spec.md) feature adds the first chat tool that changes data. The model proposes a booking, the member replies "yes", and the confirmation books the proposed session. A client can write a history that looks like a proposal the server never made, or that nudges the model toward the confirmation tool.

The playground is a proof of concept. The developer is its only user, it has no real authentication ([ADR-0007](0007-identify-the-chat-caller-through-an-x-member-id-authentication-scheme.md)), and anyone who can call the chat can already book for that member through `POST /members/{memberId}/bookings` ([ADR-0003](0003-expose-member-bookings-and-class-session-search-through-business-logic-services.md)).

Should the chat keep trusting a history that the client sends, now that a tool changes data, or should the server own the conversation or the pending action? If the history stays, what makes it safe enough?

## Decision Drivers

* Simplicity of the proof of concept: no conversation storage, no expiry, no schema change and no new contract fields.
* A stateless server: every conversation can be replayed by hand from the `.http` files ([ADR-0005](0005-call-a-local-ollama-model-through-microsoft-extensions-ai.md)).
* No more exposure than today: a forged history must not let a caller do anything they cannot already do through the REST endpoints.
* The caller stays outside the conversation: the member id comes from authentication, never from the message, the history or a tool argument ([ADR-0007](0007-identify-the-chat-caller-through-an-x-member-id-authentication-scheme.md), [ADR-0009](0009-run-chat-tools-through-function-invocation-middleware-that-stops-after-one-batch.md)).
* One confirmation path without ids or tokens: a typed "yes" and a UI button confirm the same way ([ADR-0008](0008-return-chat-data-blocks-and-proposed-actions-beside-a-short-text-reply.md)).
* Protect against model mistakes: the confirmation step guards against the model booking something the member did not agree to, not against the member themselves.

## Considered Options

* Keep the client-sent history, bounded by what the caller can do through REST
* A server-side history store, in memory or in SQLite, keyed by a conversation id
* A server-side pending action, or a confirmation token in the proposed action

## Decision Outcome

Chosen option: "Keep the client-sent history, bounded by what the caller can do through REST", because it is the only option that keeps the server stateless and the proof of concept small. A forged history cannot widen what a caller can do: the caller can already book any session for themselves through the REST endpoint, under the same rules. The alternatives protect against a threat that the playground doesn't face yet, and they add storage, expiry or contract changes to do it.

The history is treated as untrusted input, and the decision holds only while this rule holds:

* **No more than REST.** A chat tool that changes data may do only what the caller could do through the REST endpoints, for the caller only, under the same business rules:
  * It acts only for the caller from the authenticated request context, never for a member named in the message, the history or a tool argument.
  * It treats anything it reads from the history as a request from the caller, not as a fact the server stated. It finds the target again in current data and checks every business rule again when it runs, so a stale or forged turn cannot do more than a fresh request.
  * It offers no action that has no REST equivalent for the caller.

How the booking confirmation finds the proposed session again in the history is a separate decision, the other ADR candidate of the book-class feature.

ADR-0005 is not superseded. Its client-sent history stays in force, and this ADR settles the follow-up it left open, which ADR-0009 also listed.

### Consequences

* Good, because the server stays stateless: no conversation storage, no expiry, no migration, and every conversation can still be replayed from a request file.
* Good, because the request and response contracts don't change, and the confirmation needs no id or token.
* Good, because the rule gives later chat tools a clear test: if a tool could do something through a forged history that the caller cannot do through REST, the tool or this decision must change.
* Good, because the model and a forged history still cannot choose another member, since the caller is bound into the tools and never appears in the conversation.
* Bad, because a client can still steer the model with invented assistant turns, for example to make it call a confirmation tool. The rule limits what that can achieve but does not stop it.
* Bad, because the server cannot prove that it made a proposal, so a confirmation is only as reliable as reading it back from the text the client returns.
* Bad, because the rule is checked only by code review until a test project exists, and a tool that breaks it fails silently.
* Bad, because requests still grow with every turn, up to the history size limit.
* Neutral, because the safety rests on the REST endpoints having no real authentication either. When real authentication arrives, the comparison still holds, but this decision should be checked again (see More Information).

### Confirmation

* Code review checks that every chat tool that changes data:
  * takes the member only from the authenticated request context;
  * reaches data through the same BusinessLogic services and rules as the REST endpoints;
  * checks every rule again when it runs, without trusting what the history says;
  * offers nothing the caller cannot do through REST.
* Every feature spec that adds a data-changing chat tool states how the tool handles a forged or stale history, and has an acceptance criterion that a forged history acts only for the caller and only under the rules.
* Once a test project exists, add tests in which a forged history asks a data-changing tool to act, and check that the result equals what the caller could get through REST.

## Pros and Cons of the Options

### Keep the client-sent history, bounded by what the caller can do through REST

* Good, because nothing is stored, expires or needs a migration.
* Good, because it keeps ADR-0005's replayable, chat-completions-style protocol.
* Good, because the safety argument is simple: a forged history gains nothing over the REST endpoint.
* Bad, because the client can alter the history, so the server cannot tell its own turns from invented ones.
* Bad, because the safety depends on a rule that each new tool must follow.

### A server-side history store, in memory or in SQLite, keyed by a conversation id

* Good, because the client cannot alter earlier turns, so a confirmation reads only turns the server wrote.
* Good, because requests stay small.
* Bad, because the server needs conversation ids, expiry and memory limits, and an in-memory store loses conversations on restart.
* Bad, because a SQLite store needs new entities and a migration, and both variants change the request contract.
* Bad, because conversations can no longer be replayed from a request file without first building server state.

### A server-side pending action, or a confirmation token in the proposed action

* Good, because a confirmation books exactly what the server proposed, with no need to read the proposal back from text.
* Bad, because a pending action is server state with its own storage and expiry, which the stateless server avoids.
* Bad, because a token has to be sent back by the client, so someone typing requests by hand must copy it, which [ADR-0008](0008-return-chat-data-blocks-and-proposed-actions-beside-a-short-text-reply.md) rejected for now.
* Neutral, because the book-class spec rules both out as non-goals for this feature.

## More Information

* Builds on [ADR-0003](0003-expose-member-bookings-and-class-session-search-through-business-logic-services.md), [ADR-0005](0005-call-a-local-ollama-model-through-microsoft-extensions-ai.md), [ADR-0007](0007-identify-the-chat-caller-through-an-x-member-id-authentication-scheme.md), [ADR-0008](0008-return-chat-data-blocks-and-proposed-actions-beside-a-short-text-reply.md) and [ADR-0009](0009-run-chat-tools-through-function-invocation-middleware-that-stops-after-one-batch.md). None is superseded.
* Settles the follow-up "whether client-sent history is still acceptable once tools can change data", left open by ADR-0005 and ADR-0009.
* Follow-up decisions this ADR leaves open:
  * How a typed confirmation finds the proposed session again from the proposal text in the history, with no id, token or server state (left open by ADR-0008).
* Revisit this decision if:
  * the API becomes reachable by anyone other than the developer, or real authentication replaces the `X-Member-Id` stand-in (ADR-0007);
  * a chat tool needs to do something the caller cannot do through REST, or something that cannot be undone or reviewed, such as a cancellation with a fee or a payment;
  * a real UI ships, or conversations must be kept for audit or support.
* Source: the [chat-book-class spec](../features/chat-book-class/spec.md).
