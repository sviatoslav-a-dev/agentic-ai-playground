---
status: accepted
date: 2026-12-07
decision-makers: Sviatoslav.A
consulted:
informed:
---

# Return chat data blocks and proposed actions beside a short text reply

## Context and Problem Statement

The next chat features let a member list their bookings, list the classes in the next 7 days and book a class through `POST /chat/message`. Two of them return data (lists of bookings or class sessions), and booking first returns a proposal that the member has to confirm. [ADR-0005](0005-call-a-local-ollama-model-through-microsoft-extensions-ai.md) kept the response as `{ response, receivedAt }`: one text reply and a timestamp.

With text only, every list ends up in the reply text. The client keeps that text in the history and sends it back with every request ([ADR-0005](0005-call-a-local-ollama-model-through-microsoft-extensions-ai.md)), so the model reads long lists again on every turn and token use grows with each one. A client cannot show the list as data without parsing prose, and a UI cannot tell that a reply is a booking proposal for which it should show Yes and No. The planned tool calling returns read results to the client without a second model pass, so those results need a structured place in the response. The chat must also show no internal ids: the model and the client-sent history are not trusted, and an id in the text is one the model could copy wrongly or a member could change.

What shape should the `POST /chat/message` response have now that chat features return data and proposed actions, so that it stays cheap in tokens, can be rendered by a client, works for text clients and UIs alike, and exposes no internal ids?

## Decision Drivers

* Few tokens: data lists must not go back to the model through the client-sent history.
* Renderable data: a client can show bookings and class sessions without parsing the reply text.
* One confirmation path: a typed "yes" and a UI button confirm in the same way, and the server stays stateless ([ADR-0005](0005-call-a-local-ollama-model-through-microsoft-extensions-ai.md)).
* No internal ids: no member, class session or booking id appears anywhere in a chat response. The REST endpoints keep their ids ([ADR-0003](0003-expose-member-bookings-and-class-session-search-through-business-logic-services.md)).
* A stable contract: later features add kinds of data and actions without changing the top-level shape, and clients need no special cases for missing members.
* Fit the layers: BusinessLogic returns its own result types and Web maps them to response records ([ADR-0002](0002-split-chatapi-into-web-business-logic-and-data-access-projects.md), [ADR-0004](0004-use-mapster-for-object-mapping-between-layers.md)).
* Small change: no schema change, no server-side state and no change to the request.

## Considered Options

* A short text reply plus `blocks` and `proposedAction`, always present
* Keep `{ response, receivedAt }` and put lists and proposals in the text
* The same `blocks` and `proposedAction`, omitted when empty
* One typed payload per intent, instead of text and blocks
* A text reply with ids or links to the REST endpoints for the data

## Decision Outcome

Chosen option: "A short text reply plus `blocks` and `proposedAction`, always present", because it is the only option that keeps data out of the history (few tokens), gives clients structured data, and keeps one confirmation path, all without ids or server state.

The response has four members:

* **`response`**: a short sentence for the member. It is the only part of the response that the client puts back into the history, so data lists never return to the model.
* **`receivedAt`**: unchanged, a UTC timestamp.
* **`blocks`**: a list of data blocks, each a `kind` and its `items`. A message that asks for several things can return several blocks. Each feature that produces a block defines its kind and its item fields in its spec. The list is empty when there is no data.
* **`proposedAction`**: `null`, or an action the server proposes, as a `kind` and a human-readable `summary`. It is for display only: a UI may show Yes and No for it, and a button sends the same text a member would type. It carries no id and no token. The server works out what is being confirmed from the conversation, as the booking feature will decide.

Rules that follow from the choice:

* Both `blocks` and `proposedAction` are present in every 200 response, so clients never check whether they exist. Error responses keep their `ProblemDetails` shape.
* Nothing in a chat response carries an internal id: not the text, not the block items and not the proposed action. Items describe sessions and bookings by class, day, time and room.
* The server builds blocks and proposed actions from the results of BusinessLogic services, never by parsing model output. BusinessLogic returns them as its own types, and Web maps them to response records.
* The change is additive: the existing members keep their meaning, so a client that ignores unknown JSON members keeps working.

This ADR replaces only one point of [ADR-0005](0005-call-a-local-ollama-model-through-microsoft-extensions-ai.md), "the response stays `{ response, receivedAt }`". The rest of ADR-0005 stays in force.

### Consequences

* Good, because lists reach the client but not the history, so a conversation with several lists costs no more tokens than one with short replies.
* Good, because clients render bookings and classes from data, and a UI can show Yes and No for a proposal without reading the text.
* Good, because text clients, such as the `.http` files, and UIs confirm in the same way, and the server keeps no pending actions.
* Good, because no internal id leaves the chat, so the model cannot be led to act on an id from the conversation.
* Good, because new kinds of blocks and actions extend the contract without changing its shape.
* Bad, because the model never sees list contents in later turns. A follow-up such as "the second one" works only if the short reply or the member's message names the class.
* Bad, because without ids a confirmation has to find the class session again from the proposal's details, which is ambiguous if two sessions ever share class, day, time and room.
* Bad, because `items` has no fixed type in the contract. Each kind's items are defined in a feature spec, and generated API documentation shows them only as generic objects until then.
* Bad, because the two new members are sent on every reply, including the many replies where they are empty.
* Neutral, because `kind` values are strings in the JSON, so they can become enums in code later without changing the contract.

### Confirmation

* Every feature spec that adds a block kind or an action kind defines its fields and states that it contains no internal id. Its acceptance criteria check that 200 responses contain no member, class session or booking id.
* Code review checks that blocks and proposed actions are built from service results and not from model text, that the proposed action carries no id or token, and that the controller maps BusinessLogic result types to Web response records through `IMapper`.
* Manual requests from the `.http` files check that every 200 response contains `blocks` and `proposedAction`, and that error responses are unchanged.

## Pros and Cons of the Options

### A short text reply plus `blocks` and `proposedAction`, always present

* Good, because data stays out of the history and out of later model calls.
* Good, because the shape is the same on every 200, which keeps clients simple.
* Good, because one confirmation path serves text clients and UIs.
* Neutral, because it is a contract change, but an additive one.
* Bad, because item fields are defined per kind in feature specs, not in one type.

### Keep `{ response, receivedAt }` and put lists and proposals in the text

* Good, because it needs no contract change.
* Bad, because lists go back to the model with every request, so token use grows with the conversation.
* Bad, because clients must parse prose to show data, and a UI cannot detect a proposal reliably.

### The same `blocks` and `proposedAction`, omitted when empty

* Good, because replies without data stay as small as today.
* Bad, because every client has to handle a missing member as well as an empty one.
* Neutral, because the data is the same as in the chosen option. This was the brainstorm's draft, and the feature spec chose always-present members.

### One typed payload per intent, instead of text and blocks

* Good, because each payload can have a precise type.
* Bad, because a message that asks for several things (bookings and classes) needs one response that holds several results.
* Bad, because every new intent adds a new response shape for clients to handle.

### A text reply with ids or links to the REST endpoints for the data

* Good, because the chat response stays small, and the REST endpoints already return the data.
* Bad, because it puts internal ids in front of the member and into the history, which the no-ids driver forbids.
* Bad, because clients need a second request for every list.

## More Information

* Builds on [ADR-0002](0002-split-chatapi-into-web-business-logic-and-data-access-projects.md), [ADR-0003](0003-expose-member-bookings-and-class-session-search-through-business-logic-services.md), [ADR-0004](0004-use-mapster-for-object-mapping-between-layers.md), [ADR-0005](0005-call-a-local-ollama-model-through-microsoft-extensions-ai.md) and [ADR-0007](0007-identify-the-chat-caller-through-an-x-member-id-authentication-scheme.md).
* Replaces only the response-shape point of [ADR-0005](0005-call-a-local-ollama-model-through-microsoft-extensions-ai.md). ADR-0005 is not superseded: its model host, library and client-sent history decisions stay in force, and its status is unchanged.
* Follow-up decisions this ADR leaves open:
  * Tool calling, including read results that go to the client without a second model pass, which is what fills `blocks`.
  * The block kinds and their item fields, defined by each chat feature.
  * How a typed confirmation finds the proposed class session again, decided with the booking feature.
  * An opaque confirmation token in `proposedAction`. It was rejected for now because the client would have to send it back and someone typing requests by hand would have to copy it. Revisit it if a real UI needs exact confirmations.
* Revisit this decision if confirmations prove ambiguous without ids, or if follow-up questions about earlier lists fail because the model no longer sees them.
* Sources: the feature [spec](../features/chat-member-context/spec.md) and the [chat gym actions brainstorm](../features/[brainstorm]-chat-gym-actions/brainstorm.md).
